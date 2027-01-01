using System.Text.Json;
using ClassIsland.ManagementServer;
using ClassIsland.Shared.Enums;
using ClassIsland.Shared.Models.Management;
using Microsoft.Extensions.FileProviders;

var dataDirectory = Environment.GetEnvironmentVariable("CLASSISLAND_MANAGEMENT_DATA")
                    ?? Path.Combine(Directory.GetCurrentDirectory(), "management-data");
var urls = Environment.GetEnvironmentVariable("CLASSISLAND_MANAGEMENT_URLS") ?? "http://0.0.0.0:5199";
for (var i = 0; i < args.Length - 1; i++)
{
    if (args[i] == "--data-dir") dataDirectory = args[i + 1];
    if (args[i] == "--urls") urls = args[i + 1];
}

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(urls);
var store = new ManagementStore(dataDirectory);
await store.LoadAsync();
builder.Services.AddSingleton(store);

var app = builder.Build();
var webJson = new JsonSerializerOptions(JsonSerializerDefaults.Web);

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/admin"))
    {
        var s = context.RequestServices.GetRequiredService<ManagementStore>();
        if (!s.AuthenticateAdmin(context.Request, s.AdminToken))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "管理员令牌无效。" });
            return;
        }
    }

    await next();
});

app.MapGet("/", (IWebHostEnvironment env) =>
{
    var path = Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html");
    if (!File.Exists(path))
    {
        path = Path.Combine(env.ContentRootPath, "wwwroot", "index.html");
    }

    return Results.File(path, "text/html; charset=utf-8");
});

app.MapGet("/api/health", () => Results.Json(new { status = "ok", service = "ClassIsland.ManagementServer", version = "1.0.0" }));

// -------------------- 客户端接口 --------------------
app.MapPost("/api/client/enroll", async (HttpContext http, ManagementStore s, EnrollRequest request) =>
{
    if (request.ClientUid == Guid.Empty)
    {
        return Results.BadRequest(new { error = "ClientUid 无效。" });
    }

    await s.Gate.WaitAsync();
    try
    {
        if (!ManagementStore.FixedTimeEquals(request.EnrollmentToken?.Trim(), s.State.EnrollmentToken))
        {
            ManagementStore.Audit(s.State, "enroll.failed", $"设备 {request.MachineName ?? "(未知)"} 使用了错误的加入令牌。");
            await s.SaveUnlockedAsync();
            return Results.Unauthorized();
        }

        var existing = s.State.Devices.Values.FirstOrDefault(d => d.ClientUid == request.ClientUid);
        if (existing is { Revoked: true })
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var now = DateTimeOffset.UtcNow;
        if (existing == null)
        {
            existing = new DeviceRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                ClientUid = request.ClientUid,
                EnrolledAt = now
            };
            s.State.Devices[existing.Id] = existing;
        }

        existing.ClientToken = ManagementStore.NewToken();
        existing.MachineName = Truncate(request.MachineName, 128) ?? "";
        existing.Name = string.IsNullOrWhiteSpace(existing.MachineName) ? "ClassIsland 设备" : existing.MachineName;
        existing.ClassIdentity = request.ClassIdentity;
        existing.Version = Truncate(request.Version, 64) ?? "";
        existing.LastSeenAt = now;
        existing.LastAddress = http.Connection.RemoteIpAddress?.ToString();
        ManagementStore.Audit(s.State, "device.enroll", $"设备 {existing.Name} 已加入集控。", existing.Id);
        await s.SaveUnlockedAsync();
        return Results.Json(new EnrollResponse(existing.Id, existing.ClientToken, s.State.OrganizationName));
    }
    finally
    {
        s.Gate.Release();
    }
});

app.MapGet("/api/client/manifest", async (HttpContext http, ManagementStore s) =>
{
    await s.Gate.WaitAsync();
    try
    {
        var device = s.AuthenticateDevice(http.Request);
        if (device == null)
        {
            return Results.Unauthorized();
        }

        return Results.Json(BuildManifest(s.State));
    }
    finally
    {
        s.Gate.Release();
    }
});

