using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Helpers;
using ClassIsland.Core.Models;
using ClassIsland.Enums.AppUpdating;
using ClassIsland.Models;
using ClassIsland.Models.AppUpdating;
using ClassIsland.Platforms.Abstraction;
using ClassIsland.Shared;
using ClassIsland.Shared.Enums;
using ClassIsland.Shared.Helpers;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ClassIsland.Services.AppUpdating;

public class UpdateService : IHostedService, INotifyPropertyChanged
{
    private const string GithubRepo = "4444ji/ClassIsland";
    private const string GithubApiLatest = $"https://api.github.com/repos/{GithubRepo}/releases/latest";
    private const string UserAgent = "ClassIsland-Aris-Updater";

    private const string ArisPublicKeyPem = """
-----BEGIN PUBLIC KEY-----
MIIBojANBgkqhkiG9w0BAQEFAAOCAY8AMIIBigKCAYEAymW6SzXGnCAAXInCNPfM
3JbDo+8glh7ngTLnBHe3MBetNpw1niKYF9mP5SWdtoRavUoqJeq/y2OEG2FTHIsk
RX+PsLBn7P/EyffsUE6UPFT/HSwzv81AFFZStSw1zXoHyjms0KM8gXBS2g2U1t+h
tv4+9mcNEzaOTiSjeujYY/c7ClAR1HUxe8o0F9lFGFWOBptiKNspzkldL1rYr+s5
7oNDwnD6IFEonlTrsWEcyevbgn4LAvyjys12x+KXEZOof7CIG+BO6oozPsVC2qud
dNxdU3iKuwkGPCUDqV6B5fv3BzZ5N3DBVsk+4P8WhuA17o/XqhA7bzidvHAcjbt9
avgbIrDE6PjAV7iWa4sICJ9GLgFIaa01809egjgoHK2j6eluZHHtPQteDsXaIxlm
EnwqjAeOTL0YS80LIVYpwK56oTQFwcc/THUCaJx19XiWgEgjU1c3B2/PCH7SkN9J
fnAnCXJk22FKwHd8aAZnnpHxiKkK42vNpWhwAiD1vhpBAgMBAAE=
-----END PUBLIC KEY-----
""";

    private const string PendingFileName = "update_pending.json";
    private const string DoneFileName = "update_done.json";

    internal static string UpdateCachePath { get; } = Path.Combine(CommonDirectories.AppCacheFolderPath, "Update");
    public static string UpdateTempPath => Path.Combine(CommonDirectories.AppTempFolderPath, "Updating");
    private static string UpdateZipPath => Path.Combine(UpdateCachePath, "update.zip");
    private static string UpdateSigPath => Path.Combine(UpdateCachePath, "update.zip.sig");
    private static string PendingPath => Path.Combine(CommonDirectories.AppConfigPath, PendingFileName);
    private static string DonePath => Path.Combine(CommonDirectories.AppConfigPath, DoneFileName);

    public static readonly string[] AllowedPackageTypes = ["folder", "folderClassic", "installer"];

    private UpdateWorkingStatus _currentWorkingStatus = UpdateWorkingStatus.Idle;
    private string _currentWorkingMessage = "";
    private bool _isCanceled;
    private Exception? _networkErrorException;
    private Exception? _deployErrorException;
    private bool _isDownloadingProgressIndeterminate;
    private int _downloadedCount;
    private int _downloadingCountTotal;

    private string? _latestGithubTag;
    private string? _githubZipUrl;
    private string? _githubSigUrl;
    private string _changeLog = "";
    private string _latestVersion = "";

    private CancellationTokenSource? _downloadCancellationTokenSource;
    private CancellationTokenSource? _lunchLoopCts;

    public ObservableCollection<DownloadTaskInfo> DownloadTasks { get; } = [];

    public string ChangeLog
    {
        get => _changeLog;
        private set => SetField(ref _changeLog, value);
    }

    public string LatestVersion
    {
        get => _latestVersion;
        private set => SetField(ref _latestVersion, value);
    }

    public UpdateWorkingStatus CurrentWorkingStatus
    {
        get => _currentWorkingStatus;
        set => SetField(ref _currentWorkingStatus, value);
    }

    public string CurrentWorkingMessage
    {
        get => _currentWorkingMessage;
        set => SetField(ref _currentWorkingMessage, value);
    }

    public bool IsDownloadingProgressIndeterminate
    {
        get => _isDownloadingProgressIndeterminate;
        set => SetField(ref _isDownloadingProgressIndeterminate, value);
    }

