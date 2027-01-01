using ClassIsland.Shared.Models.Management;

namespace ClassIsland.ManagementServer;

/// <summary>服务端持久化状态。</summary>
public sealed class ServerState
{
    public string OrganizationName { get; set; } = "我的学校";

    public string EnrollmentToken { get; set; } = "";

    public long Revision { get; set; }

    public int PolicyVersion { get; set; }

    public ManagementPolicy Policy { get; set; } = new();

    public Dictionary<string, ManagedResource> Resources { get; set; } = CreateResources();

    public Dictionary<string, DeviceRecord> Devices { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public List<PendingCommand> Commands { get; set; } = [];

    public List<AuditEntry> Audit { get; set; } = [];

    public static Dictionary<string, ManagedResource> CreateResources() => new(StringComparer.Ordinal)
    {
        ["defaultSettings"] = new(),
        ["components"] = new(),
        ["classPlan"] = new(),
        ["timeLayout"] = new(),
        ["subjects"] = new()
    };
}

public sealed class ManagedResource
{
    public int Version { get; set; }

    public string? Json { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class DeviceRecord
{
    public string Id { get; set; } = "";

    public Guid ClientUid { get; set; }

    public string Name { get; set; } = "";

    public string MachineName { get; set; } = "";

    public string? ClassIdentity { get; set; }

    public string Version { get; set; } = "";

    public string ClientToken { get; set; } = "";

    public DateTimeOffset EnrolledAt { get; set; }

    public DateTimeOffset? LastSeenAt { get; set; }

    public string? LastAddress { get; set; }

    public bool Revoked { get; set; }
}

public sealed class PendingCommand
{
    public string Id { get; set; } = "";

    public string DeviceId { get; set; } = "";

    public string Type { get; set; } = "";

    public string? Payload { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? DeliveredAt { get; set; }
}

public sealed class AuditEntry
{
    public long Id { get; set; }

    public DateTimeOffset At { get; set; }

    public string Action { get; set; } = "";

    public string? DeviceId { get; set; }

    public string Message { get; set; } = "";
}

public sealed record EnrollRequest(Guid ClientUid, string EnrollmentToken, string? MachineName, string? ClassIdentity, string? Version);

public sealed record EnrollResponse(string DeviceId, string ClientToken, string OrganizationName);

public sealed record HeartbeatRequest(Guid ClientUid, string? MachineName, string? ClassIdentity, string? Version);

public sealed record DeliveredCommand(string Id, string Type, string? Payload);

public sealed record HeartbeatResponse(DateTimeOffset ServerTime, long Revision, IReadOnlyList<DeliveredCommand> Commands);

public sealed record OrganizationRequest(string Name);

public sealed record PublishResourceRequest(string? Json);

public sealed record CreateCommandRequest(string Type, string? Title, string? Body);
