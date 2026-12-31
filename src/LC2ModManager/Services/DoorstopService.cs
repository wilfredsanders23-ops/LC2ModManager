using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using LC2ModManager.Models;
using SharpCompress.Archives;

namespace LC2ModManager.Services;

public static class DoorstopService
{
    private static readonly Regex EnabledLineRegex = new(
        @"^(\s*enabled\s*=\s*)(true|false)(\s*)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly HashSet<string> ProtectedRootFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "LostCastle2.exe",
        "GameAssembly.dll",
        "UnityPlayer.dll",
        "baselib.dll",
        "UnityCrashHandler64.exe"
    };

    public static bool ReadDoorstopEnabled(string doorstopConfigPath)
    {
        if (!File.Exists(doorstopConfigPath)) return false;
        try
        {
            var text = File.ReadAllText(doorstopConfigPath, Encoding.UTF8);
            var match = EnabledLineRegex.Match(text);
            return match.Success && match.Groups[2].Value.Equals("true", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static void WriteDoorstopEnabled(string doorstopConfigPath, bool enabled)
    {
        if (!File.Exists(doorstopConfigPath))
        {
            throw new FileNotFoundException("未找到 doorstop_config.ini，请先安装 BepInEx 6 (IL2CPP) 框架。", doorstopConfigPath);
        }

        var text = File.ReadAllText(doorstopConfigPath, Encoding.UTF8);
        var valueStr = enabled ? "true" : "false";

        string updated;
        if (EnabledLineRegex.IsMatch(text))
        {
            updated = EnabledLineRegex.Replace(text, $"${{1}}{valueStr}${{3}}", 1);
        }
        else
        {
            var nl = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            if (text.Contains("[General]", StringComparison.OrdinalIgnoreCase))
            {
                updated = Regex.Replace(
                    text,
                    @"(?i)(\[General\][^\r\n]*\r?\n)",
                    $"$1enabled = {valueStr}{nl}");
            }
            else
            {
                updated = $"[General]{nl}enabled = {valueStr}{nl}{text}";
            }
        }

        if (!string.Equals(text, updated, StringComparison.Ordinal))
        {
            File.WriteAllText(doorstopConfigPath, updated, new UTF8Encoding(false));
        }
    }

    public static void SetModMode(string gameDir, bool enableMods, bool toggleWinHttpRename)
    {
        if (!GameLocator.ValidateGameDirectory(gameDir))
        {
            throw new InvalidOperationException("游戏目录无效，未找到 LostCastle2.exe。请在“设置”页重新指定。");
        }

        if (GameLocator.IsGameRunning())
        {
            throw new InvalidOperationException("检测到 LostCastle2.exe 正在运行，请先关闭游戏再切换启动模式。");
        }

        var winHttpPath = Path.Combine(gameDir, "winhttp.dll");
        var winHttpDisabledPath = Path.Combine(gameDir, "winhttp.dll.disabled");
        var doorstopPath = Path.Combine(gameDir, "doorstop_config.ini");
        var coreDir = Path.Combine(gameDir, "BepInEx", "core");

        if (enableMods)
        {
            if (File.Exists(winHttpDisabledPath) && !File.Exists(winHttpPath))
            {
                File.Move(winHttpDisabledPath, winHttpPath);
            }

            if (!File.Exists(winHttpPath) || !File.Exists(doorstopPath) || !Directory.Exists(coreDir))
            {
                throw new InvalidOperationException("当前游戏目录尚未安装完整的 BepInEx 6 (IL2CPP) 框架。请先在“设置”页或通过拖入方式导入 BepInEx 6 压缩包。");
            }

            WriteDoorstopEnabled(doorstopPath, true);
        }
        else
        {
            if (File.Exists(doorstopPath))
            {
                WriteDoorstopEnabled(doorstopPath, false);
            }

            if (toggleWinHttpRename && File.Exists(winHttpPath))
            {
                if (File.Exists(winHttpDisabledPath))
                {
                    File.Delete(winHttpDisabledPath);
                }
                File.Move(winHttpPath, winHttpDisabledPath);
            }
        }
    }

    public static bool IsBepInExZip(string zipPath)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath)) return false;
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            var entries = archive.Entries
                .Select(e => e.FullName.Replace('\\', '/').TrimStart('/'))
                .ToList();

            bool hasWinHttp = entries.Any(e =>
                e.Equals("winhttp.dll", StringComparison.OrdinalIgnoreCase) ||
                e.EndsWith("/winhttp.dll", StringComparison.OrdinalIgnoreCase));
            bool hasDoorstop = entries.Any(e =>
                e.Equals("doorstop_config.ini", StringComparison.OrdinalIgnoreCase) ||
                e.EndsWith("/doorstop_config.ini", StringComparison.OrdinalIgnoreCase));
            bool hasCore = entries.Any(e =>
                e.IndexOf("BepInEx/core/BepInEx.Unity.IL2CPP.dll", StringComparison.OrdinalIgnoreCase) >= 0 ||
                e.IndexOf("BepInEx/core/BepInEx.Core.dll", StringComparison.OrdinalIgnoreCase) >= 0);

            return hasWinHttp && hasDoorstop && hasCore;
        }
        catch
        {
            return false;
        }
    }

    public static void ExtractBepInExZipToGameDir(string zipPath, string gameDir)
    {
        if (!GameLocator.ValidateGameDirectory(gameDir))
        {
            throw new InvalidOperationException("游戏目录无效，未找到 LostCastle2.exe。");
        }

        if (GameLocator.IsGameRunning())
        {
            throw new InvalidOperationException("检测到 LostCastle2.exe 正在运行，请先关闭游戏再导入 BepInEx 6。");
        }

        if (!IsBepInExZip(zipPath))
        {
            throw new InvalidOperationException("该压缩包不是有效的 BepInEx 6 (IL2CPP) 框架包（缺少 winhttp.dll、doorstop_config.ini 或 BepInEx/core）。");
        }

        var tempDir = Path.Combine(Path.GetTempPath(), "LC2MM_bep_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            ZipSafety.ExtractZipSafely(zipPath, tempDir);

            var root = ZipSafety.UnwrapSingleWrapperFolder(tempDir);
            if (!File.Exists(Path.Combine(root, "winhttp.dll")) ||
                !File.Exists(Path.Combine(root, "doorstop_config.ini")) ||
                !Directory.Exists(Path.Combine(root, "BepInEx", "core")))
            {
                throw new InvalidOperationException("解压后未找到预期的 BepInEx 目录结构（winhttp.dll / doorstop_config.ini / BepInEx\\core）。");
            }

            // Copy into gameDir without ever overwriting original game binaries
            foreach (var srcFile in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(root, srcFile);
                if (ProtectedRootFiles.Contains(rel)) continue;

                var destFile = Path.Combine(gameDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(destFile)!);
                File.Copy(srcFile, destFile, true);
            }

            // Remove stale winhttp.dll.disabled if present
            var winHttpDisabled = Path.Combine(gameDir, "winhttp.dll.disabled");
            if (File.Exists(winHttpDisabled) && File.Exists(Path.Combine(gameDir, "winhttp.dll")))
            {
                File.Delete(winHttpDisabled);
            }

            WriteDoorstopEnabled(Path.Combine(gameDir, "doorstop_config.ini"), true);
            Directory.CreateDirectory(Path.Combine(gameDir, "BepInEx", "plugins"));
            Directory.CreateDirectory(Path.Combine(gameDir, "BepInEx", "config"));
        }
        finally
        {
            ZipSafety.TryDeleteDirectory(tempDir);
        }
    }

    public static void LaunchGame(string gameDir, AppSettings settings)
    {
        if (settings.LaunchViaSteam)
        {
            Process.Start(new ProcessStartInfo($"steam://rungameid/{settings.SteamAppId}")
            {
                UseShellExecute = true
            });
        }
        else
        {
            if (!GameLocator.ValidateGameDirectory(gameDir))
            {
                throw new InvalidOperationException("游戏目录无效，未找到 LostCastle2.exe。");
            }
            var exe = Path.Combine(gameDir, GameLocator.GameExecutableName);
            Process.Start(new ProcessStartInfo(exe)
            {
                WorkingDirectory = gameDir,
                UseShellExecute = true
            });
        }
    }
}