    public bool IsCanceled
    {
        get => _isCanceled;
        set => SetField(ref _isCanceled, value);
    }

    public Exception? NetworkErrorException
    {
        get => _networkErrorException;
        set => SetField(ref _networkErrorException, value);
    }

    public Exception? DeployErrorException
    {
        get => _deployErrorException;
        set => SetField(ref _deployErrorException, value);
    }

    public int DownloadingCountTotal
    {
        get => _downloadingCountTotal;
        set
        {
            if (value == _downloadingCountTotal) return;
            _downloadingCountTotal = value;
            OnPropertyChanged();
        }
    }

    public int DownloadedCount
    {
        get => _downloadedCount;
        set
        {
            if (value == _downloadedCount) return;
            _downloadedCount = value;
            OnPropertyChanged();
        }
    }

    private SettingsService SettingsService { get; }
    private Settings Settings => SettingsService.Settings;
    private ITaskBarIconService TaskBarIconService { get; }
    private ISplashService SplashService { get; }
    private ILogger<UpdateService> Logger { get; }

    public event EventHandler? UpdateInfoUpdated;

    public UpdateService(SettingsService settingsService,
        ITaskBarIconService taskBarIconService,
        IHostApplicationLifetime lifetime,
        ISplashService splashService,
        ILogger<UpdateService> logger)
    {
        SettingsService = settingsService;
        TaskBarIconService = taskBarIconService;
        SplashService = splashService;
        Logger = logger;
    }

    private static string GetCurrentInformationalVersion()
    {
        return Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? AppBase.AppVersion;
    }

    private static string GetCurrentVersionWithoutMetadata()
    {
        var ver = GetCurrentInformationalVersion();
        var plus = ver.IndexOf('+');
        return plus >= 0 ? ver[..plus] : ver;
    }

