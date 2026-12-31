using ClassIsland.Platforms.Abstraction.Services;
using Tmds.DBus;

namespace ClassIsland.Platforms.Linux.Services;

/// <summary>
/// 使用 freedesktop Secret Service（org.freedesktop.secrets）保护设置安全数据的存储实现。
/// </summary>
/// <remarks>
/// 每个逻辑名称对应当前用户默认集合（default）中的一个 Secret Item，并通过
/// <c>application</c>、<c>purpose</c>、<c>key</c> 属性定位。明文仅通过临时的 plain 会话在本地
/// D-Bus 上传输，写入和读取都会把数据交给系统密钥环守护进程（如 gnome-keyring 或 KWallet）保护。
/// 当会话总线不可用、未提供 Secret Service、没有默认集合或解锁请求被拒绝时，操作会报告安全存储不可用。
/// </remarks>
public sealed class SecretServiceSettingsSecretStore : ISettingsSecretStore
{
    private const string BusName = "org.freedesktop.secrets";
    private const string DefaultAlias = "default";

    private static readonly ObjectPath ServicePath = new("/org/freedesktop/secrets");

    private static readonly string[] AttributeNames = ["application", "purpose", "key"];

    private readonly SemaphoreSlim _connectionGate = new(1, 1);
    private Connection? _connection;

    /// <inheritdoc />
    public string DisplayName => "Linux Secret Service 密钥环";

    /// <inheritdoc />
    public async Task<SettingsSecretReadResult> ReadAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        cancellationToken.ThrowIfCancellationRequested();

