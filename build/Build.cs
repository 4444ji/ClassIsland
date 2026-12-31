
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nuke.Common;
using Nuke.Common.CI;
using Nuke.Common.CI.GitHubActions;
using Nuke.Common.Execution;
using Nuke.Common.IO;
using Nuke.Common.ProjectModel;
using Nuke.Common.Tooling;
using Nuke.Common.Tools.DotNet;
using Nuke.Common.Utilities.Collections;
using Serilog;
using static Nuke.Common.EnvironmentInfo;
using static Nuke.Common.IO.PathConstruction;
using static Nuke.Common.Tools.DotNet.DotNetTasks;

partial class Build : NukeBuild
{
    /// <summary>
    /// Support plugins are available for:
    ///   - JetBrains ReSharper
    ///   - JetBrains Rider
    ///   - Microsoft Visual Studio
    ///   - Microsoft VSCode
    /// </summary>

    public static int Main() => Execute<Build>(x => x.CompileApp);

    [Solution] readonly Solution Solution;

    [PathVariable] readonly Tool Git;

    [Parameter("Arch")] readonly string Arch;
    [Parameter("OsName")] readonly string OsName;
    [Parameter("Package")] readonly string Package;
    [Parameter("BuildType")] readonly string BuildType;
    [Parameter("BuildName")] readonly string BuildName;
    [Parameter("API_SIGNING_KEY")] readonly string ApiSigningKey;
    [Parameter("API_SIGNING_KEY_PS")] readonly string ApiSigningKeyPs;
    [Parameter] readonly string AppVersion;

    string PublishArtifactName;

    readonly AbsolutePath DesktopAppEntryProject =
        RootDirectory / "ClassIsland.Desktop" / "ClassIsland.Desktop.csproj";

    readonly AbsolutePath LauncherEntryProject =
        RootDirectory / "ClassIsland.Launcher" / "ClassIsland.Launcher.csproj";

    readonly AbsolutePath PluginDevAppPath =
        RootDirectory / "out" / "ClassIsland_Dev";

    readonly AbsolutePath PluginDevAppPublishPath =
        RootDirectory / "out" / "ClassIsland_Dev" / "bin";

    readonly AbsolutePath NupkgEntryProject =
        RootDirectory / "ClassIsland.Filter.Linux.slnf";

    readonly AbsolutePath AppOutputPath =
        RootDirectory / "out";

    readonly AbsolutePath AppPublishPath =
        RootDirectory / "out" / "ClassIsland";

    readonly AbsolutePath LauncherPublishPath =
        RootDirectory / "out" / "Launcher";

    readonly AbsolutePath AppSecretsPath =
        RootDirectory / "ClassIsland" / "secrets.g.cs";

    [Parameter("Configuration to build - Default is 'Debug' (local) or 'Release' (server)")]
    readonly Configuration Configuration = Configuration.Release;

    Version GitVersion;
    int GitCommitCount;

    Target GenerateMetadata => _ => _
        .Requires(() => OsName)
        .Requires(() => Arch)
        .Requires(() => Package)
        .Requires(() => BuildType)
        .Requires(() => BuildName)
        .Executes(() =>
        {
            var osRid = OsName switch
            {
                "windows" => "win",
                "linux" => "linux",
                "macos" => "osx",
                _ => throw new InvalidOperationException($"不支持的平台：{OsName}")
            };

            RuntimeIdentifier = $"{osRid}-{Arch}";

            PublishArtifactName =
                $"out_{BuildName}_{OsName}_{Arch}_{BuildType}_{Package}";

            IsSecretFilled =
                !(string.IsNullOrEmpty(ApiSigningKey)
                  || string.IsNullOrEmpty(ApiSigningKeyPs));

            AppPublishArtifactPath =
                AppOutputPath / PublishArtifactName + ".zip";

            LauncherPublishArtifactPath =
                AppOutputPath / PublishArtifactName + ".zip";

            Log.Information("AppVersion = {AppVersion}", AppVersion);
            Log.Information("RuntimeIdentifier = {RuntimeIdentifier}", RuntimeIdentifier);
            Log.Information("IsSecretFilled = {IsSecretFilled}", IsSecretFilled);
            Log.Information("PublishArtifactName = {PublishArtifactName}", PublishArtifactName);
            Log.Information("AppPublishArtifactPath = {AppPublishArtifactPath}", AppPublishArtifactPath);
            Log.Information("LauncherPublishArtifactPath = {LauncherPublishArtifactPath}", LauncherPublishArtifactPath);
        });

    Target PopulateGitVersion => _ => _
        .Executes(() =>
        {
            // Try to get the latest Git tag.
            // Git may return an error message when no tags exist.
            var gitVersionOutput = Git("describe --tags --abbrev=0")
                .StdToText()
                ?.Trim();

            // Only accept valid numeric .NET versions.
            if (Version.TryParse(gitVersionOutput, out var parsedVersion))
            {
                GitVersion = parsedVersion;
            }
            // Use AppVersion supplied by CI when no valid numeric tag exists.
            else if (Version.TryParse(AppVersion, out var appVersion))
            {
                GitVersion = appVersion;

                Log.Information(
                    "No valid numeric Git tag found. Using AppVersion: {AppVersion}",
                    GitVersion);
            }
            // Safe fallback for local builds.
            else
            {
                GitVersion = new Version(0, 0, 0, 0);

                Log.Warning(
                    "No valid Git tag or AppVersion found. Using fallback version: {GitVersion}",
                    GitVersion);
            }

            // Get Git commit count.
            var commitCountOutput = Git("rev-list --count HEAD")
                .StdToText()
                ?.Trim();

            GitCommitCount = int.TryParse(commitCountOutput, out var count)
                ? count
                : 0;

            Log.Information("GitVersion = {GitVersion}", GitVersion);
            Log.Information("GitCommitCount = {GitCommitCount}", GitCommitCount);
        });

    Target CleanOutputDir => _ => _
        .Executes(() =>
        {
            if (!Directory.Exists(AppOutputPath))
            {
                return;
            }

            foreach (var dir in Directory.EnumerateDirectories(AppOutputPath))
            {
                if (Path.GetFullPath(dir) == PluginDevAppPath)
                {
                    continue;
                }

                Directory.Delete(dir, true);
            }

            foreach (var file in Directory.EnumerateFiles(AppOutputPath))
            {
                File.Delete(file);
            }
        });

    static string PlatformExecutableExtension =>
        OperatingSystem.IsWindows() ? ".exe" : "";
}
