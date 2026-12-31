using Tmds.DBus;

namespace ClassIsland.Platforms.Linux.Services;

// Secret Service 的 D-Bus 接口定义。动态代理类型由 Tmds.DBus 在运行时生成。

[DBusInterface("org.freedesktop.Secret.Service")]
internal interface ISecretServiceProxy : IDBusObject
{
    Task<(object output, ObjectPath session)> OpenSessionAsync(string algorithm, object input);

    Task<(ObjectPath[] unlocked, ObjectPath[] locked)> SearchItemsAsync(
        IDictionary<string, object> attributes);

    Task<(ObjectPath[] unlocked, ObjectPath prompt)> UnlockAsync(ObjectPath[] objects);

    Task<ObjectPath> ReadAliasAsync(string name);

    Task SetAliasAsync(string name, ObjectPath collection);
}

[DBusInterface("org.freedesktop.Secret.Collection")]
internal interface ISecretCollectionProxy : IDBusObject
{
    Task<(ObjectPath item, ObjectPath prompt)> CreateItemAsync(
        IDictionary<string, object> properties,
        (ObjectPath session, byte[] parameters, byte[] value, string contentType) secret,
        bool replace);

    Task<ObjectPath[]> SearchItemsAsync(IDictionary<string, object> attributes);

    Task<ObjectPath> DeleteAsync();
}

[DBusInterface("org.freedesktop.Secret.Item")]
internal interface ISecretItemProxy : IDBusObject
{
    Task<(ObjectPath session, byte[] parameters, byte[] value, string contentType)> GetSecretAsync(
        ObjectPath session);

    Task<ObjectPath> DeleteAsync();
}

[DBusInterface("org.freedesktop.Secret.Session")]
internal interface ISecretSessionProxy : IDBusObject
{
    Task CloseAsync();
}

[DBusInterface("org.freedesktop.Secret.Prompt")]
internal interface ISecretPromptProxy : IDBusObject
{
    Task PromptAsync(string windowId);

    Task DismissAsync();

    Task<IDisposable> WatchCompletedAsync(Action<bool> handler, Action<Exception>? onError = null);
}
