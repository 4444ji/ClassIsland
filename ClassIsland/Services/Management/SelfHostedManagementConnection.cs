using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClassIsland.Core;
using ClassIsland.Shared;
using ClassIsland.Shared.Abstraction.Services;
using ClassIsland.Shared.Helpers;
using ClassIsland.Shared.Models.Management;
using ClassIsland.Shared.Protobuf.Enum;
using Google.Protobuf;
using Microsoft.Extensions.Logging;

namespace ClassIsland.Services.Management;

/// <summary>
/// 连接本分支自托管集控服务（ClassIsland.ManagementServer）的客户端连接。
/// 负责设备注册、令牌认证、配置拉取以及定时心跳与命令接收。
/// </summary>
public sealed class SelfHostedManagementConnection : IManagementServerConnection
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ManagementSettings _settings;
    private readonly Guid _clientUid;
    private readonly Uri _baseUri;
    private readonly CancellationTokenSource _loopCts = new();
    private readonly ILogger<SelfHostedManagementConnection> Logger = IAppHost.GetService<ILogger<SelfHostedManagementConnection>>();
    private bool _unavailableLogged;
    private bool _running;

    /// <inheritdoc />
    public event EventHandler<ClientCommandEventArgs>? CommandReceived;

    public SelfHostedManagementConnection(ManagementSettings settings, Guid clientUid, bool lightConnect)
    {
        _settings = settings;
        _clientUid = clientUid;
        if (!Uri.TryCreate(settings.SelfHostedServerUrl?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("自托管集控服务器地址无效，需要以 http:// 或 https:// 开头。");
        }

        _baseUri = new Uri(uri.ToString().TrimEnd('/') + "/");
        Logger.LogInformation("初始化自托管集控连接：{Server}", _baseUri);
        if (!lightConnect && !string.IsNullOrWhiteSpace(_settings.ClientToken))
        {
            _running = true;
            _ = Task.Run(HeartbeatLoopAsync);
        }
    }

    /// <summary>
    /// 使用加入令牌注册当前设备，保存服务器签发的设备令牌，并读取集控清单。
    /// </summary>
    public async Task<ManagementManifest> RegisterAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.EnrollmentToken))
        {
            throw new InvalidOperationException("加入配置中缺少 enrollmentToken。");
        }

        var request = new
        {
            clientUid = _clientUid,
            enrollmentToken = _settings.EnrollmentToken.Trim(),
            machineName = Environment.MachineName,
            classIdentity = _settings.ClassIdentity ?? "",
            version = AppBase.AppVersion
        };
        var response = await SendJsonAsync<EnrollResult>(HttpMethod.Post, "api/client/enroll", request, null)
            .ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(response.ClientToken))
        {
            throw new InvalidOperationException("集控服务器没有返回设备令牌。");
        }

        _settings.ClientToken = response.ClientToken;
        Logger.LogInformation("已加入集控组织 {Organization}，设备 ID：{DeviceId}", response.OrganizationName, response.DeviceId);
        return await GetManifest().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<ManagementManifest> GetManifest() =>
        SendJsonAsync<ManagementManifest>(HttpMethod.Get, "api/client/manifest", null, RequireToken());

    /// <inheritdoc />
    public Task<T> GetJsonAsync<T>(string url) where T : class =>
        SendJsonAsync<T>(HttpMethod.Get, ResolveResourceUri(url), null, RequireToken());

    /// <inheritdoc />
    public async Task<T> SaveJsonAsync<T>(string url, string path) where T : class
    {
        var value = await GetJsonAsync<T>(url).ConfigureAwait(false);
        ConfigureFileHelper.SaveConfig(path, value);
        return value;
    }

    private string RequireToken()
    {
        if (string.IsNullOrWhiteSpace(_settings.ClientToken))
        {
            throw new InvalidOperationException("当前设备尚未加入自托管集控服务器。");
        }

        return _settings.ClientToken;
    }

    private string ResolveResourceUri(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var absolute))
        {
            return url.TrimStart('/');
        }

        var currentAuthority = $"{_baseUri.Scheme}://{_baseUri.Authority}";
        var requestedAuthority = $"{absolute.Scheme}://{absolute.Authority}";
        if (!string.Equals(currentAuthority, requestedAuthority, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("集控清单中的资源地址不属于当前集控服务器。");
        }

        return absolute.PathAndQuery.TrimStart('/');
    }

    private async Task<T> SendJsonAsync<T>(HttpMethod method, string relativeOrResource, object? body, string? clientToken) where T : class
    {
        Exception? lastError = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(method, new Uri(_baseUri, relativeOrResource));
                if (clientToken != null)
                {
                    request.Headers.TryAddWithoutValidation("X-ClassIsland-Client", clientToken);
                }

                if (body != null)
                {
                    request.Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
                }

                using var response = await Http.SendAsync(request).ConfigureAwait(false);
                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                {
                    throw new UnauthorizedAccessException("集控服务器拒绝了设备令牌，设备可能已被吊销，请重新加入集控。");
                }

                response.EnsureSuccessStatusCode();
                await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                var value = await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions).ConfigureAwait(false);
                return value ?? throw new InvalidOperationException("集控服务器返回了空响应。");
            }
            catch (UnauthorizedAccessException)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException)
            {
                lastError = ex;
                if (attempt < 2)
                {
                    await Task.Delay(500 * (attempt + 1)).ConfigureAwait(false);
                }
            }
        }

        throw new InvalidOperationException($"连接自托管集控服务器失败：{lastError?.Message}", lastError);
    }

    private async Task HeartbeatLoopAsync()
    {
        while (_running && !_loopCts.IsCancellationRequested)
        {
            try
            {
                var request = new
                {
                    clientUid = _clientUid,
                    machineName = Environment.MachineName,
                    classIdentity = _settings.ClassIdentity ?? "",
                    version = AppBase.AppVersion
                };
                var response = await SendJsonAsync<HeartbeatResult>(
                    HttpMethod.Post, "api/client/heartbeat", request, RequireToken()).ConfigureAwait(false);
                if (_unavailableLogged)
                {
                    Logger.LogInformation("已恢复与自托管集控服务器的连接。");
                    _unavailableLogged = false;
                }

                foreach (var command in response.Commands)
                {
                    var type = command.Type switch
                    {
                        "RestartApp" => CommandTypes.RestartApp,
                        "DataUpdated" => CommandTypes.DataUpdated,
                        "SendNotification" => CommandTypes.SendNotification,
                        _ => CommandTypes.DefaultCommand
                    };
                    if (type == CommandTypes.DefaultCommand)
                    {
                        continue;
                    }

                    CommandReceived?.Invoke(this, new ClientCommandEventArgs
                    {
                        Type = type,
                        Payload = ByteString.CopyFromUtf8(command.Payload ?? "")
                    });
                }
            }
            catch (Exception ex)
            {
                if (!_unavailableLogged)
                {
                    Logger.LogWarning("自托管集控心跳暂时失败：{Message}", ex.Message);
                    _unavailableLogged = true;
                }
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(15), _loopCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private sealed class EnrollResult
    {
        public string DeviceId { get; set; } = "";
        public string ClientToken { get; set; } = "";
        public string OrganizationName { get; set; } = "";
    }

    private sealed class HeartbeatResult
    {
        public DateTimeOffset ServerTime { get; set; }
        public long Revision { get; set; }
        public List<DeliveredCommandResult> Commands { get; set; } = [];
    }

    private sealed class DeliveredCommandResult
    {
        public string Id { get; set; } = "";
        public string Type { get; set; } = "";
        public string? Payload { get; set; }
    }
}
