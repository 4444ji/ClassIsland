namespace ClassIsland.Platforms.Abstraction.Services;

/// <summary>
/// 设置安全数据在平台安全存储中的读取状态。
/// </summary>
public enum SettingsSecretReadStatus
{
    /// <summary>
    /// 已找到并成功解保护。
    /// </summary>
    Found,

    /// <summary>
    /// 存储中不存在该名称的数据。
    /// </summary>
    NotFound,

    /// <summary>
    /// 当前平台的安全存储不可用（例如密钥环未运行或已被锁定）。
    /// </summary>
    Unavailable,

    /// <summary>
    /// 安全存储可用，但读取或解保护失败（例如受保护数据已损坏）。
    /// </summary>
    Error
}

/// <summary>
/// 平台安全存储的读取结果。
/// </summary>
/// <param name="Status">读取状态。</param>
/// <param name="Value">读取到的明文数据，仅在 <see cref="SettingsSecretReadStatus.Found"/> 时非空。</param>
/// <param name="ErrorMessage">失败时的诊断信息。</param>
public sealed record SettingsSecretReadResult(
    SettingsSecretReadStatus Status,
    byte[]? Value = null,
    string? ErrorMessage = null)
{
    /// <summary>
    /// 创建读取成功的结果。
    /// </summary>
    public static SettingsSecretReadResult Found(byte[] value) =>
        new(SettingsSecretReadStatus.Found, value ?? throw new ArgumentNullException(nameof(value)));

    /// <summary>
    /// 创建数据不存在的结果。
    /// </summary>
    public static SettingsSecretReadResult NotFound() =>
        new(SettingsSecretReadStatus.NotFound);

    /// <summary>
    /// 创建安全存储不可用的结果。
    /// </summary>
    public static SettingsSecretReadResult Unavailable(string? errorMessage = null) =>
        new(SettingsSecretReadStatus.Unavailable, null, errorMessage);

    /// <summary>
    /// 创建读取失败的结果。
    /// </summary>
    public static SettingsSecretReadResult Error(string? errorMessage = null) =>
        new(SettingsSecretReadStatus.Error, null, errorMessage);
}

/// <summary>
/// 平台安全存储不可用或操作被系统拒绝时引发的异常。
/// </summary>
public sealed class SettingsSecretStoreUnavailableException : Exception
{
    /// <summary>
    /// 初始化异常。
    /// </summary>
    public SettingsSecretStoreUnavailableException(string message) : base(message)
    {
    }

    /// <summary>
    /// 初始化异常。
    /// </summary>
    public SettingsSecretStoreUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// 平台提供的设置安全数据保护与锚点存储。
/// </summary>
/// <remarks>
/// 实现必须把数据绑定到当前操作系统用户，并对相同名称的写入保证整体替换语义：
/// 写入失败或进程中断时，读取到的只能是完整的旧值或完整的新值，不能出现部分写入的内容。
/// 传入的数据已经是上层构造的受保护语义载荷，本接口负责的是平台级凭据保护与隔离存储。
/// </remarks>
public interface ISettingsSecretStore
{
    /// <summary>
    /// 平台安全存储的名称，用于日志和界面提示。
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    /// 读取并解保护指定名称的数据。
    /// </summary>
    /// <param name="key">逻辑名称，由调用方定义。</param>
    /// <param name="cancellationToken">取消标记。</param>
    Task<SettingsSecretReadResult> ReadAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// 保护并写入指定名称的数据，覆盖同名的旧值。
    /// </summary>
    /// <param name="key">逻辑名称，由调用方定义。</param>
    /// <param name="value">要由平台保护的明文数据。</param>
    /// <param name="cancellationToken">取消标记。</param>
    /// <exception cref="SettingsSecretStoreUnavailableException">平台安全存储不可用或操作失败。</exception>
    Task WriteAsync(string key, byte[] value, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删除指定名称的数据。数据不存在时视为成功。
    /// </summary>
    /// <param name="key">逻辑名称，由调用方定义。</param>
    /// <param name="cancellationToken">取消标记。</param>
    /// <exception cref="SettingsSecretStoreUnavailableException">平台安全存储不可用或操作失败。</exception>
    Task DeleteAsync(string key, CancellationToken cancellationToken = default);
}