        Connection? connection = null;
        try
        {
            connection = await GetConnectionAsync(cancellationToken).ConfigureAwait(false);
            var service = connection.CreateProxy<ISecretServiceProxy>(BusName, ServicePath);
            var collectionPath = await ReadDefaultCollectionAsync(service).ConfigureAwait(false);
            var collection = connection.CreateProxy<ISecretCollectionProxy>(BusName, collectionPath);

            cancellationToken.ThrowIfCancellationRequested();
            var items = await collection.SearchItemsAsync(CreateVariantDictionary(CreateAttributes(key)))
                .ConfigureAwait(false);
            if (items.Length == 0)
            {
                return SettingsSecretReadResult.NotFound();
            }

            var itemPath = items[0];
            await UnlockItemsAsync(connection, service, items, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
            var sessionPath = await OpenPlainSessionAsync(service, cancellationToken).ConfigureAwait(false);
            try
            {
                var item = connection.CreateProxy<ISecretItemProxy>(BusName, itemPath);
                cancellationToken.ThrowIfCancellationRequested();
                var secret = await item.GetSecretAsync(sessionPath).ConfigureAwait(false);
                return SettingsSecretReadResult.Found(secret.value ?? Array.Empty<byte>());
            }
            finally
            {
                await CloseSessionQuietlyAsync(connection, sessionPath).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (SettingsSecretStoreUnavailableException ex)
        {
            ResetConnection(connection);
            return SettingsSecretReadResult.Unavailable(ex.Message);
        }
        catch (DBusException ex)
        {
            ResetConnection(connection);
            return SettingsSecretReadResult.Unavailable(Describe(ex));
        }
        catch (Exception ex) when (ex is DisconnectedException or ConnectException or IOException)
        {
            ResetConnection(connection);
            return SettingsSecretReadResult.Unavailable($"无法连接到 Linux Secret Service：{ex.Message}");
        }
        catch (Exception ex)
        {
            ResetConnection(connection);
            return SettingsSecretReadResult.Error($"读取 Linux Secret Service 时发生异常：{ex.Message}");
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

        Connection? connection = null;
        try
        {
            connection = await GetConnectionAsync(cancellationToken).ConfigureAwait(false);
            var service = connection.CreateProxy<ISecretServiceProxy>(BusName, ServicePath);
            var collectionPath = await ReadDefaultCollectionAsync(service).ConfigureAwait(false);
            var collection = connection.CreateProxy<ISecretCollectionProxy>(BusName, collectionPath);

            cancellationToken.ThrowIfCancellationRequested();
            var sessionPath = await OpenPlainSessionAsync(service, cancellationToken).ConfigureAwait(false);
            try
            {
                var attributes = CreateAttributes(key);
                var properties = new Dictionary<string, object>
                {
                    ["org.freedesktop.Secret.Item.Label"] = "ClassIsland Settings Security",
                    ["org.freedesktop.Secret.Item.Attributes"] = attributes
                };

                cancellationToken.ThrowIfCancellationRequested();
                var created = await collection.CreateItemAsync(
                    properties,
                    (sessionPath, Array.Empty<byte>(), value, "application/octet-stream"),
                    true).ConfigureAwait(false);

                if (IsPromptRequired(created.prompt))
                {
                    var dismissed = await HandlePromptAsync(connection, created.prompt, cancellationToken)
                        .ConfigureAwait(false);
                    if (dismissed)
                    {
                        throw new SettingsSecretStoreUnavailableException(
                            "系统密钥环拒绝了写入设置安全数据的请求。");
                    }
                }
            }
            finally
            {
                await CloseSessionQuietlyAsync(connection, sessionPath).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (SettingsSecretStoreUnavailableException ex)
        {
            ResetConnection(connection);
            throw new SettingsSecretStoreUnavailableException(
                $"Linux Secret Service 无法写入受保护数据：{ex.Message}", ex);
        }
        catch (DBusException ex)
        {
            ResetConnection(connection);
            throw new SettingsSecretStoreUnavailableException(
                $"Linux Secret Service 无法写入受保护数据：{Describe(ex)}", ex);
        }
        catch (Exception ex) when (ex is not SettingsSecretStoreUnavailableException)
        {
            ResetConnection(connection);
            throw new SettingsSecretStoreUnavailableException(
                $"Linux Secret Service 无法写入受保护数据：{ex.Message}", ex);
        }
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        cancellationToken.ThrowIfCancellationRequested();

        Connection? connection = null;
        try
        {
            connection = await GetConnectionAsync(cancellationToken).ConfigureAwait(false);
            var service = connection.CreateProxy<ISecretServiceProxy>(BusName, ServicePath);
            var collectionPath = await ReadDefaultCollectionAsync(service).ConfigureAwait(false);
            var collection = connection.CreateProxy<ISecretCollectionProxy>(BusName, collectionPath);

            cancellationToken.ThrowIfCancellationRequested();
            var items = await collection.SearchItemsAsync(CreateVariantDictionary(CreateAttributes(key)))
                .ConfigureAwait(false);
            if (items.Length == 0)
            {
                return;
            }

            await UnlockItemsAsync(connection, service, items, cancellationToken).ConfigureAwait(false);
            foreach (var itemPath in items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = connection.CreateProxy<ISecretItemProxy>(BusName, itemPath);
                var promptPath = await item.DeleteAsync().ConfigureAwait(false);
                if (IsPromptRequired(promptPath))
                {
                    var dismissed = await HandlePromptAsync(connection, promptPath, cancellationToken)
                        .ConfigureAwait(false);
                    if (dismissed)
                    {
                        throw new SettingsSecretStoreUnavailableException(
                            "系统密钥环拒绝了删除设置安全数据的请求。");
                    }
                }
            }

            var remaining = await collection.SearchItemsAsync(CreateVariantDictionary(CreateAttributes(key)))
                .ConfigureAwait(false);
            if (remaining.Length > 0)
            {
                throw new SettingsSecretStoreUnavailableException(
                    "系统密钥环中的设置安全数据未能完全删除。");
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (SettingsSecretStoreUnavailableException ex)
        {
            ResetConnection(connection);
            throw new SettingsSecretStoreUnavailableException(
                $"Linux Secret Service 无法删除受保护数据：{ex.Message}", ex);
        }
        catch (DBusException ex)
        {
            ResetConnection(connection);
            throw new SettingsSecretStoreUnavailableException(
                $"Linux Secret Service 无法删除受保护数据：{Describe(ex)}", ex);
        }
        catch (Exception ex) when (ex is not SettingsSecretStoreUnavailableException)
        {
            ResetConnection(connection);
            throw new SettingsSecretStoreUnavailableException(
                $"Linux Secret Service 无法删除受保护数据：{ex.Message}", ex);
        }
    }

    private async Task<Connection> GetConnectionAsync(CancellationToken cancellationToken)
    {
        var existing = _connection;
        if (existing != null)
        {
            return existing;
        }

        await _connectionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_connection != null)
            {
                return _connection;
            }

            Connection? connection = null;
            try
            {
                connection = new Connection(Address.Session);
                await connection.ConnectAsync().ConfigureAwait(false);
                _connection = connection;
                return connection;
            }
            catch (Exception ex)
            {
                connection?.Dispose();
                throw new SettingsSecretStoreUnavailableException(
                    $"无法连接到 D-Bus 会话总线：{ex.Message}", ex);
            }
        }
        finally
        {
            _connectionGate.Release();
        }
    }

    private void ResetConnection(Connection? connection)
    {
        if (connection == null || !ReferenceEquals(_connection, connection))
        {
            return;
        }

        _connection = null;
        try
        {
            connection.Dispose();
        }
        catch (Exception)
        {
            // 连接已被服务端断开时释放可能抛出异常，此处忽略。
        }
    }

    private static Dictionary<string, string> CreateAttributes(string key)
    {
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["application"] = "ClassIsland",
            ["purpose"] = "SettingsSecurity",
            ["key"] = key
        };
    }

    private static Dictionary<string, object> CreateVariantDictionary(
        IReadOnlyDictionary<string, string> attributes)
    {
        var result = new Dictionary<string, object>(attributes.Count, StringComparer.Ordinal);
        foreach (var (name, value) in attributes)
        {
            result[name] = value;
        }

        return result;
    }

    private static async Task<ObjectPath> ReadDefaultCollectionAsync(ISecretServiceProxy service)
    {
        var collectionPath = await service.ReadAliasAsync(DefaultAlias).ConfigureAwait(false);
        if (IsRoot(collectionPath))
        {
            throw new SettingsSecretStoreUnavailableException(
                "系统密钥环中不存在默认集合，无法读取或保存设置安全数据。请先初始化登录密钥环。");
        }

        return collectionPath;
    }

    private static async Task<ObjectPath> OpenPlainSessionAsync(
        ISecretServiceProxy service,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = await service.OpenSessionAsync("plain", string.Empty).ConfigureAwait(false);
        if (IsRoot(result.session))
        {
            throw new SettingsSecretStoreUnavailableException("系统密钥环未能创建密钥会话。");
        }

        return result.session;
    }

    private static async Task CloseSessionQuietlyAsync(Connection connection, ObjectPath sessionPath)
    {
        try
        {
            var session = connection.CreateProxy<ISecretSessionProxy>(BusName, sessionPath);
            await session.CloseAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 关闭临时会话失败不影响已经完成或已经报告的读写结果。
        }
    }

    private static async Task UnlockItemsAsync(
        Connection connection,
        ISecretServiceProxy service,
        ObjectPath[] items,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = await service.UnlockAsync(items).ConfigureAwait(false);
        if (result.unlocked.Length >= items.Length)
        {
            return;
        }

        if (!IsPromptRequired(result.prompt))
        {
            throw new SettingsSecretStoreUnavailableException(
                "系统密钥环中的设置安全数据处于锁定状态，且无法请求解锁。");
        }

        var dismissed = await HandlePromptAsync(connection, result.prompt, cancellationToken).ConfigureAwait(false);
        if (dismissed)
        {
            throw new SettingsSecretStoreUnavailableException("系统密钥环的解锁请求已被取消或拒绝。");
        }
    }

    private static async Task<bool> HandlePromptAsync(
        Connection connection,
        ObjectPath promptPath,
        CancellationToken cancellationToken)
    {
        var prompt = connection.CreateProxy<ISecretPromptProxy>(BusName, promptPath);
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellationRegistration = cancellationToken.Register(
            () => completion.TrySetCanceled(cancellationToken));
        var subscription = await prompt
            .WatchCompletedAsync(
                dismissed => completion.TrySetResult(dismissed),
                error => completion.TrySetException(error))
            .ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await prompt.PromptAsync(string.Empty).ConfigureAwait(false);
            return await completion.Task.ConfigureAwait(false);
        }
        finally
        {
            subscription.Dispose();
        }
    }

    private static bool IsRoot(ObjectPath path)
    {
        return path == ObjectPath.Root || string.Equals(path.ToString(), "/", StringComparison.Ordinal);
    }

    private static bool IsPromptRequired(ObjectPath promptPath)
    {
        return !IsRoot(promptPath);
    }

    private static string Describe(DBusException exception)
    {
        return $"Linux Secret Service 操作失败（{exception.ErrorName}: {exception.ErrorMessage}）。";
    }
}