app.MapGet("/api/client/resources/{name}", async (string name, HttpContext http, ManagementStore s) =>
{
    await s.Gate.WaitAsync();
    try
    {
        if (s.AuthenticateDevice(http.Request) == null)
        {
            return Results.Unauthorized();
        }

        if (name == "policy")
        {
            return Results.Json(s.State.Policy);
        }

        if (!s.State.Resources.TryGetValue(name, out var resource) || string.IsNullOrWhiteSpace(resource.Json))
        {
            return Results.NotFound();
        }

        return Results.Text(resource.Json, "application/json", System.Text.Encoding.UTF8);
    }
    finally
    {
        s.Gate.Release();
    }
});

app.MapPost("/api/client/heartbeat", async (HttpContext http, ManagementStore s, HeartbeatRequest request) =>
{
    await s.Gate.WaitAsync();
    try
    {
        var device = s.AuthenticateDevice(http.Request);
        if (device == null)
        {
            return Results.Unauthorized();
        }

        if (device.ClientUid != request.ClientUid)
        {
            return Results.Unauthorized();
        }

        var now = DateTimeOffset.UtcNow;
        device.LastSeenAt = now;
        device.LastAddress = http.Connection.RemoteIpAddress?.ToString();
        if (!string.IsNullOrWhiteSpace(request.MachineName)) device.MachineName = Truncate(request.MachineName, 128)!;
        if (!string.IsNullOrWhiteSpace(request.ClassIdentity)) device.ClassIdentity = Truncate(request.ClassIdentity, 128);
        if (!string.IsNullOrWhiteSpace(request.Version)) device.Version = Truncate(request.Version, 64)!;

        var commands = s.State.Commands
            .Where(c => c.DeviceId == device.Id && c.DeliveredAt == null)
            .OrderBy(c => c.CreatedAt)
            .ToList();
        foreach (var command in commands)
        {
            command.DeliveredAt = now;
        }

        await s.SaveUnlockedAsync();
        return Results.Json(new HeartbeatResponse(now, s.State.Revision,
            commands.Select(c => new DeliveredCommand(c.Id, c.Type, c.Payload)).ToList()));
    }
    finally
    {
        s.Gate.Release();
    }
});

// -------------------- 管理端接口 --------------------
app.MapGet("/api/admin/state", async (ManagementStore s) =>
{
    await s.Gate.WaitAsync();
    try
    {
        var now = DateTimeOffset.UtcNow;
        return Results.Json(new
        {
            organizationName = s.State.OrganizationName,
            enrollmentToken = s.State.EnrollmentToken,
            revision = s.State.Revision,
            policyVersion = s.State.PolicyVersion,
            policy = s.State.Policy,
            resources = s.State.Resources,
            devices = s.State.Devices.Values
                .OrderByDescending(d => d.LastSeenAt)
                .Select(d => new
                {
                    d.Id, d.ClientUid, d.Name, d.MachineName, d.ClassIdentity, d.Version, d.EnrolledAt,
                    d.LastSeenAt, d.LastAddress, d.Revoked,
                    online = !d.Revoked && d.LastSeenAt != null && (now - d.LastSeenAt.Value).TotalSeconds <= 45,
                    pendingCommands = s.State.Commands.Count(c => c.DeviceId == d.Id && c.DeliveredAt == null)
                }),
            audit = s.State.Audit.OrderByDescending(a => a.Id).Take(100),
            serverTime = now
        });
    }
    finally
    {
        s.Gate.Release();
    }
});

app.MapPut("/api/admin/organization", async (ManagementStore s, OrganizationRequest request) =>
{
    var name = request.Name?.Trim();
    if (string.IsNullOrWhiteSpace(name) || name.Length > 80)
    {
        return Results.BadRequest(new { error = "组织名称不能为空，且不能超过 80 个字符。" });
    }

    await s.Gate.WaitAsync();
    try
    {
        s.State.OrganizationName = name;
        ManagementStore.Audit(s.State, "organization.update", $"组织名称修改为 {name}。");
        await s.SaveUnlockedAsync();
        return Results.Json(new { organizationName = name });
    }
    finally
    {
        s.Gate.Release();
    }
});

