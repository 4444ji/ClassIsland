using ClassIsland.Platforms.Abstraction.Services;

namespace ClassIsland.Platforms.Abstraction.Stubs.Services;

/// <summary>
/// 当前平台未提供安全存储实现时使用的占位实现。所有操作都视为安全存储不可用。
/// </summary>
public class SettingsSecretStoreStub : ISettingsSecretStore
{
    /// <inheritdoc />
    public string DisplayName => "未提供平台安全存储";

    /// <inheritdoc />
    public Task<SettingsSecretReadResult> ReadAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(SettingsSecretReadResult.Unavailable("当前平台未提供设置安全存储实现。"));
    }

    /// <inheritdoc />
    public Task WriteAsync(string key, byte[] value, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        throw new SettingsSecretStoreUnavailableException("当前平台未提供设置安全存储实现。");
    }

    /// <inheritdoc />
    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        throw new SettingsSecretStoreUnavailableException("当前平台未提供设置安全存储实现。");
    }
}
