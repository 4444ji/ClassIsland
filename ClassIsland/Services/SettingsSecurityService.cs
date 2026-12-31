using System;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClassIsland.Platforms.Abstraction.Services;
using Microsoft.Extensions.Logging;

namespace ClassIsland.Services;

/// <summary>
/// 基于 <see cref="ISettingsSecretStore"/> 的本地设置密码保护服务。
/// </summary>
/// <remarks>
/// 存储由两项已提交数据和一份预写日志组成：
/// <list type="bullet">
/// <item><description>凭据：包含 Argon2id 哈希记录与单调递增的修订号。</description></item>
/// <item><description>锚点：包含相同修订号与凭据载荷的 SHA-256 摘要，用于发现缺失、错配或部分写入。</description></item>
/// <item><description>事务日志：记录一次提交的完整目标状态。设置、修改、移除都会先写入事务日志，再幂等地写入或删除凭据与锚点，最后清除事务日志。</description></item>
/// </list>
/// 任意时刻进程中断后，下一次读取状态都会重新执行事务日志中的目标状态，从而恢复到完整的旧状态或完整的新状态。
/// 若安全存储不可用，或凭据与锚点缺失、不一致且没有可恢复的事务，则返回不可用或损坏状态，由调用方拒绝访问。
/// </remarks>
public sealed class SettingsSecurityService : ISettingsSecurityService
{
    private const int CredentialSchemaVersion = 1;
    private const int AnchorSchemaVersion = 1;
    private const int JournalSchemaVersion = 1;

    private const string CredentialKey = "ClassIsland.SettingsSecurity.Credential";
    private const string AnchorKey = "ClassIsland.SettingsSecurity.Anchor";
    private const string JournalKey = "ClassIsland.SettingsSecurity.Journal";

    private const string DefaultUnavailableMessage =
        "无法访问系统安全存储，无法验证本地设置密码。请确认系统凭据服务可用并已解锁后重试。";

    private const string DefaultCorruptedMessage =
        "本地设置密码的保护数据缺失、损坏或与锚点不一致。为避免绕过保护，已拒绝访问设置。";

    private const string DefaultRecoveryFailedMessage =
        "本地设置密码的未完成事务恢复失败，已拒绝访问设置。事务日志已保留，将在下次验证时重试。";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    private readonly ISettingsSecretStore _store;
    private readonly SettingsPasswordHasher _hasher;
    private readonly ILogger<SettingsSecurityService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public SettingsSecurityService(
        ISettingsSecretStore store,
        SettingsPasswordHasher hasher,
        ILogger<SettingsSecurityService> logger)
    {
        _store = store;
        _hasher = hasher;
        _logger = logger;
    }

    /// <inheritdoc />
    public event EventHandler? StateChanged;