app.MapPut("/api/admin/policy", async (ManagementStore s, ManagementPolicy policy) =>
{
    await s.Gate.WaitAsync();
    try
    {
        s.State.Policy = policy;
        s.State.PolicyVersion++;
        s.State.Revision++;
        ManagementStore.Audit(s.State, "policy.publish", $"发布限制策略 v{s.State.PolicyVersion}。");
        QueueReload(s.State);
        await s.SaveUnlockedAsync();
        return Results.Json(new { version = s.State.PolicyVersion, revision = s.State.Revision });
    }
    finally
    {
        s.Gate.Release();
    }
});

app.MapPut("/api/admin/resources/{name}", async (string name, ManagementStore s, PublishResourceRequest request) =>
{
    var json = request.Json?.Trim();
    if (!string.IsNullOrEmpty(json))
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Results.BadRequest(new { error = "资源必须是 JSON 对象。" });
            }
        }
        catch (JsonException ex)
        {
            return Results.BadRequest(new { error = "JSON 解析失败：" + ex.Message });
        }
    }
    else
    {
        json = null;
    }

    await s.Gate.WaitAsync();
    try
    {
        if (!s.State.Resources.TryGetValue(name, out var resource))
        {
            return Results.NotFound(new { error = "未知的受管资源类型。" });
        }

        resource.Json = json;
        resource.Version++;
        resource.UpdatedAt = DateTimeOffset.UtcNow;
        s.State.Revision++;
        ManagementStore.Audit(s.State, "resource.publish", json == null ? $"清空受管资源 {name}。" : $"发布受管资源 {name} v{resource.Version}。");
        QueueReload(s.State);
        await s.SaveUnlockedAsync();
        return Results.Json(new { name, version = resource.Version, revision = s.State.Revision });
    }
    finally
    {
        s.Gate.Release();
    }
});

app.MapPost("/api/admin/devices/{id}/commands", async (string id, ManagementStore s, CreateCommandRequest request) =>
{
    await s.Gate.WaitAsync();
    try
    {
        if (!s.State.Devices.TryGetValue(id, out var device) || device.Revoked)
        {
            return Results.NotFound(new { error = "设备不存在或已被移除。" });
        }

        string? type;
        string? payload = null;
        switch (request.Type)
        {
            case "RestartApp":
                type = "RestartApp";
                break;
            case "ReloadConfig":
                type = "DataUpdated";
                break;
            case "SendNotification":
                var title = request.Title?.Trim();
                var body = request.Body?.Trim();
                if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
                {
                    return Results.BadRequest(new { error = "通知标题和内容不能为空。" });
                }

                type = "SendNotification";
                payload = JsonSerializer.Serialize(new { title, body }, webJson);
                break;
            default:
                return Results.BadRequest(new { error = "不支持的命令类型。" });
        }

        var command = new PendingCommand
        {
            Id = Guid.NewGuid().ToString("N"),
            DeviceId = device.Id,
            Type = type,
            Payload = payload,
            CreatedAt = DateTimeOffset.UtcNow
        };
        s.State.Commands.Add(command);
        TrimCommands(s.State);
        ManagementStore.Audit(s.State, "command.queue", $"向设备 {device.Name} 下发命令 {type}。", device.Id);
        await s.SaveUnlockedAsync();
        return Results.Json(new { command.Id, command.Type, command.CreatedAt });
    }
    finally
    {
        s.Gate.Release();
    }
});

app.MapDelete("/api/admin/devices/{id}", async (string id, ManagementStore s) =>
{
    await s.Gate.WaitAsync();
    try
    {
        if (!s.State.Devices.TryGetValue(id, out var device))
        {
            return Results.NotFound();
        }

        device.Revoked = true;
        foreach (var command in s.State.Commands.Where(c => c.DeviceId == id && c.DeliveredAt == null))
        {
            command.DeliveredAt = DateTimeOffset.UtcNow;
        }

        ManagementStore.Audit(s.State, "device.revoke", $"吊销设备 {device.Name} 的访问令牌。", device.Id);
        await s.SaveUnlockedAsync();
        return Results.Json(new { revoked = true });
    }
    finally
    {
        s.Gate.Release();
    }
});

