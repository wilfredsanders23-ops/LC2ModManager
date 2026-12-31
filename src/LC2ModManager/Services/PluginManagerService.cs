using System.Diagnostics;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public sealed class ImportOutcome
{
    public bool IsBepInExRuntime { get; init; }
    public bool IsUpdate { get; init; }
    public string Message { get; init; } = string.Empty;
    public int FileCount { get; init; }
    public InstalledModRecord? Record { get; init; }
}

public static class PluginManagerService
{
    private const string DisabledSuffix = ".disabled";
    private static readonly string[] StructuredSubDirs = { "plugins", "patchers", "config" };

    public static string GetPluginsDir(string gameDir) => Path.Combine(gameDir, "BepInEx", "plugins");
    public static string GetConfigDir(string gameDir) => Path.Combine(gameDir, "BepInEx", "config");
    public static string GetBepInExDir(string gameDir) => Path.Combine(gameDir, "BepInEx");

    public static List<PluginModItem> ScanPlugins(string gameDir)
    {
        var result = new List<PluginModItem>();
        if (string.IsNullOrWhiteSpace(gameDir)) return result;

        var pluginsDir = GetPluginsDir(gameDir);
        if (!Directory.Exists(pluginsDir)) return result;

        foreach (var file in Directory.EnumerateFiles(pluginsDir, "*", SearchOption.AllDirectories))
        {
            bool isEnabledDll = file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
            bool isDisabledDll = file.EndsWith(".dll" + DisabledSuffix, StringComparison.OrdinalIgnoreCase);
            if (!isEnabledDll && !isDisabledDll) continue;

            var relPath = Path.GetRelativePath(pluginsDir, file).Replace('\\', '/');
            var relKey = isDisabledDll ? relPath[..^DisabledSuffix.Length] : relPath;
            var folderGroup = Path.GetDirectoryName(relKey.Replace('/', Path.DirectorySeparatorChar)) ?? string.Empty;
            var stem = Path.GetFileNameWithoutExtension(relKey);

            var item = new PluginModItem
            {
                RelativeKey = relKey,
                FullPath = file,
                DisplayName = stem,
                Version = "1.0.0",
                FolderGroup = folderGroup.Replace('\\', '/'),
                Enabled = isEnabledDll
            };

            TryReadVersionMetadata(file, item);
            result.Add(item);
        }

        return result
            .OrderBy(i => i.FolderGroup, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static void SetPluginEnabled(PluginModItem item, bool enabled)
    {
        if (item.Enabled == enabled && File.Exists(item.FullPath)) return;
        if (!File.Exists(item.FullPath))
        {
            throw new FileNotFoundException("找不到对应的插件文件。", item.FullPath);
        }

        string targetPath = enabled
            ? (item.FullPath.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase)
                ? item.FullPath[..^DisabledSuffix.Length]
                : item.FullPath)
            : (item.FullPath.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase)
                ? item.FullPath
                : item.FullPath + DisabledSuffix);

        if (!string.Equals(item.FullPath, targetPath, StringComparison.OrdinalIgnoreCase))
        {
            if (File.Exists(targetPath)) File.Delete(targetPath);
            File.Move(item.FullPath, targetPath);
        }

        item.FullPath = targetPath;
        item.Enabled = enabled;
    }

    public static void SetTrackedModEnabled(InstalledModRecord record, string gameDir, bool enabled)
    {
        var plugins = ScanPlugins(gameDir);
        var keySet = new HashSet<string>(record.PluginKeys, StringComparer.OrdinalIgnoreCase);
        foreach (var plugin in plugins.Where(p => keySet.Contains(p.RelativeKey)))
        {
            SetPluginEnabled(plugin, enabled);
        }
    }

    public static (int EnabledCount, int DisabledCount) ApplyPreset(string gameDir, ModPreset preset)
    {
        var plugins = ScanPlugins(gameDir);
        var enabledSet = new HashSet<string>(preset.EnabledPluginKeys, StringComparer.OrdinalIgnoreCase);

        int enabledCount = 0;
        int disabledCount = 0;
        foreach (var plugin in plugins)
        {
            bool shouldEnable = enabledSet.Contains(plugin.RelativeKey);
            SetPluginEnabled(plugin, shouldEnable);
            if (shouldEnable) enabledCount++;
            else disabledCount++;
        }

        return (enabledCount, disabledCount);
    }