internal static class ZipSafety
{
    public static void ExtractArchiveSafely(string archivePath, string destinationDir)
    {
        var ext = Path.GetExtension(archivePath).ToLowerInvariant();
        if (ext == ".zip")
        {
            ExtractZipSafely(archivePath, destinationDir);
            return;
        }

        if (ext == ".rar" || ext == ".7z")
        {
            ExtractSharpCompressSafely(archivePath, destinationDir);
            return;
        }

        throw new NotSupportedException($"暂不支持解压 {ext} 格式。");
    }

    private static void ExtractSharpCompressSafely(string archivePath, string destinationDir)
    {
        var fullDestRoot = Path.GetFullPath(destinationDir);
        if (!fullDestRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            fullDestRoot += Path.DirectorySeparatorChar;
        }

        using var archive = ArchiveFactory.OpenArchive(archivePath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Key)) continue;

            var normalizedKey = entry.Key.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            var destPath = Path.GetFullPath(Path.Combine(fullDestRoot, normalizedKey));

            if (!destPath.StartsWith(fullDestRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"压缩包包含不安全的路径（Zip Slip）：{entry.Key}");
            }

            if (entry.IsDirectory)
            {
                Directory.CreateDirectory(destPath);
                continue;
            }

            var parentDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            using var src = entry.OpenEntryStream();
            using var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None);
            src.CopyTo(dst);
        }
    }

    public static void ExtractZipSafely(string zipPath, string destinationDir)
    {
        var fullDestRoot = Path.GetFullPath(destinationDir);
        if (!fullDestRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            fullDestRoot += Path.DirectorySeparatorChar;
        }

        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.FullName)) continue;

            var normalizedEntry = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
            var destPath = Path.GetFullPath(Path.Combine(fullDestRoot, normalizedEntry));

            if (!destPath.StartsWith(fullDestRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"压缩包包含不安全的路径（Zip Slip）：{entry.FullName}");
            }

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(destPath);
                continue;
            }

            var parentDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            entry.ExtractToFile(destPath, true);
        }
    }

    public static string UnwrapSingleWrapperFolder(string rootDir)
    {
        var current = rootDir;
        while (true)
        {
            var files = Directory.GetFiles(current);
            var dirs = Directory.GetDirectories(current);
            if (files.Length == 0 && dirs.Length == 1)
            {
                var subName = Path.GetFileName(dirs[0]);
                if (subName.Equals("BepInEx", StringComparison.OrdinalIgnoreCase) ||
                    subName.Equals("plugins", StringComparison.OrdinalIgnoreCase) ||
                    subName.Equals("patchers", StringComparison.OrdinalIgnoreCase) ||
                    subName.Equals("config", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
                current = dirs[0];
            }
            else
            {
                break;
            }
        }
        return current;
    }

    public static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }
        catch
        {
            // Best-effort cleanup
        }
    }
}