app.MapGet("/api/admin/join-config", (HttpContext http, ManagementStore s) =>
{
    var baseUrl = $"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}";
    return Results.Json(new
    {
        managementServerKind = (int)ManagementServerKind.SelfHosted,
        selfHostedServerUrl = baseUrl,
        enrollmentToken = s.State.EnrollmentToken,
        classIdentity = "",
        isManagementEnabled = false
    }, webJson);
});

Console.WriteLine("============================================================");
Console.WriteLine(" ClassIsland 自托管集控服务");
Console.WriteLine($" 管理后台：{urls.Replace("0.0.0.0", "localhost")}");
Console.WriteLine($" 数据目录：{Path.GetFullPath(dataDirectory)}");
Console.WriteLine($" 管理员令牌（admin.token）：{store.AdminToken}");
Console.WriteLine($" 加入令牌（Enrollment Token）：{store.State.EnrollmentToken}");
Console.WriteLine(" 请妥善保管令牌；公网或不可信网络请通过 HTTPS 反向代理部署。");
Console.WriteLine("============================================================");
app.Run();

static ManagementManifest BuildManifest(ServerState state)
{
    var manifest = new ManagementManifest
    {
        ServerKind = ManagementServerKind.SelfHosted,
        OrganizationName = state.OrganizationName,
        CoreVersion = new Version(2, 0, 0, 0),
        PolicySource = new ReVersionString { Version = state.PolicyVersion, Value = "/api/client/resources/policy" }
    };

    if (!string.IsNullOrWhiteSpace(state.Resources["defaultSettings"].Json))
        manifest.DefaultSettingsSource = new ReVersionString { Version = state.Resources["defaultSettings"].Version, Value = "/api/client/resources/defaultSettings" };
    if (!string.IsNullOrWhiteSpace(state.Resources["components"].Json))
        manifest.ComponentsSource = new ReVersionString { Version = state.Resources["components"].Version, Value = "/api/client/resources/components" };
    if (!string.IsNullOrWhiteSpace(state.Resources["classPlan"].Json))
        manifest.ClassPlanSource = new ReVersionString { Version = state.Resources["classPlan"].Version, Value = "/api/client/resources/classPlan" };
    if (!string.IsNullOrWhiteSpace(state.Resources["timeLayout"].Json))
        manifest.TimeLayoutSource = new ReVersionString { Version = state.Resources["timeLayout"].Version, Value = "/api/client/resources/timeLayout" };
    if (!string.IsNullOrWhiteSpace(state.Resources["subjects"].Json))
        manifest.SubjectsSource = new ReVersionString { Version = state.Resources["subjects"].Version, Value = "/api/client/resources/subjects" };
    return manifest;
}

static void QueueReload(ServerState state)
{
    var now = DateTimeOffset.UtcNow;
    foreach (var device in state.Devices.Values.Where(d => !d.Revoked))
    {
        state.Commands.Add(new PendingCommand
        {
            Id = Guid.NewGuid().ToString("N"),
            DeviceId = device.Id,
            Type = "DataUpdated",
            CreatedAt = now
        });
    }

    TrimCommands(state);
}

static void TrimCommands(ServerState state)
{
    const int max = 2000;
    if (state.Commands.Count <= max) return;
    var delivered = state.Commands.Where(c => c.DeliveredAt != null).OrderBy(c => c.CreatedAt).ToList();
    var remove = Math.Min(delivered.Count, state.Commands.Count - max);
    foreach (var item in delivered.Take(remove))
    {
        state.Commands.Remove(item);
    }
}

static string? Truncate(string? value, int max)
{
    if (string.IsNullOrWhiteSpace(value)) return null;
    value = value.Trim();
    return value.Length <= max ? value : value[..max];
}
