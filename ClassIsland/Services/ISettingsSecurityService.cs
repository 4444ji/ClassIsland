using System;
using System.Threading;
using System.Threading.Tasks;

namespace ClassIsland.Services;

/// <summary>
/// 本地设置密码保护的状态。
/// </summary>
public enum SettingsSecurityState
{
    /// <summary>
    /// 尚未设置本地设置密码，打开设置前不需要验证。
    /// </summary>
    Disabled,

    /// <summary>
    /// 已设置本地设置密码，打开设置前必须验证。
    /// </summary>
    Enabled,

    /// <summary>
    /// 平台安全存储不可用，无法确认保护状态。出于安全考虑必须拒绝访问设置。
    /// </summary>
    Unavailable,

    /// <summary>
    /// 受保护的数据缺失、损坏或无法通过锚点校验。出于安全考虑必须拒绝访问设置。
    /// </summary>
    Corrupted
}

/// <summary>
/// 本地设置密码保护状态快照。
/// </summary>
/// <param name="State">保护状态。</param>
/// <param name="ErrorMessage">状态异常时的说明。</param>
/// <param name="RecoveredFromJournal">本次读取是否完成了先前未提交的事务。</param>
public sealed record SettingsSecurityStatus(
    SettingsSecurityState State,
    string? ErrorMessage = null,
    bool RecoveredFromJournal = false);

/// <summary>
/// 本地设置密码验证的结果。
/// </summary>
public enum SettingsSecurityVerificationResult
{
    /// <summary>
    /// 密码正确。
    /// </summary>
    Verified,

    /// <summary>
    /// 密码不正确。
    /// </summary>
    IncorrectPassword,

    /// <summary>
    /// 尚未设置本地设置密码。
    /// </summary>
    NotConfigured,

    /// <summary>
    /// 平台安全存储不可用。
    /// </summary>
    Unavailable,

    /// <summary>
    /// 受保护的数据损坏或无法通过锚点校验。
    /// </summary>
    Corrupted,

    /// <summary>
    /// 操作被取消。
    /// </summary>
    Cancelled
}

/// <summary>
/// 修改本地设置密码相关操作的结果代码。
/// </summary>
public enum SettingsSecurityChangeResult
{
    /// <summary>
    /// 操作成功。
    /// </summary>
    Success,

    /// <summary>
    /// 当前密码不正确。
    /// </summary>
    IncorrectPassword,

    /// <summary>
    /// 新密码为空。
    /// </summary>
    InvalidPassword,

    /// <summary>
    /// 已经设置了本地设置密码。
    /// </summary>
    AlreadyConfigured,

    /// <summary>
    /// 尚未设置本地设置密码。
    /// </summary>
    NotConfigured,

    /// <summary>
    /// 平台安全存储不可用，或事务暂时无法提交。
    /// </summary>
    Unavailable,

    /// <summary>
    /// 受保护的数据损坏或无法通过锚点校验。
    /// </summary>
    Corrupted,

    /// <summary>
    /// 未完成事务恢复或提交失败。事务日志会保留，以便下次自动重试。
    /// </summary>
    RecoveryFailed,

    /// <summary>
    /// 操作被取消。
    /// </summary>
    Cancelled
}

/// <summary>
/// 设置、修改、移除或恢复本地设置密码保护的结果。
/// </summary>
/// <param name="Result">结果代码。</param>
/// <param name="ErrorMessage">面向用户的错误说明，成功时为空。</param>
public sealed record SettingsSecurityOperationResult(
    SettingsSecurityChangeResult Result,
    string? ErrorMessage = null)
{
    /// <summary>
    /// 操作是否成功。
    /// </summary>
    public bool IsSuccess => Result == SettingsSecurityChangeResult.Success;
}

/// <summary>
/// 本地设置密码保护服务。
/// </summary>
/// <remarks>
/// 本服务只负责 Settings 的本地密码校验记录，不替代、也不绕过原有的集控管理授权。
/// 密码只以 Argon2id 哈希记录的形态存在，并且该记录与其事务锚点都只保存在平台安全存储中。
/// </remarks>
public interface ISettingsSecurityService
{
    /// <summary>
    /// 本地设置密码的保护状态或校验记录在成功提交后引发。
    /// </summary>
    /// <remarks>
    /// 事件可能在后台线程上引发。界面订阅者应切换到 UI 线程，再重新读取 <see cref="GetStatusAsync"/>。
    /// 读取状态或验证密码不会引发此事件。
    /// </remarks>
    event EventHandler? StateChanged;

    /// <summary>
    /// 读取当前保护状态。若存在未提交的事务，会先自动完成恢复。
    /// </summary>
    /// <param name="cancellationToken">取消标记。</param>
    Task<SettingsSecurityStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 验证本地设置密码。只有返回 <see cref="SettingsSecurityVerificationResult.Verified"/> 才表示验证通过。
    /// </summary>
    /// <param name="password">用户输入的密码。</param>
    /// <param name="cancellationToken">取消标记。</param>
    Task<SettingsSecurityVerificationResult> VerifyPasswordAsync(
        string password,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 在尚未设置密码时设置本地设置密码。
    /// </summary>
    /// <param name="password">新密码。</param>
    /// <param name="cancellationToken">取消标记。</param>
    Task<SettingsSecurityOperationResult> SetPasswordAsync(
        string password,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 验证当前密码后修改本地设置密码。
    /// </summary>
    /// <param name="currentPassword">当前密码。</param>
    /// <param name="newPassword">新密码。</param>
    /// <param name="cancellationToken">取消标记。</param>
    Task<SettingsSecurityOperationResult> ChangePasswordAsync(
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 验证当前密码后移除本地设置密码。
    /// </summary>
    /// <param name="currentPassword">当前密码。</param>
    /// <param name="cancellationToken">取消标记。</param>
    Task<SettingsSecurityOperationResult> RemovePasswordAsync(
        string currentPassword,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 显式执行未完成事务的恢复。正常情况下读取状态时会自动执行，此方法用于需要主动重试的场景。
    /// </summary>
    /// <param name="cancellationToken">取消标记。</param>
    Task<SettingsSecurityOperationResult> RecoverAsync(CancellationToken cancellationToken = default);
}