    private static bool IsCurrentRelease(string tagName)
    {
        var tag = tagName.Trim();
        if (string.Equals(GetCurrentVersionWithoutMetadata(), tag, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var informational = GetCurrentInformationalVersion();
        var plus = informational.IndexOf('+');
        if (plus < 0 || plus + 1 >= informational.Length)
        {
            return false;
        }

        var commitHash = informational[(plus + 1)..].Trim();
        var separator = tag.LastIndexOf('-');
        if (separator < 0 || separator + 1 >= tag.Length)
        {
            return false;
        }

        // 开发版标签形如 27.01.01-aris-beta-5420b29，末段为构建提交的短哈希。
        var tagCommit = tag[(separator + 1)..];
        return tagCommit.Length >= 7 &&
               commitHash.Length >= tagCommit.Length &&
               commitHash.StartsWith(tagCommit, StringComparison.OrdinalIgnoreCase);
    }

    public async Task<bool> AppStartup()
    {
        _ = AppStartupBackground();
        return false;
    }

    private async Task AppStartupBackground()
    {
        if (File.Exists(DonePath))
        {
            try
            {
                var doneJson = await File.ReadAllTextAsync(DonePath);
                var done = JsonSerializer.Deserialize<UpdatePendingInfo>(doneJson);
                if (done != null)
                {
                    await PlatformServices.DesktopToastService.ShowToastAsync(
                        "更新成功",
                        $"课表程序已更新至 {done.TargetVersion}",
                        UpdateNotificationClickedCallback);
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "读取更新完成标记失败");
            }
            finally
            {
                try { File.Delete(DonePath); } catch { }
            }
            Settings.LastUpdateStatus = UpdateStatus.UpToDate;
        }

        StartLunchLoop();

        if (Settings.UpdateMode < 1) return;
        await CheckUpdateAsync();
        if (Settings.UpdateMode < 2) return;
        if (Settings.LastUpdateStatus == UpdateStatus.UpdateAvailable)
            await DownloadUpdateAsync();
        if (Settings.UpdateMode < 3) return;
        if (Settings.LastUpdateStatus == UpdateStatus.UpdateDownloaded)
            await ExtractUpdateAsync();
    }

    private void StartLunchLoop()
    {
        _lunchLoopCts?.Cancel();
        _lunchLoopCts = new CancellationTokenSource();
        var token = _lunchLoopCts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    if (IsLunchWindow(DateTime.Now) &&
                        Settings.LastUpdateStatus == UpdateStatus.UpdateDownloaded &&
                        File.Exists(UpdateZipPath) &&
                        File.Exists(PendingPath))
                    {
                        await Dispatcher.UIThread.InvokeAsync(async () =>
                        {
                            await LaunchUpdaterAndExit();
                        });
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogError(ex, "午休更新检查循环出错");
                }

                try { await Task.Delay(TimeSpan.FromSeconds(30), token); }
                catch (TaskCanceledException) { break; }
            }
        }, token);
    }

    private static bool IsLunchWindow(DateTime now)
    {
        var t = now.TimeOfDay;
        return t >= new TimeSpan(13, 20, 0) && t <= new TimeSpan(14, 10, 0);
    }

    private async Task LaunchUpdaterAndExit()
    {
        var installRoot = CommonDirectories.AppPackageRoot;
        var updaterPath = Path.Combine(installRoot, "ClassIsland.Updater.exe");
        if (!File.Exists(updaterPath))
        {
            Logger.LogError("找不到更新器：{}", updaterPath);
            return;
        }

        await PlatformServices.DesktopToastService.ShowToastAsync(
            "课表程序即将更新",
            "屏幕将短暂重启，请稍候。");

        await Task.Delay(3000);

        var pending = new UpdatePendingInfo
        {
            ZipPath = UpdateZipPath,
            TargetVersion = _latestGithubTag ?? "unknown",
            DownloadedAt = DateTimeOffset.Now
        };
        await File.WriteAllTextAsync(DonePath, JsonSerializer.Serialize(pending));

        var psi = new ProcessStartInfo
        {
            FileName = updaterPath,
            Arguments = $"\"{UpdateZipPath}\" \"{installRoot}\"",
            WorkingDirectory = installRoot,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        Process.Start(psi);

        Environment.Exit(0);
    }

    public async Task CheckUpdateAsync(bool isForce = false, bool isCancel = false)
    {
        if (!AllowedPackageTypes.Contains(AppBase.Current.PackagingType)) return;

        if (!isCancel)
        {
            NetworkErrorException = null;
            DeployErrorException = null;
        }

        try
        {
            CurrentWorkingStatus = UpdateWorkingStatus.CheckingUpdates;

            using var http = new HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);

            var json = await http.GetStringAsync(GithubApiLatest);
            using var doc = JsonDocument.Parse(json);

            var tagName = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            var body = doc.RootElement.TryGetProperty("body", out var bodyEl)
                ? bodyEl.GetString() ?? ""
                : "";
            var assets = doc.RootElement.GetProperty("assets").EnumerateArray().ToList();

            var zipAsset = assets.FirstOrDefault(a =>
                a.GetProperty("name").GetString()?.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) == true);
            var sigAsset = assets.FirstOrDefault(a =>
                a.GetProperty("name").GetString()?.EndsWith(".zip.sig", StringComparison.OrdinalIgnoreCase) == true);

            if (zipAsset.ValueKind == JsonValueKind.Undefined ||
                sigAsset.ValueKind == JsonValueKind.Undefined)
            {
                throw new InvalidOperationException("Release 缺少 zip 或 .zip.sig 附件");
            }

            _githubZipUrl = zipAsset.GetProperty("browser_download_url").GetString();
            _githubSigUrl = sigAsset.GetProperty("browser_download_url").GetString();
            _latestGithubTag = tagName;
            LatestVersion = tagName;
            ChangeLog = body;

            var current = GetCurrentVersionWithoutMetadata();
            if (!isForce && IsCurrentRelease(tagName))
            {
                Settings.LastUpdateStatus = UpdateStatus.UpToDate;
                return;
            }

            Settings.LastUpdateStatus = UpdateStatus.UpdateAvailable;
            await PlatformServices.DesktopToastService.ShowToastAsync(
                "发现新版本",
                $"{current} -> {tagName}",
                UpdateNotificationClickedCallback);
        }
        catch (Exception ex)
        {
            Settings.LastUpdateStatus = UpdateStatus.UpToDate;
            NetworkErrorException = ex;
            Logger.LogError(ex, "检查应用更新失败");
        }
        finally
        {
            Settings.LastCheckUpdateTime = DateTime.Now;
            UpdateInfoUpdated?.Invoke(this, EventArgs.Empty);
            CurrentWorkingStatus = UpdateWorkingStatus.Idle;
        }
    }

    public async Task DownloadUpdateAsync()
    {
        if (!AllowedPackageTypes.Contains(AppBase.Current.PackagingType)) return;
        if (Design.IsDesignMode) return;

        if (string.IsNullOrEmpty(_githubZipUrl) || string.IsNullOrEmpty(_githubSigUrl))
        {
            Logger.LogWarning("没有可用的更新下载地址，先检查更新");
            await CheckUpdateAsync();
            if (string.IsNullOrEmpty(_githubZipUrl) || string.IsNullOrEmpty(_githubSigUrl)) return;
        }

        try
        {
            CurrentWorkingStatus = UpdateWorkingStatus.DownloadingUpdates;
            IsDownloadingProgressIndeterminate = true;

            Directory.CreateDirectory(UpdateCachePath);

            using var http = new HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);

            Logger.LogInformation("开始下载更新包：{}", _githubZipUrl);
            await using (var stream = await http.GetStreamAsync(_githubZipUrl))
            await using (var file = File.Create(UpdateZipPath))
            {
                await stream.CopyToAsync(file);
            }

            var sigBytes = await http.GetByteArrayAsync(_githubSigUrl);
            await File.WriteAllBytesAsync(UpdateSigPath, sigBytes);

            Logger.LogInformation("正在校验更新包签名");
            var zipBytes = await File.ReadAllBytesAsync(UpdateZipPath);
            var hash = SHA512.HashData(zipBytes);

            using var rsa = RSA.Create();
            rsa.ImportFromPem(ArisPublicKeyPem);

            if (!rsa.VerifyHash(hash, sigBytes, HashAlgorithmName.SHA512, RSASignaturePadding.Pss))
            {
                throw new InvalidOperationException("更新包签名校验失败");
            }

            Logger.LogInformation("更新包已通过验签");
            Settings.LastUpdateStatus = UpdateStatus.UpdateDownloaded;
        }
        catch (Exception ex)
        {
            NetworkErrorException = ex;
            Logger.LogError(ex, "下载应用更新失败");
            Settings.LastUpdateStatus = UpdateStatus.UpToDate;
            try { Directory.Delete(UpdateCachePath, true); } catch { }
        }
        finally
        {
            IsDownloadingProgressIndeterminate = false;
            CurrentWorkingStatus = UpdateWorkingStatus.Idle;
        }
    }

    public async Task StopDownloading()
    {
        IsCanceled = true;
        _downloadCancellationTokenSource?.Cancel();
        CurrentWorkingStatus = UpdateWorkingStatus.Idle;
        Settings.LastUpdateStatus = UpdateStatus.UpToDate;
        try { Directory.Delete(UpdateCachePath, true); } catch { }
        await Task.CompletedTask;
    }
    public static void RemoveUpdateTemporary(string target)
    {
        if (File.Exists(target))
        {
            try
            {
                File.Delete(target);
            }
            catch
            {
                // ignored
            }
        }

        try
        {
            if (Directory.Exists(UpdateTempPath))
            {
                Directory.Delete(UpdateTempPath, true);
            }
        }
        catch
        {
            // ignored
        }
    }

    public async Task RemoveDownloadedFiles(bool isCancel)
    {
        try { Directory.Delete(UpdateCachePath, true); } catch { }
        if (isCancel) await CheckUpdateAsync(isCancel: true);
    }

    public async Task ExtractUpdateAsync()
    {
        try
        {
            if (!File.Exists(UpdateZipPath))
                throw new FileNotFoundException("未找到更新包", UpdateZipPath);

            var pending = new UpdatePendingInfo
            {
                ZipPath = UpdateZipPath,
                TargetVersion = _latestGithubTag ?? "unknown",
                DownloadedAt = DateTimeOffset.Now
            };

            Directory.CreateDirectory(CommonDirectories.AppConfigPath);
            await File.WriteAllTextAsync(
                PendingPath,
                JsonSerializer.Serialize(pending, new JsonSerializerOptions { WriteIndented = true }));

            Settings.LastUpdateStatus = UpdateStatus.UpdateDownloaded;
            Logger.LogInformation("更新已就绪，等待午休窗口部署：{}", pending.TargetVersion);
        }
        catch (Exception ex)
        {
            DeployErrorException = ex;
            Logger.LogError(ex, "准备更新包失败");
            Settings.LastUpdateStatus = UpdateStatus.UpToDate;
        }
    }

    private void UpdateNotificationClickedCallback()
    {
        IAppHost.GetService<IUriNavigationService>()
            .NavigateWrapped(new Uri("classisland://app/settings/update"));
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _lunchLoopCts?.Cancel();
        return Task.CompletedTask;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private sealed class UpdatePendingInfo
    {
        public string ZipPath { get; set; } = "";
        public string TargetVersion { get; set; } = "";
        public DateTimeOffset DownloadedAt { get; set; }
    }
}