    public static void CapturePresetFromPlugins(string gameDir, ModPreset preset)
    {
        var plugins = ScanPlugins(gameDir);
        preset.EnabledPluginKeys = plugins
            .Where(p => p.Enabled)
            .Select(p => p.RelativeKey)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static ImportOutcome ImportFile(string filePath, string gameDir)
    {
        return ImportPackageWithTracking(filePath, gameDir, new AppSettings(), null);
    }

    public static ImportOutcome ImportPackageWithTracking(
        string filePath,
        string gameDir,
        AppSettings settings,
        PendingNexusInstall? nexusMeta = null,
        string? thumbsCacheDir = null)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            throw new FileNotFoundException("找不到要导入的文件。", filePath);
        }

        if (!GameLocator.ValidateGameDirectory(gameDir))
        {
            throw new InvalidOperationException("游戏目录无效，未找到 LostCastle2.exe。");
        }

        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext == ".zip" && DoorstopService.IsBepInExZip(filePath))
        {
            DoorstopService.ExtractBepInExZipToGameDir(filePath, gameDir);
            return new ImportOutcome
            {
                IsBepInExRuntime = true,
                Message = $"已检测到并部署 BepInEx 6 (IL2CPP) 框架：{Path.GetFileName(filePath)}"
            };
        }

        if (ext != ".dll" && ext != ".zip" && ext != ".rar" && ext != ".7z")
        {
            throw new NotSupportedException($"暂不支持导入 {ext} 文件，请使用 .zip / .rar / .7z / .dll 文件。");
        }

        // Check if this is an update for an existing tracked mod (Nexus or GitHub)
        InstalledModRecord? existingRecord = null;
        if (nexusMeta != null)
        {
            if (nexusMeta.ModId.HasValue)
            {
                existingRecord = settings.InstalledMods.FirstOrDefault(r => r.NexusModId == nexusMeta.ModId.Value);
            }
            if (existingRecord == null && !string.IsNullOrWhiteSpace(nexusMeta.GitHubRepo))
            {
                existingRecord = settings.InstalledMods.FirstOrDefault(r =>
                    string.Equals(r.GitHubRepo, nexusMeta.GitHubRepo, StringComparison.OrdinalIgnoreCase));
            }
        }

        bool wasDisabledBeforeUpdate = false;
        if (existingRecord != null)
        {
            var beforePlugins = ScanPlugins(gameDir);
            var existingKeys = new HashSet<string>(existingRecord.PluginKeys, StringComparer.OrdinalIgnoreCase);
            var matching = beforePlugins.Where(p => existingKeys.Contains(p.RelativeKey)).ToList();
            if (matching.Count > 0 && matching.All(p => !p.Enabled))
            {
                wasDisabledBeforeUpdate = true;
            }

            // Clean old managed files (NEVER touches config/*.cfg)
            RemoveManagedFiles(existingRecord, gameDir);
        }

        var recordIdHint = existingRecord?.Id ?? Guid.NewGuid().ToString("N")[..12];
        Lc2ModManifest? packageManifest = null;
        string? cachedLocalIconPath = null;
        List<string> installedFilesRelativeToBepInEx;
        if (ext == ".dll")
        {
            installedFilesRelativeToBepInEx = InstallBareDll(filePath, gameDir);
            packageManifest = ModManifestService.FindAdjacentToPlugin(filePath);
            var adjIcon = ModManifestService.FindAdjacentIcon(filePath);
            if (!string.IsNullOrWhiteSpace(adjIcon))
            {
                cachedLocalIconPath = CacheLocalIcon(adjIcon, thumbsCacheDir, recordIdHint);
            }
        }
        else
        {
            (installedFilesRelativeToBepInEx, packageManifest, cachedLocalIconPath) =
                InstallModZip(filePath, gameDir, thumbsCacheDir, recordIdHint);
        }

        if (installedFilesRelativeToBepInEx.Count == 0)
        {
            throw new InvalidOperationException("压缩包内未找到可放入 BepInEx 的 Mod 文件。");
        }

        var managedFiles = installedFilesRelativeToBepInEx
            .Where(f => !f.StartsWith("config/", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var pluginKeys = managedFiles
            .Where(f => f.StartsWith("plugins/", StringComparison.OrdinalIgnoreCase) &&
                        f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(f => f["plugins/".Length..])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var record = existingRecord ?? new InstalledModRecord { Id = recordIdHint };
        if (nexusMeta != null)
        {
            if (nexusMeta.ModId.HasValue) record.NexusModId = nexusMeta.ModId;
            if (nexusMeta.FileId.HasValue) record.NexusFileId = nexusMeta.FileId;
            if (!string.IsNullOrWhiteSpace(nexusMeta.GitHubRepo)) record.GitHubRepo = nexusMeta.GitHubRepo;
            if (!string.IsNullOrWhiteSpace(nexusMeta.GitHubReleaseUrl)) record.GitHubReleaseUrl = nexusMeta.GitHubReleaseUrl;
            if (!string.IsNullOrWhiteSpace(nexusMeta.Name)) record.Name = nexusMeta.Name;
            if (!string.IsNullOrWhiteSpace(nexusMeta.Version)) record.Version = nexusMeta.Version;
            if (!string.IsNullOrWhiteSpace(nexusMeta.Author)) record.Author = nexusMeta.Author;
            if (!string.IsNullOrWhiteSpace(nexusMeta.Summary)) record.Summary = nexusMeta.Summary;
            if (!string.IsNullOrWhiteSpace(nexusMeta.PictureUrl)) record.PictureUrl = nexusMeta.PictureUrl;
            if (nexusMeta.NexusUpdatedAt.HasValue) record.NexusUpdatedAt = nexusMeta.NexusUpdatedAt;
        }
        else if (string.IsNullOrWhiteSpace(record.Name))
        {
            record.Name = Path.GetFileNameWithoutExtension(filePath);
            // Try reading DLL FileVersionInfo if present
            var firstDllRel = pluginKeys.FirstOrDefault();
            if (firstDllRel != null)
            {
                var dllAbs = Path.Combine(GetPluginsDir(gameDir), firstDllRel.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(dllAbs))
                {
                    try
                    {
                        var vi = FileVersionInfo.GetVersionInfo(dllAbs);
                        if (!string.IsNullOrWhiteSpace(vi.ProductName)) record.Name = vi.ProductName.Trim();
                        if (!string.IsNullOrWhiteSpace(vi.FileVersion) && vi.FileVersion != "0.0.0.0") record.Version = vi.FileVersion.Trim();
                        if (!string.IsNullOrWhiteSpace(vi.CompanyName)) record.Author = vi.CompanyName.Trim();
                        if (!string.IsNullOrWhiteSpace(vi.FileDescription)) record.Summary = vi.FileDescription.Trim();
                    }
                    catch { }
                }
            }
        }

        if (packageManifest != null)
        {
            record.Manifest = packageManifest;
            if (nexusMeta == null || string.IsNullOrWhiteSpace(record.Name))
            {
                var mName = packageManifest.GetDisplayName(useChinese: true);
                if (!string.IsNullOrWhiteSpace(mName)) record.Name = mName;
            }
            if (string.IsNullOrWhiteSpace(record.Author) && !string.IsNullOrWhiteSpace(packageManifest.Author))
            {
                record.Author = packageManifest.Author.Trim();
            }
            if ((string.IsNullOrWhiteSpace(record.Version) || record.Version == "1.0.0") && !string.IsNullOrWhiteSpace(packageManifest.Version))
            {
                record.Version = packageManifest.Version.Trim();
            }
            if (string.IsNullOrWhiteSpace(record.Summary))
            {
                var mSum = packageManifest.GetDisplaySummary(useChinese: true);
                if (!string.IsNullOrWhiteSpace(mSum)) record.Summary = mSum;
            }
        }

        if (!string.IsNullOrWhiteSpace(cachedLocalIconPath) && string.IsNullOrWhiteSpace(record.PictureUrl))
        {
            record.PictureUrl = cachedLocalIconPath;
        }

        record.InstalledAt = DateTime.UtcNow;
        record.SourceFileName = Path.GetFileName(filePath);
        record.PluginKeys = pluginKeys;
        record.ManagedFiles = managedFiles;

        if (existingRecord == null)
        {
            // Merge with any previously tracked record that shares the exact same plugin key
            var duplicate = settings.InstalledMods.FirstOrDefault(r =>
                r.PluginKeys.Count > 0 && r.PluginKeys.Any(k => pluginKeys.Contains(k, StringComparer.OrdinalIgnoreCase)));
            if (duplicate != null)
            {
                settings.InstalledMods.Remove(duplicate);
            }
            settings.InstalledMods.Add(record);
        }

        if (wasDisabledBeforeUpdate)
        {
            SetTrackedModEnabled(record, gameDir, enabled: false);
        }

        bool isUpdate = existingRecord != null;
        return new ImportOutcome
        {
            IsUpdate = isUpdate,
            FileCount = installedFilesRelativeToBepInEx.Count,
            Record = record,
            Message = isUpdate
                ? $"已更新 {record.Name} → {record.Version}（{installedFilesRelativeToBepInEx.Count} 个文件，已保留配置）"
                : $"已安装 {record.Name}（{installedFilesRelativeToBepInEx.Count} 个文件）"
        };
    }

    public static void UninstallTrackedMod(InstalledModRecord record, string gameDir, AppSettings settings)
    {
        RemoveManagedFiles(record, gameDir);
        settings.InstalledMods.Remove(record);
    }

    private static void RemoveManagedFiles(InstalledModRecord record, string gameDir)
    {
        var bepInExRoot = Path.GetFullPath(GetBepInExDir(gameDir)).TrimEnd(Path.DirectorySeparatorChar);
        var protectedRoots = new[]
        {
            Path.GetFullPath(GetPluginsDir(gameDir)).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(Path.Combine(bepInExRoot, "patchers")).TrimEnd(Path.DirectorySeparatorChar)
        };

        foreach (var rel in record.ManagedFiles)
        {
            if (rel.StartsWith("config/", StringComparison.OrdinalIgnoreCase)) continue;
            var abs = Path.Combine(bepInExRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(abs)) File.Delete(abs);
            if (File.Exists(abs + DisabledSuffix)) File.Delete(abs + DisabledSuffix);

            CleanupEmptyParents(abs, protectedRoots);
        }
    }

    private static List<string> InstallBareDll(string filePath, string gameDir)
    {
        var pluginsDir = GetPluginsDir(gameDir);
        Directory.CreateDirectory(pluginsDir);
        var fileName = Path.GetFileName(filePath);
        var destPath = Path.Combine(pluginsDir, fileName);
        File.Copy(filePath, destPath, true);
        return new List<string> { $"plugins/{fileName}" };
    }

    private static (List<string> Files, Lc2ModManifest? Manifest, string? CachedLocalIconPath) InstallModZip(
        string zipPath,
        string gameDir,
        string? thumbsCacheDir,
        string recordIdHint)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "LC2MM_mod_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            ZipSafety.ExtractArchiveSafely(zipPath, tempDir);

            var root = ZipSafety.UnwrapSingleWrapperFolder(tempDir);
            var manifest = ModManifestService.FindAndParseInDirectory(root);

            // Cache icon.png / local cover BEFORE finally deletes tempDir
            string? cachedIconPath = null;
            var localIcon = ModManifestService.FindIconInDirectory(root, manifest);
            if (!string.IsNullOrWhiteSpace(localIcon))
            {
                cachedIconPath = CacheLocalIcon(localIcon, thumbsCacheDir, recordIdHint);
            }

            var bepInExDir = GetBepInExDir(gameDir);
            Directory.CreateDirectory(GetPluginsDir(gameDir));
            Directory.CreateDirectory(GetConfigDir(gameDir));

            var bepInExSub = FindChildDirectoryIgnoreCase(root, "BepInEx");
            var hasTopLevelSub = StructuredSubDirs.Any(s => FindChildDirectoryIgnoreCase(root, s) != null);

            if (bepInExSub != null)
            {
                return (CopyStructuredSubDirs(bepInExSub, bepInExDir), manifest, cachedIconPath);
            }
            if (hasTopLevelSub)
            {
                return (CopyStructuredSubDirs(root, bepInExDir), manifest, cachedIconPath);
            }

            var installed = new List<string>();
            var folderName = SanitizeName(Path.GetFileNameWithoutExtension(zipPath));
            var targetDir = Path.Combine(GetPluginsDir(gameDir), folderName);
            foreach (var srcFile in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                var name = Path.GetFileName(srcFile);
                if (name.Equals("winhttp.dll", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("doorstop_config.ini", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var rel = Path.GetRelativePath(root, srcFile);
                var dest = Path.Combine(targetDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(srcFile, dest, true);
                installed.Add(Path.GetRelativePath(bepInExDir, dest).Replace('\\', '/'));
            }
            return (installed, manifest, cachedIconPath);
        }
        finally
        {
            ZipSafety.TryDeleteDirectory(tempDir);
        }
    }

    private static string? CacheLocalIcon(string sourceIconPath, string? thumbsCacheDir, string recordIdHint)
    {
        if (string.IsNullOrWhiteSpace(thumbsCacheDir) || string.IsNullOrWhiteSpace(sourceIconPath) || !File.Exists(sourceIconPath))
            return null;
        try
        {
            Directory.CreateDirectory(thumbsCacheDir);
            var ext = Path.GetExtension(sourceIconPath).ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(ext)) ext = ".png";
            var safeId = SanitizeName(recordIdHint);
            var dest = Path.Combine(thumbsCacheDir, $"local_{safeId}{ext}");
            File.Copy(sourceIconPath, dest, overwrite: true);
            return dest;
        }
        catch
        {
            return null;
        }
    }

    private static List<string> CopyStructuredSubDirs(string sourceRoot, string destBepInExDir)
    {
        var installed = new List<string>();
        foreach (var sub in StructuredSubDirs)
        {
            var srcSub = FindChildDirectoryIgnoreCase(sourceRoot, sub);
            if (srcSub == null) continue;

            var isConfig = sub.Equals("config", StringComparison.OrdinalIgnoreCase);
            var destSub = Path.Combine(destBepInExDir, sub);

            foreach (var srcFile in Directory.EnumerateFiles(srcSub, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(srcSub, srcFile);
                var destFile = Path.Combine(destSub, rel);

                // Preserve user's existing .cfg files when installing/updating mods
                if (isConfig && srcFile.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) && File.Exists(destFile))
                {
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(destFile)!);
                File.Copy(srcFile, destFile, true);
                installed.Add($"{sub}/{rel.Replace('\\', '/')}");
            }
        }
        return installed;
    }

    public static void DeletePlugin(PluginModItem item, string gameDir)
    {
        if (File.Exists(item.FullPath))
        {
            File.Delete(item.FullPath);
        }

        var pluginsRoot = Path.GetFullPath(GetPluginsDir(gameDir)).TrimEnd(Path.DirectorySeparatorChar);
        CleanupEmptyParents(item.FullPath, new[] { pluginsRoot });
    }

    private static void CleanupEmptyParents(string filePath, string[] stopRoots)
    {
        var current = Path.GetDirectoryName(Path.GetFullPath(filePath));
        while (!string.IsNullOrEmpty(current))
        {
            var normCurrent = current.TrimEnd(Path.DirectorySeparatorChar);
            bool insideAllowed = stopRoots.Any(r => normCurrent.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            if (!insideAllowed) break;

            if (Directory.Exists(current) && !Directory.EnumerateFileSystemEntries(current).Any())
            {
                Directory.Delete(current, false);
                current = Path.GetDirectoryName(current);
            }
            else
            {
                break;
            }
        }
    }

    private static void TryReadVersionMetadata(string filePath, PluginModItem item)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(filePath);
            if (!string.IsNullOrWhiteSpace(info.ProductName)) item.DisplayName = info.ProductName.Trim();
            if (!string.IsNullOrWhiteSpace(info.FileVersion) && info.FileVersion != "0.0.0.0") item.Version = info.FileVersion.Trim();
            if (!string.IsNullOrWhiteSpace(info.CompanyName)) item.Author = info.CompanyName.Trim();
            if (!string.IsNullOrWhiteSpace(info.FileDescription)) item.Description = info.FileDescription.Trim();
        }
        catch
        {
            // Fallback to filename stem
        }
    }

    private static string? FindChildDirectoryIgnoreCase(string parent, string childName)
    {
        return Directory.EnumerateDirectories(parent)
            .FirstOrDefault(d => Path.GetFileName(d).Equals(childName, StringComparison.OrdinalIgnoreCase));
    }

    private static string SanitizeName(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(raw.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "Mod" : cleaned;
    }
}
