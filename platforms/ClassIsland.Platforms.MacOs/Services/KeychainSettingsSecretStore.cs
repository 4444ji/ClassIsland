using System.Runtime.InteropServices;
using System.Text;
using ClassIsland.Platforms.Abstraction.Services;

namespace ClassIsland.Platforms.MacOs.Services;

/// <summary>
/// 使用 macOS 钥匙串（Keychain）通用密码项保护设置安全数据的存储实现。
/// </summary>
/// <remarks>
/// 每个逻辑名称对应当前用户默认钥匙串中的一个通用密码项，服务名固定为 <see cref="ServiceName"/>，
/// 账户名为逻辑名称。数据由系统钥匙串保护，访问控制与解锁提示由系统负责。
/// </remarks>
public sealed class KeychainSettingsSecretStore : ISettingsSecretStore
{
    private const string ServiceName = "ClassIsland.SettingsSecurity";
    private const string SecurityFramework = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundationFramework = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    private const int ErrSecSuccess = 0;
    private const int ErrSecItemNotFound = -25300;

    /// <inheritdoc />
    public string DisplayName => "macOS 钥匙串";

    /// <inheritdoc />
    public Task<SettingsSecretReadResult> ReadAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        cancellationToken.ThrowIfCancellationRequested();

        var serviceBytes = Encoding.UTF8.GetBytes(ServiceName);
        var accountBytes = Encoding.UTF8.GetBytes(key);
        var status = SecKeychainFindGenericPassword(
            IntPtr.Zero,
            (uint)serviceBytes.Length,
            serviceBytes,
            (uint)accountBytes.Length,
            accountBytes,
            out var passwordLength,
            out var passwordData,
            out var itemRef);
        try
        {
            if (status == ErrSecItemNotFound)
            {
                return Task.FromResult(SettingsSecretReadResult.NotFound());
            }

            if (status != ErrSecSuccess)
            {
                return Task.FromResult(SettingsSecretReadResult.Unavailable(
                    $"无法从 macOS 钥匙串读取受保护数据（OSStatus {status}）。请确认登录钥匙串已解锁。"));
            }

            try
            {
                if (passwordData == IntPtr.Zero && passwordLength > 0)
                {
                    return Task.FromResult(SettingsSecretReadResult.Error(
                        "macOS 钥匙串返回了无效的数据指针。"));
                }

                var value = new byte[passwordLength];
                if (passwordLength > 0)
                {
                    Marshal.Copy(passwordData, value, 0, checked((int)passwordLength));
                }

                return Task.FromResult(SettingsSecretReadResult.Found(value));
            }
            finally
            {
                if (passwordData != IntPtr.Zero)
                {
                    SecKeychainItemFreeContent(IntPtr.Zero, passwordData);
                }
            }
        }
        finally
        {
            if (itemRef != IntPtr.Zero)
            {
                CFRelease(itemRef);
            }
        }
    }

    /// <inheritdoc />
    public Task WriteAsync(
        string key,
        byte[] value,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);
        cancellationToken.ThrowIfCancellationRequested();

        var serviceBytes = Encoding.UTF8.GetBytes(ServiceName);
        var accountBytes = Encoding.UTF8.GetBytes(key);
        var findStatus = SecKeychainFindGenericPassword(
            IntPtr.Zero,
            (uint)serviceBytes.Length,
            serviceBytes,
            (uint)accountBytes.Length,
            accountBytes,
            out _,
            out var existingData,
            out var existingItemRef);
        try
        {
            if (findStatus == ErrSecSuccess && existingItemRef != IntPtr.Zero)
            {
                var modifyStatus = SecKeychainItemModifyAttributesAndData(
                    existingItemRef,
                    IntPtr.Zero,
                    (uint)value.Length,
                    value);
                if (modifyStatus != ErrSecSuccess)
                {
                    throw new SettingsSecretStoreUnavailableException(
                        $"无法更新 macOS 钥匙串中的受保护数据（OSStatus {modifyStatus}）。");
                }

                return Task.CompletedTask;
            }

            if (findStatus != ErrSecItemNotFound && findStatus != ErrSecSuccess)
            {
                throw new SettingsSecretStoreUnavailableException(
                    $"无法访问 macOS 钥匙串（OSStatus {findStatus}）。请确认登录钥匙串已解锁。");
            }
        }
        finally
        {
            if (existingData != IntPtr.Zero)
            {
                SecKeychainItemFreeContent(IntPtr.Zero, existingData);
            }

            if (existingItemRef != IntPtr.Zero)
            {
                CFRelease(existingItemRef);
            }
        }

        var addStatus = SecKeychainAddGenericPassword(
            IntPtr.Zero,
            (uint)serviceBytes.Length,
            serviceBytes,
            (uint)accountBytes.Length,
            accountBytes,
            (uint)value.Length,
            value,
            out var newItemRef);
        if (newItemRef != IntPtr.Zero)
        {
            CFRelease(newItemRef);
        }

        if (addStatus != ErrSecSuccess)
        {
            throw new SettingsSecretStoreUnavailableException(
                $"无法向 macOS 钥匙串写入受保护数据（OSStatus {addStatus}）。请确认登录钥匙串已解锁。");
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        cancellationToken.ThrowIfCancellationRequested();

        var serviceBytes = Encoding.UTF8.GetBytes(ServiceName);
        var accountBytes = Encoding.UTF8.GetBytes(key);
        var findStatus = SecKeychainFindGenericPassword(
            IntPtr.Zero,
            (uint)serviceBytes.Length,
            serviceBytes,
            (uint)accountBytes.Length,
            accountBytes,
            out _,
            out var existingData,
            out var existingItemRef);
        try
        {
            if (findStatus == ErrSecItemNotFound)
            {
                return Task.CompletedTask;
            }

            if (findStatus != ErrSecSuccess || existingItemRef == IntPtr.Zero)
            {
                throw new SettingsSecretStoreUnavailableException(
                    $"无法访问 macOS 钥匙串（OSStatus {findStatus}）。请确认登录钥匙串已解锁。");
            }

            var deleteStatus = SecKeychainItemDelete(existingItemRef);
            if (deleteStatus != ErrSecSuccess && deleteStatus != ErrSecItemNotFound)
            {
                throw new SettingsSecretStoreUnavailableException(
                    $"无法删除 macOS 钥匙串中的受保护数据（OSStatus {deleteStatus}）。");
            }

            return Task.CompletedTask;
        }
        finally
        {
            if (existingData != IntPtr.Zero)
            {
                SecKeychainItemFreeContent(IntPtr.Zero, existingData);
            }

            if (existingItemRef != IntPtr.Zero)
            {
                CFRelease(existingItemRef);
            }
        }
    }

    [DllImport(SecurityFramework, CallingConvention = CallingConvention.Cdecl)]
    private static extern int SecKeychainAddGenericPassword(
        IntPtr keychain,
        uint serviceNameLength,
        byte[] serviceName,
        uint accountNameLength,
        byte[] accountName,
        uint passwordLength,
        byte[] passwordData,
        out IntPtr itemRef);

    [DllImport(SecurityFramework, CallingConvention = CallingConvention.Cdecl)]
    private static extern int SecKeychainFindGenericPassword(
        IntPtr keychain,
        uint serviceNameLength,
        byte[] serviceName,
        uint accountNameLength,
        byte[] accountName,
        out uint passwordLength,
        out IntPtr passwordData,
        out IntPtr itemRef);

    [DllImport(SecurityFramework, CallingConvention = CallingConvention.Cdecl)]
    private static extern int SecKeychainItemModifyAttributesAndData(
        IntPtr itemRef,
        IntPtr attrList,
        uint length,
        byte[] data);

    [DllImport(SecurityFramework, CallingConvention = CallingConvention.Cdecl)]
    private static extern int SecKeychainItemDelete(IntPtr itemRef);

    [DllImport(SecurityFramework, CallingConvention = CallingConvention.Cdecl)]
    private static extern int SecKeychainItemFreeContent(IntPtr attrList, IntPtr data);

    [DllImport(CoreFoundationFramework, CallingConvention = CallingConvention.Cdecl)]
    private static extern void CFRelease(IntPtr cf);
}
