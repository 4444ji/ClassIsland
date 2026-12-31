using System.Diagnostics;
using System.IO.Compression;

var zipPath = args.Length > 0 ? args[0] : throw new ArgumentException("Missing zip path");
var installRoot = args.Length > 1 ? args[1] : throw new ArgumentException("Missing install root");

zipPath = Path.GetFullPath(zipPath);
installRoot = Path.GetFullPath(installRoot);

if (!File.Exists(zipPath))
    throw new FileNotFoundException("Update package not found", zipPath);

if (!Directory.Exists(installRoot))
    throw new DirectoryNotFoundException($"Install root not found: {installRoot}");

var logPath = Path.Combine(installRoot, "updater.log");

void Log(string msg)
{
    var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {msg}";
    Console.WriteLine(line);
    try { File.AppendAllText(logPath, line + Environment.NewLine); } catch { }
}

var tempRoot = Path.Combine(Path.GetTempPath(), "ClassIslandUpdate_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempRoot);

var movedOldApps = new List<(string OldPath, string BackupPath)>();
string? oldLauncherBackup = null;
string? targetAppDir = null;
bool newLauncherCopied = false;
string launcherTarget = Path.Combine(installRoot, "ClassIsland.exe");

try
{
    Log($"Updater started. zip={zipPath}, root={installRoot}");

    // 1. 等 ClassIsland 进程退出
    foreach (var proc in Process.GetProcessesByName("ClassIsland"))
    {
        Log($"Waiting for process {proc.Id} to exit...");
        if (!proc.WaitForExit(30_000))
            throw new TimeoutException($"Process {proc.Id} did not exit in time.");
    }

    // 2. 解压到临时目录
    ZipFile.ExtractToDirectory(zipPath, tempRoot);
    Log("Extracted package.");

    // 3. 校验结构
    var newAppDir = Directory.GetDirectories(tempRoot, "app-*")
        .FirstOrDefault(d =>
        {
            var name = Path.GetFileName(d);
            return !name.EndsWith(".old") && !name.EndsWith(".destroy") && !name.EndsWith(".partial");
        })
        ?? throw new InvalidOperationException("No valid app-* directory in package.");

    var newVersionName = Path.GetFileName(newAppDir);
    var newLauncher = Path.Combine(tempRoot, "ClassIsland.exe");
    var newPackageType = Path.Combine(tempRoot, "PackageType");

    Log($"New app dir: {newVersionName}");

    // 4. 备份旧 app-* 目录
    var oldAppDirs = Directory.GetDirectories(installRoot, "app-*")
        .Where(d =>
        {
            var name = Path.GetFileName(d);
            return !name.EndsWith(".old") && !name.EndsWith(".destroy") && !name.EndsWith(".partial");
        })
        .ToList();

    foreach (var oldDir in oldAppDirs)
    {
        var backup = oldDir + ".old";
        if (Directory.Exists(backup))
            Directory.Delete(backup, recursive: true);

        Directory.Move(oldDir, backup);
        movedOldApps.Add((oldDir, backup));
        Log($"Backed up {Path.GetFileName(oldDir)} -> {Path.GetFileName(backup)}");
    }

    // 5. 移入新 app 目录
    targetAppDir = Path.Combine(installRoot, newVersionName);
    if (Directory.Exists(targetAppDir))
        Directory.Delete(targetAppDir, recursive: true);

    Directory.Move(newAppDir, targetAppDir);
    Log($"Moved new app dir to {targetAppDir}");

    // 6. 替换外层 Launcher 和 PackageType
    if (File.Exists(newLauncher))
    {
        if (File.Exists(launcherTarget))
        {
            oldLauncherBackup = launcherTarget + ".old";
            File.Copy(launcherTarget, oldLauncherBackup, overwrite: true);
        }

        File.Copy(newLauncher, launcherTarget, overwrite: true);
        newLauncherCopied = true;
        Log("Replaced Launcher.");
    }

    if (File.Exists(newPackageType))
    {
        File.Copy(newPackageType, Path.Combine(installRoot, "PackageType"), overwrite: true);
        Log("Replaced PackageType.");
    }

    // 7. 拉起 Launcher
    Log("Starting new Launcher...");
    var startInfo = new ProcessStartInfo
    {
        FileName = launcherTarget,
        WorkingDirectory = installRoot,
        UseShellExecute = true
    };
    Process.Start(startInfo);

    // 8. 清理旧备份
    foreach (var (_, backup) in movedOldApps)
    {
        try { Directory.Delete(backup, recursive: true); Log($"Deleted backup {Path.GetFileName(backup)}"); }
        catch (Exception ex) { Log($"Warning: failed to delete {backup}: {ex.Message}"); }
    }

    if (oldLauncherBackup != null && File.Exists(oldLauncherBackup))
    {
        try { File.Delete(oldLauncherBackup); } catch { }
    }

    Log("Update completed.");
}
catch (Exception ex)
{
    Log($"Update failed: {ex}");

    // 回滚
    try
    {
        if (newLauncherCopied && oldLauncherBackup != null && File.Exists(oldLauncherBackup))
        {
            File.Copy(oldLauncherBackup, launcherTarget, overwrite: true);
            Log("Rolled back Launcher.");
        }

        if (targetAppDir != null && Directory.Exists(targetAppDir))
        {
            Directory.Delete(targetAppDir, recursive: true);
            Log("Removed new app dir.");
        }

        foreach (var (oldPath, backup) in movedOldApps)
        {
            if (Directory.Exists(backup))
            {
                Directory.Move(backup, oldPath);
                Log($"Restored {Path.GetFileName(oldPath)}");
            }
        }

        if (File.Exists(launcherTarget))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = launcherTarget,
                WorkingDirectory = installRoot,
                UseShellExecute = true
            });
            Log("Restarted old Launcher.");
        }
    }
    catch (Exception rollbackEx)
    {
        Log($"Rollback failed: {rollbackEx}");
    }

    Environment.ExitCode = 1;
}
finally
{
    try { Directory.Delete(tempRoot, recursive: true); } catch { }
}