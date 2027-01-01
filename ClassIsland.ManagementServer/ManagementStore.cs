using System.Security.Cryptography;
using System.Text.Json;

namespace ClassIsland.ManagementServer;

public sealed class ManagementStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string _dataDirectory;
    private readonly string _statePath;
    private readonly string _adminTokenPath;

    public SemaphoreSlim Gate { get; } = new(1, 1);

    public ServerState State { get; private set; } = new();

    public string AdminToken { get; private set; } = "";

    public ManagementStore(string dataDirectory)
    {
        _dataDirectory = Path.GetFullPath(dataDirectory);
        _statePath = Path.Combine(_dataDirectory, "state.json");
        _adminTokenPath = Path.Combine(_dataDirectory, "admin.token");
    }

    public async Task LoadAsync()
    {
        Directory.CreateDirectory(_dataDirectory);
        if (File.Exists(_statePath))
        {
            await using var stream = File.OpenRead(_statePath);
            State = await JsonSerializer.DeserializeAsync<ServerState>(stream, JsonOptions) ?? new ServerState();
            State.Resources ??= ServerState.CreateResources();
            State.Devices ??= new Dictionary<string, DeviceRecord>(StringComparer.OrdinalIgnoreCase);
            State.Commands ??= [];
            State.Audit ??= [];
            State.Policy ??= new();
        }

        if (string.IsNullOrWhiteSpace(State.EnrollmentToken))
        {
            State.EnrollmentToken = NewToken();
        }

        if (File.Exists(_adminTokenPath))
        {
            AdminToken = (await File.ReadAllTextAsync(_adminTokenPath)).Trim();
        }

        if (string.IsNullOrWhiteSpace(AdminToken))
        {
            AdminToken = NewToken();
            await File.WriteAllTextAsync(_adminTokenPath, AdminToken);
        }

        foreach (var key in ServerState.CreateResources().Keys)
        {
            State.Resources.TryAdd(key, new ManagedResource());
        }

        await SaveUnlockedAsync();
    }

    public async Task SaveUnlockedAsync()
    {
        Directory.CreateDirectory(_dataDirectory);
        var temp = _statePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        await using (var stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, State, JsonOptions);
        }

        File.Move(temp, _statePath, true);
    }

    public bool AuthenticateAdmin(HttpRequest request, string? expectedToken)
    {
        if (string.IsNullOrEmpty(expectedToken))
        {
            return false;
        }

        var supplied = request.Headers["X-Admin-Token"].FirstOrDefault();
        if (string.IsNullOrEmpty(supplied))
        {
            var authorization = request.Headers.Authorization.FirstOrDefault();
            if (authorization?.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) == true)
            {
                supplied = authorization["Bearer ".Length..].Trim();
            }
        }

        return FixedTimeEquals(supplied, expectedToken);
    }

    public DeviceRecord? AuthenticateDevice(HttpRequest request, string? suppliedToken = null, bool allowRevoked = false)
    {
        suppliedToken ??= request.Headers["X-ClassIsland-Client"].FirstOrDefault();
        if (string.IsNullOrEmpty(suppliedToken))
        {
            return null;
        }

        return State.Devices.Values.FirstOrDefault(d =>
            (allowRevoked || !d.Revoked) && FixedTimeEquals(d.ClientToken, suppliedToken));
    }

    public static bool FixedTimeEquals(string? left, string? right)
    {
        if (left == null || right == null)
        {
            return false;
        }

        var a = System.Text.Encoding.UTF8.GetBytes(left);
        var b = System.Text.Encoding.UTF8.GetBytes(right);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    public static void Audit(ServerState state, string action, string message, string? deviceId = null)
    {
        var id = state.Audit.Count == 0 ? 1 : state.Audit.Max(x => x.Id) + 1;
        state.Audit.Add(new AuditEntry
        {
            Id = id,
            At = DateTimeOffset.UtcNow,
            Action = action,
            DeviceId = deviceId,
            Message = message
        });
        if (state.Audit.Count > 500)
        {
            state.Audit.RemoveRange(0, state.Audit.Count - 500);
        }
    }
}