    /// <inheritdoc />
    public async Task<SettingsSecurityStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return (await LoadStateCoreAsync(cancellationToken).ConfigureAwait(false)).Status;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<SettingsSecurityVerificationResult> VerifyPasswordAsync(
        string password,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var trusted = await LoadStateCoreAsync(cancellationToken).ConfigureAwait(false);
            switch (trusted.Status.State)
            {
                case SettingsSecurityState.Disabled:
                    return SettingsSecurityVerificationResult.NotConfigured;
                case SettingsSecurityState.Unavailable:
                    return SettingsSecurityVerificationResult.Unavailable;
                case SettingsSecurityState.Corrupted:
                    return SettingsSecurityVerificationResult.Corrupted;
                case SettingsSecurityState.Enabled:
                {
                    var record = trusted.Credential?.Record;
                    if (record == null)
                    {
                        return SettingsSecurityVerificationResult.Corrupted;
                    }

                    // 空字符串不可能是已设置密码的匹配输入，直接拒绝，避免把空输入传给 KDF。
                    if (string.IsNullOrEmpty(password))
                    {
                        return SettingsSecurityVerificationResult.IncorrectPassword;
                    }

                    var verified = await _hasher
                        .VerifyAsync(password, record, cancellationToken)
                        .ConfigureAwait(false);
                    return verified
                        ? SettingsSecurityVerificationResult.Verified
                        : SettingsSecurityVerificationResult.IncorrectPassword;
                }
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
        catch (OperationCanceledException)
        {
            return SettingsSecurityVerificationResult.Cancelled;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "验证本地设置密码时发生异常。");
            return SettingsSecurityVerificationResult.Unavailable;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<SettingsSecurityOperationResult> SetPasswordAsync(
        string password,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(password))
        {
            return new SettingsSecurityOperationResult(
                SettingsSecurityChangeResult.InvalidPassword, "密码不能为空。");
        }

        SettingsSecurityOperationResult result;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var trusted = await LoadStateCoreAsync(cancellationToken).ConfigureAwait(false);
            var stateFailure = GetStateFailure(trusted.Status);
            if (stateFailure != null)
            {
                result = stateFailure;
            }
            else if (trusted.Status.State == SettingsSecurityState.Enabled)
            {
                result = new SettingsSecurityOperationResult(
                    SettingsSecurityChangeResult.AlreadyConfigured, "已经设置了本地设置密码。");
            }
            else
            {
                var record = await _hasher.HashAsync(password, cancellationToken).ConfigureAwait(false);
                var credential = new SettingsPasswordCredentialEnvelope
                {
                    SchemaVersion = CredentialSchemaVersion,
                    Revision = 1,
                    Record = record
                };
                result = await CommitCoreAsync(credential, false, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            result = new SettingsSecurityOperationResult(SettingsSecurityChangeResult.Cancelled, "操作已取消。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "设置本地设置密码时发生异常。");
            result = new SettingsSecurityOperationResult(
                SettingsSecurityChangeResult.Unavailable, $"设置本地设置密码失败：{ex.Message}");
        }
        finally
        {
            _gate.Release();
        }

        if (result.IsSuccess)
        {
            RaiseStateChanged();
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<SettingsSecurityOperationResult> ChangePasswordAsync(
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(newPassword))
        {
            return new SettingsSecurityOperationResult(
                SettingsSecurityChangeResult.InvalidPassword, "新密码不能为空。");
        }

        SettingsSecurityOperationResult result;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var trusted = await LoadStateCoreAsync(cancellationToken).ConfigureAwait(false);
            var stateFailure = GetStateFailure(trusted.Status);
            if (stateFailure != null)
            {
                result = stateFailure;
            }
            else if (trusted.Status.State == SettingsSecurityState.Disabled || trusted.Credential?.Record == null)
            {
                result = new SettingsSecurityOperationResult(
                    SettingsSecurityChangeResult.NotConfigured, "尚未设置本地设置密码。");
            }
            else if (string.IsNullOrEmpty(currentPassword))
            {
                result = new SettingsSecurityOperationResult(
                    SettingsSecurityChangeResult.IncorrectPassword, "当前密码不正确。");
            }
            else if (!await _hasher.VerifyAsync(currentPassword, trusted.Credential.Record, cancellationToken)
                         .ConfigureAwait(false))
            {
                result = new SettingsSecurityOperationResult(
                    SettingsSecurityChangeResult.IncorrectPassword, "当前密码不正确。");
            }
            else
            {
                var record = await _hasher.HashAsync(newPassword, cancellationToken).ConfigureAwait(false);
                var credential = new SettingsPasswordCredentialEnvelope
                {
                    SchemaVersion = CredentialSchemaVersion,
                    Revision = checked(trusted.Credential.Revision + 1),
                    Record = record
                };
                result = await CommitCoreAsync(credential, false, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            result = new SettingsSecurityOperationResult(SettingsSecurityChangeResult.Cancelled, "操作已取消。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "修改本地设置密码时发生异常。");
            result = new SettingsSecurityOperationResult(
                SettingsSecurityChangeResult.Unavailable, $"修改本地设置密码失败：{ex.Message}");
        }
        finally
        {
            _gate.Release();
        }

        if (result.IsSuccess)
        {
            RaiseStateChanged();
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<SettingsSecurityOperationResult> RemovePasswordAsync(
        string currentPassword,
        CancellationToken cancellationToken = default)
    {
        SettingsSecurityOperationResult result;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var trusted = await LoadStateCoreAsync(cancellationToken).ConfigureAwait(false);
            var stateFailure = GetStateFailure(trusted.Status);
            if (stateFailure != null)
            {
                result = stateFailure;
            }
            else if (trusted.Status.State == SettingsSecurityState.Disabled || trusted.Credential?.Record == null)
            {
                result = new SettingsSecurityOperationResult(
                    SettingsSecurityChangeResult.NotConfigured, "尚未设置本地设置密码。");
            }
            else if (string.IsNullOrEmpty(currentPassword))
            {
                result = new SettingsSecurityOperationResult(
                    SettingsSecurityChangeResult.IncorrectPassword, "当前密码不正确。");
            }
            else if (!await _hasher.VerifyAsync(currentPassword, trusted.Credential.Record, cancellationToken)
                         .ConfigureAwait(false))
            {
                result = new SettingsSecurityOperationResult(
                    SettingsSecurityChangeResult.IncorrectPassword, "当前密码不正确。");
            }
            else
            {
                result = await CommitCoreAsync(null, true, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            result = new SettingsSecurityOperationResult(SettingsSecurityChangeResult.Cancelled, "操作已取消。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "移除本地设置密码时发生异常。");
            result = new SettingsSecurityOperationResult(
                SettingsSecurityChangeResult.Unavailable, $"移除本地设置密码失败：{ex.Message}");
        }
        finally
        {
            _gate.Release();
        }

        if (result.IsSuccess)
        {
            RaiseStateChanged();
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<SettingsSecurityOperationResult> RecoverAsync(CancellationToken cancellationToken = default)
    {
        SettingsSecurityOperationResult result;
        var recoveredPendingTransaction = false;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var outcome = await RecoverCoreAsync(cancellationToken).ConfigureAwait(false);
            recoveredPendingTransaction = outcome.Kind == RecoveryKind.Recovered;
            result = outcome.Kind switch
            {
                RecoveryKind.None or RecoveryKind.Recovered =>
                    new SettingsSecurityOperationResult(SettingsSecurityChangeResult.Success),
                RecoveryKind.Unavailable => new SettingsSecurityOperationResult(
                    SettingsSecurityChangeResult.Unavailable,
                    outcome.Message ?? DefaultUnavailableMessage),
                _ => new SettingsSecurityOperationResult(
                    SettingsSecurityChangeResult.RecoveryFailed,
                    outcome.Message ?? DefaultRecoveryFailedMessage)
            };
        }
        catch (OperationCanceledException)
        {
            result = new SettingsSecurityOperationResult(SettingsSecurityChangeResult.Cancelled, "操作已取消。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "恢复设置安全事务时发生异常。");
            result = new SettingsSecurityOperationResult(
                SettingsSecurityChangeResult.RecoveryFailed, $"恢复设置安全事务失败：{ex.Message}");
        }
        finally
        {
            _gate.Release();
        }

        if (recoveredPendingTransaction)
        {
            RaiseStateChanged();
        }

        return result;
    }

    private void RaiseStateChanged()
    {
        var handlers = StateChanged;
        if (handlers == null)
        {
            return;
        }

        foreach (EventHandler handler in handlers.GetInvocationList())
        {
            try
            {
                handler(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "处理本地设置密码状态变更通知时发生异常。");
            }
        }
    }

    private static SettingsSecurityOperationResult? GetStateFailure(SettingsSecurityStatus status)
    {
        return status.State switch
        {
            SettingsSecurityState.Disabled or SettingsSecurityState.Enabled => null,
            SettingsSecurityState.Unavailable => new SettingsSecurityOperationResult(
                SettingsSecurityChangeResult.Unavailable,
                status.ErrorMessage ?? DefaultUnavailableMessage),
            SettingsSecurityState.Corrupted => new SettingsSecurityOperationResult(
                SettingsSecurityChangeResult.Corrupted,
                status.ErrorMessage ?? DefaultCorruptedMessage),
            _ => throw new ArgumentOutOfRangeException(nameof(status))
        };
    }

    private async Task<TrustedState> LoadStateCoreAsync(CancellationToken cancellationToken)
    {
        var recovery = await RecoverCoreAsync(cancellationToken).ConfigureAwait(false);
        if (recovery.Kind is RecoveryKind.Unavailable or RecoveryKind.Failed)
        {
            if (recovery.Kind == RecoveryKind.Unavailable)
            {
                return new TrustedState(
                    new SettingsSecurityStatus(
                        SettingsSecurityState.Unavailable,
                        recovery.Message ?? DefaultUnavailableMessage),
                    null);
            }

            return new TrustedState(
                new SettingsSecurityStatus(
                    SettingsSecurityState.Corrupted,
                    recovery.Message ?? DefaultRecoveryFailedMessage),
                null);
        }

        var recovered = recovery.Kind == RecoveryKind.Recovered;

        var credentialRead = await ReadSafeAsync(CredentialKey, cancellationToken).ConfigureAwait(false);
        if (credentialRead.Status is SettingsSecretReadStatus.Unavailable or SettingsSecretReadStatus.Error)
        {
            return new TrustedState(ToStatus(credentialRead), null);
        }

        var anchorRead = await ReadSafeAsync(AnchorKey, cancellationToken).ConfigureAwait(false);
        if (anchorRead.Status is SettingsSecretReadStatus.Unavailable or SettingsSecretReadStatus.Error)
        {
            return new TrustedState(ToStatus(anchorRead), null);
        }

        if (credentialRead.Status == SettingsSecretReadStatus.NotFound &&
            anchorRead.Status == SettingsSecretReadStatus.NotFound)
        {
            return new TrustedState(
                new SettingsSecurityStatus(SettingsSecurityState.Disabled, null, recovered), null);
        }

        if (credentialRead.Status == SettingsSecretReadStatus.NotFound ||
            anchorRead.Status == SettingsSecretReadStatus.NotFound ||
            credentialRead.Value == null ||
            anchorRead.Value == null)
        {
            _logger.LogError(
                "设置安全凭据与锚点不完整：凭据状态 {CredentialStatus}，锚点状态 {AnchorStatus}。",
                credentialRead.Status,
                anchorRead.Status);
            return new TrustedState(
                new SettingsSecurityStatus(SettingsSecurityState.Corrupted, DefaultCorruptedMessage), null);
        }

        SettingsPasswordCredentialEnvelope? credential;
        SettingsPasswordAnchorEnvelope? anchor;
        try
        {
            credential = JsonSerializer.Deserialize<SettingsPasswordCredentialEnvelope>(
                credentialRead.Value, JsonOptions);
            anchor = JsonSerializer.Deserialize<SettingsPasswordAnchorEnvelope>(
                anchorRead.Value, JsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "设置安全凭据或锚点已损坏，无法解析。");
            return new TrustedState(
                new SettingsSecurityStatus(SettingsSecurityState.Corrupted, DefaultCorruptedMessage), null);
        }

        if (!IsValidCredential(credential) || !IsValidAnchor(anchor) ||
            !IsAnchorConsistent(anchor!, credential!, credentialRead.Value))
        {
            _logger.LogError("设置安全凭据与锚点的修订号或摘要不一致。");
            return new TrustedState(
                new SettingsSecurityStatus(SettingsSecurityState.Corrupted, DefaultCorruptedMessage), null);
        }

        return new TrustedState(
            new SettingsSecurityStatus(SettingsSecurityState.Enabled, null, recovered),
            credential);
    }

    private async Task<RecoveryOutcome> RecoverCoreAsync(CancellationToken cancellationToken)
    {
        var journalRead = await ReadSafeAsync(JournalKey, cancellationToken).ConfigureAwait(false);
        switch (journalRead.Status)
        {
            case SettingsSecretReadStatus.NotFound:
                return RecoveryOutcome.None;
            case SettingsSecretReadStatus.Unavailable:
                return new RecoveryOutcome(
                    RecoveryKind.Unavailable, journalRead.ErrorMessage ?? DefaultUnavailableMessage);
            case SettingsSecretReadStatus.Error:
                return new RecoveryOutcome(
                    RecoveryKind.Failed, journalRead.ErrorMessage ?? DefaultRecoveryFailedMessage);
            case SettingsSecretReadStatus.Found when journalRead.Value == null:
                return new RecoveryOutcome(RecoveryKind.Failed, DefaultRecoveryFailedMessage);
        }

        SettingsSecurityJournalEnvelope? journal;
        try
        {
            journal = JsonSerializer.Deserialize<SettingsSecurityJournalEnvelope>(
                journalRead.Value!, JsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "设置安全事务日志已损坏，无法解析。");
            return new RecoveryOutcome(
                RecoveryKind.Failed, "设置安全事务日志已损坏，已拒绝访问设置。");
        }

        if (!TryValidateJournal(journal, out var credentialBytes, out var anchorBytes))
        {
            _logger.LogError("设置安全事务日志内容不完整或校验失败。");
            return new RecoveryOutcome(
                RecoveryKind.Failed, "设置安全事务日志内容不完整或校验失败，已拒绝访问设置。");
        }

        var outcome = await ApplyJournalCoreAsync(journal!, credentialBytes, anchorBytes, cancellationToken)
            .ConfigureAwait(false);
        if (outcome.Kind == RecoveryKind.Recovered)
        {
            _logger.LogWarning(
                "已恢复未完成的设置安全事务 {TransactionId}（目标：{Target}）。",
                journal!.TransactionId,
                journal.Remove ? "移除密码" : "写入新密码");
        }

        return outcome;
    }

    private async Task<SettingsSecurityOperationResult> CommitCoreAsync(
        SettingsPasswordCredentialEnvelope? credential,
        bool remove,
        CancellationToken cancellationToken)
    {
        var journal = new SettingsSecurityJournalEnvelope
        {
            SchemaVersion = JournalSchemaVersion,
            TransactionId = Guid.NewGuid().ToString("N"),
            Remove = remove
        };

        byte[]? credentialBytes = null;
        byte[]? anchorBytes = null;
        if (!remove)
        {
            if (credential == null)
            {
                throw new ArgumentNullException(nameof(credential));
            }

            credentialBytes = JsonSerializer.SerializeToUtf8Bytes(credential, JsonOptions);
            var anchor = new SettingsPasswordAnchorEnvelope
            {
                SchemaVersion = AnchorSchemaVersion,
                Revision = credential.Revision,
                CredentialDigest = ComputeDigest(credentialBytes)
            };
            anchorBytes = JsonSerializer.SerializeToUtf8Bytes(anchor, JsonOptions);
            journal.CredentialPayload = Convert.ToBase64String(credentialBytes);
            journal.AnchorPayload = Convert.ToBase64String(anchorBytes);
        }

        var journalBytes = JsonSerializer.SerializeToUtf8Bytes(journal, JsonOptions);
        try
        {
            await _store.WriteAsync(JournalKey, journalBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "无法写入设置安全事务日志。");
            return new SettingsSecurityOperationResult(
                SettingsSecurityChangeResult.Unavailable,
                $"无法写入系统安全存储的事务日志：{ex.Message}");
        }

        var outcome = await ApplyJournalCoreAsync(journal, credentialBytes, anchorBytes, cancellationToken)
            .ConfigureAwait(false);
        return outcome.Kind switch
        {
            RecoveryKind.Recovered => new SettingsSecurityOperationResult(SettingsSecurityChangeResult.Success),
            RecoveryKind.Unavailable => new SettingsSecurityOperationResult(
                SettingsSecurityChangeResult.Unavailable,
                outcome.Message ?? DefaultUnavailableMessage),
            _ => new SettingsSecurityOperationResult(
                SettingsSecurityChangeResult.RecoveryFailed,
                outcome.Message ?? DefaultRecoveryFailedMessage)
        };
    }

    private async Task<RecoveryOutcome> ApplyJournalCoreAsync(
        SettingsSecurityJournalEnvelope journal,
        byte[]? credentialBytes,
        byte[]? anchorBytes,
        CancellationToken cancellationToken)
    {
        try
        {
            if (journal.Remove)
            {
                // 先删除校验凭据，使旧的密码立即失效，再清理锚点和事务日志。
                await _store.DeleteAsync(CredentialKey, cancellationToken).ConfigureAwait(false);
                await _store.DeleteAsync(AnchorKey, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                if (credentialBytes == null || anchorBytes == null)
                {
                    throw new InvalidOperationException("事务日志缺少目标载荷。");
                }

                // 两步写入都是幂等的；若中途中断，下次恢复会重新写入完整的目标载荷。
                await _store.WriteAsync(CredentialKey, credentialBytes, cancellationToken).ConfigureAwait(false);
                await _store.WriteAsync(AnchorKey, anchorBytes, cancellationToken).ConfigureAwait(false);
            }

            // 只有目标状态全部写入或删除后，才清除事务日志。
            await _store.DeleteAsync(JournalKey, cancellationToken).ConfigureAwait(false);
            return new RecoveryOutcome(RecoveryKind.Recovered, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (SettingsSecretStoreUnavailableException ex)
        {
            _logger.LogError(ex, "提交设置安全事务时平台安全存储不可用。");
            return new RecoveryOutcome(
                RecoveryKind.Unavailable,
                $"系统安全存储暂时不可用，设置安全的更改尚未完成：{ex.Message}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "提交设置安全事务时发生异常。");
            return new RecoveryOutcome(
                RecoveryKind.Failed,
                $"提交设置安全的更改失败：{ex.Message}");
        }
    }

    private async Task<SettingsSecretReadResult> ReadSafeAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            return await _store.ReadAsync(key, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "读取平台安全存储 {DisplayName} 时发生异常。", _store.DisplayName);
            return SettingsSecretReadResult.Unavailable($"读取系统安全存储失败：{ex.Message}");
        }
    }

    private static SettingsSecurityStatus ToStatus(SettingsSecretReadResult result)
    {
        return result.Status == SettingsSecretReadStatus.Error
            ? new SettingsSecurityStatus(
                SettingsSecurityState.Corrupted,
                result.ErrorMessage ?? DefaultCorruptedMessage)
            : new SettingsSecurityStatus(
                SettingsSecurityState.Unavailable,
                result.ErrorMessage ?? DefaultUnavailableMessage);
    }

    private static string ComputeDigest(byte[] payload)
    {
        return Convert.ToBase64String(SHA256.HashData(payload));
    }

    private static bool IsValidCredential(SettingsPasswordCredentialEnvelope? credential)
    {
        return credential is
        {
            SchemaVersion: CredentialSchemaVersion,
            Revision: >= 1,
            Record: not null
        };
    }

    private static bool IsValidAnchor(SettingsPasswordAnchorEnvelope? anchor)
    {
        return anchor is
        {
            SchemaVersion: AnchorSchemaVersion,
            Revision: >= 1
        } && !string.IsNullOrEmpty(anchor.CredentialDigest);
    }

    private static bool IsAnchorConsistent(
        SettingsPasswordAnchorEnvelope anchor,
        SettingsPasswordCredentialEnvelope credential,
        byte[] credentialPayload)
    {
        if (!IsValidCredential(credential) || !IsValidAnchor(anchor) || anchor.Revision != credential.Revision)
        {
            return false;
        }

        byte[] expectedDigest;
        try
        {
            expectedDigest = Convert.FromBase64String(anchor.CredentialDigest);
        }
        catch (FormatException)
        {
            return false;
        }

        var actualDigest = SHA256.HashData(credentialPayload);
        try
        {
            return expectedDigest.Length == actualDigest.Length &&
                   CryptographicOperations.FixedTimeEquals(expectedDigest, actualDigest);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(actualDigest);
            CryptographicOperations.ZeroMemory(expectedDigest);
        }
    }

    private static bool TryValidateJournal(
        SettingsSecurityJournalEnvelope? journal,
        out byte[]? credentialBytes,
        out byte[]? anchorBytes)
    {
        credentialBytes = null;
        anchorBytes = null;

        if (journal is not
            {
                SchemaVersion: JournalSchemaVersion,
                TransactionId: not null
            } || string.IsNullOrWhiteSpace(journal.TransactionId))
        {
            return false;
        }

        if (journal.Remove)
        {
            return journal.CredentialPayload == null && journal.AnchorPayload == null;
        }

        if (string.IsNullOrEmpty(journal.CredentialPayload) || string.IsNullOrEmpty(journal.AnchorPayload))
        {
            return false;
        }

        try
        {
            credentialBytes = Convert.FromBase64String(journal.CredentialPayload);
            anchorBytes = Convert.FromBase64String(journal.AnchorPayload);
        }
        catch (FormatException)
        {
            credentialBytes = null;
            anchorBytes = null;
            return false;
        }

        try
        {
            var credential = JsonSerializer.Deserialize<SettingsPasswordCredentialEnvelope>(
                credentialBytes, JsonOptions);
            var anchor = JsonSerializer.Deserialize<SettingsPasswordAnchorEnvelope>(anchorBytes, JsonOptions);
            return IsValidCredential(credential) &&
                   IsValidAnchor(anchor) &&
                   IsAnchorConsistent(anchor!, credential!, credentialBytes);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private enum RecoveryKind
    {
        None,
        Recovered,
        Failed,
        Unavailable
    }

    private sealed record RecoveryOutcome(RecoveryKind Kind, string? Message)
    {
        public static RecoveryOutcome None { get; } = new(RecoveryKind.None, null);
    }

    private sealed record TrustedState(
        SettingsSecurityStatus Status,
        SettingsPasswordCredentialEnvelope? Credential);
}

internal sealed class SettingsPasswordCredentialEnvelope
{
    public int SchemaVersion { get; set; }

    public long Revision { get; set; }

    public SettingsPasswordHashRecord? Record { get; set; }
}

internal sealed class SettingsPasswordAnchorEnvelope
{
    public int SchemaVersion { get; set; }

    public long Revision { get; set; }

    public string CredentialDigest { get; set; } = string.Empty;
}

internal sealed class SettingsSecurityJournalEnvelope
{
    public int SchemaVersion { get; set; }

    public string TransactionId { get; set; } = string.Empty;

    /// <summary>
    /// 为 true 时表示目标状态是移除本地设置密码；否则目标状态由两份载荷给出。
    /// </summary>
    public bool Remove { get; set; }

    public string? CredentialPayload { get; set; }

    public string? AnchorPayload { get; set; }
}
