using System.Security.Cryptography;
using System.Text;
using ClassIsland.Core;
using ClassIsland.Platforms.Abstraction.Services;

namespace ClassIsland.Platform.Windows.Services;

/// <summary>
/// 使用 Windows DPAPI（当前用户范围）保护设置安全数据的存储实现。
/// </summary>
/// <remarks>
/// 每个逻辑名称对应一个独立文件。写入时先完成 DPAPI 保护并写到同目录临时文件，再原子替换目标文件，
/// 因此同名的并发读取或中断不会看到部分写入的内容。文件内容同时绑定逻辑名称，防止不同条目之间被调换。
/// </remarks>
public sealed class WindowsSettingsSecretStore : ISettingsSecretStore
{
    private const byte FormatVersion = 1;

    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("CISEC1");
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ClassIsland.SettingsSecurity.DPAPI.v1");

    private readonly string _directory;

    /// <summary>
    /// 创建使用默认应用数据目录的存储。
    /// </summary>
    public WindowsSettingsSecretStore()
        : this(Path.Combine(CommonDirectories.AppDataFolderPath, "SettingsSecurity"))
    {
    }

    /// <summary>
    /// 创建使用指定目录的存储。
    /// </summary>
    /// <param name="directory">存放 DPAPI 保护文件的目录。</param>
    public WindowsSettingsSecretStore(string directory)
    {
        _directory = directory;
    }

    /// <inheritdoc />
    public string DisplayName => "Windows DPAPI（当前用户）";

    /// <inheritdoc />
    public async Task<SettingsSecretReadResult> ReadAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        cancellationToken.ThrowIfCancellationRequested();

        var path = GetPath(key);
        byte[] protectedPayload;
        try
        {
            if (!File.Exists(path))
            {
                return SettingsSecretReadResult.NotFound();
            }

            protectedPayload = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return SettingsSecretReadResult.Error($"无法读取 Windows 受保护数据：{ex.Message}");
        }

        byte[] payload;
        try
        {
            payload = ProtectedData.Unprotect(protectedPayload, Entropy, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException ex)
        {
            return SettingsSecretReadResult.Error(
                $"无法使用 Windows DPAPI 解密设置安全数据，数据可能已损坏或属于其他用户：{ex.Message}");
        }

        try
        {
            var keyLengthOffset = Magic.Length + 1;
            if (payload.Length < keyLengthOffset + sizeof(ushort) ||
                !payload.AsSpan(0, Magic.Length).SequenceEqual(Magic) ||
                payload[Magic.Length] != FormatVersion)
            {
                return SettingsSecretReadResult.Error("Windows DPAPI 保护数据的格式无法识别。");
            }

            var keyLength = BitConverter.ToUInt16(payload, keyLengthOffset);
            var keyOffset = keyLengthOffset + sizeof(ushort);
            if (payload.Length < keyOffset + keyLength)
            {
                return SettingsSecretReadResult.Error("Windows DPAPI 保护数据的长度无效。");
            }

            var storedKey = Encoding.UTF8.GetString(payload, keyOffset, keyLength);
            if (!string.Equals(storedKey, key, StringComparison.Ordinal))
            {
                return SettingsSecretReadResult.Error("Windows DPAPI 保护数据与请求的存储名称不匹配。");
            }

            var valueOffset = keyOffset + keyLength;
            return SettingsSecretReadResult.Found(payload.AsSpan(valueOffset).ToArray());
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
        }
    }

    /// <inheritdoc />
    public async Task WriteAsync(
        string key,
        byte[] value,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);
        cancellationToken.ThrowIfCancellationRequested();

        var path = GetPath(key);
        var plaintext = BuildPayload(key, value);
        byte[] protectedPayload;
        try
        {
            protectedPayload = ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.CurrentUser);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        cancellationToken.ThrowIfCancellationRequested();

        string? temporaryPath = null;
        try
        {
            Directory.CreateDirectory(_directory);
            temporaryPath = Path.Combine(_directory, $".{Guid.NewGuid():N}.tmp");
            await File.WriteAllBytesAsync(temporaryPath, protectedPayload, cancellationToken).ConfigureAwait(false);
            File.Move(temporaryPath, path, true);
            temporaryPath = null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new SettingsSecretStoreUnavailableException(
                $"无法写入 Windows DPAPI 受保护数据：{ex.Message}", ex);
        }
        finally
        {
            if (temporaryPath != null)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception)
                {
                    // 临时文件清理失败不应覆盖原始异常。
                }
            }
        }
    }

    /// <inheritdoc />
    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var path = GetPath(key);
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return Task.CompletedTask;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SettingsSecretStoreUnavailableException(
                $"无法删除 Windows DPAPI 受保护数据：{ex.Message}", ex);
        }
    }

    private string GetPath(string key)
    {
        var keyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(_directory, $"secret-{keyHash}.dat");
    }

    private static byte[] BuildPayload(string key, byte[] value)
    {
        var keyBytes = Encoding.UTF8.GetBytes(key);
        if (keyBytes.Length > ushort.MaxValue)
        {
            throw new ArgumentException("存储名称过长。", nameof(key));
        }

        var payload = new byte[Magic.Length + 1 + sizeof(ushort) + keyBytes.Length + value.Length];
        var offset = 0;
        Magic.CopyTo(payload, offset);
        offset += Magic.Length;
        payload[offset++] = FormatVersion;
        BitConverter.TryWriteBytes(payload.AsSpan(offset, sizeof(ushort)), (ushort)keyBytes.Length);
        offset += sizeof(ushort);
        keyBytes.CopyTo(payload, offset);
        offset += keyBytes.Length;
        value.CopyTo(payload, offset);
        return payload;
    }
}
