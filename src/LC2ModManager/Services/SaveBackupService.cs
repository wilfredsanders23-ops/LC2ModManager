using System.IO.Compression;
using System.Text.Json;

namespace LC2ModManager.Services;

public sealed class SaveBackupMeta
{
    public int SchemaVersion { get; set; } = 1;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string Note { get; set; } = string.Empty;
    public int FileCount { get; set; }
    public long TotalSourceBytes { get; set; }
    public bool HasLocalLow { get; set; }
    public List<string> SteamUserIds { get; set; } = new();
}

public sealed class SaveLocationSummary
{
    public string LocalLowGameDataDir { get; init; } = string.Empty;
    public bool HasLocalLow { get; init; }
    public Dictionary<string, string> SteamUserDirs { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public int TotalFiles { get; init; }
    public long TotalBytes { get; init; }
}

public sealed class SaveBackupInfo
{
    public string FilePath { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public long SizeBytes { get; init; }
    public string Note { get; init; } = string.Empty;
}

public sealed class SaveBackupResult
{
    public string ZipPath { get; init; } = string.Empty;
    public int FileCount { get; init; }
    public long TotalSourceBytes { get; init; }
    public long ZipSizeBytes { get; init; }
    public int SteamAccountCount { get; init; }
}

public sealed class SaveRestoreResult
{
    public string? SafetyBackupPath { get; init; }
    public int RestoredFileCount { get; init; }
    public bool RestoredLocalLow { get; init; }
    public List<string> RestoredSteamAccounts { get; init; } = new();
}

public static class SaveBackupService
{
    private const string LocalLowPrefix = "LocalLow/GameData/";
    private const string SteamCloudPrefix = "SteamCloud/";
    private const string MetaFileName = "backup_meta.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string GetDefaultLocalLowGameDataDir()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(profile, "AppData", "LocalLow", "HunterStudio", "LostCastle2", "DataFile", "GameData");
    }

    public static SaveLocationSummary DiscoverSaveLocations(
        string? gameDir = null,
        string? localLowDirOverride = null,
        IEnumerable<string>? steamRootsOverride = null)
    {
        var localLowDir = string.IsNullOrWhiteSpace(localLowDirOverride)
            ? GetDefaultLocalLowGameDataDir()
            : Path.GetFullPath(localLowDirOverride);

        int totalFiles = 0;
        long totalBytes = 0;
        bool hasLocalLow = false;

        if (Directory.Exists(localLowDir))
        {
            var files = Directory.EnumerateFiles(localLowDir, "*", SearchOption.AllDirectories).ToList();
            if (files.Count > 0)
            {
                hasLocalLow = true;
                totalFiles += files.Count;
                foreach (var f in files)
                {
                    try { totalBytes += new FileInfo(f).Length; } catch { }
                }
            }
        }

        var steamUserDirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var roots = steamRootsOverride != null
            ? steamRootsOverride.Where(r => !string.IsNullOrWhiteSpace(r) && Directory.Exists(r)).ToList()
            : GameLocator.DiscoverSteamRoots(gameDir);

        foreach (var root in roots)
        {
            var userdataDir = Path.Combine(root, "userdata");
            if (!Directory.Exists(userdataDir)) continue;

            IEnumerable<string> userDirs;
            try { userDirs = Directory.EnumerateDirectories(userdataDir); }
            catch { continue; }

            foreach (var userDir in userDirs)
            {
                var userId = Path.GetFileName(userDir);
                if (string.IsNullOrWhiteSpace(userId) || !userId.All(char.IsDigit)) continue;
                if (steamUserDirs.ContainsKey(userId)) continue;

                var appDir = Path.Combine(userDir, GameLocator.SteamAppId);
                if (!Directory.Exists(appDir)) continue;

                var files = Directory.EnumerateFiles(appDir, "*", SearchOption.AllDirectories).ToList();
                if (files.Count == 0) continue;

                steamUserDirs[userId] = appDir;
                totalFiles += files.Count;
                foreach (var f in files)
                {
                    try { totalBytes += new FileInfo(f).Length; } catch { }
                }
            }
        }

        return new SaveLocationSummary
        {
            LocalLowGameDataDir = localLowDir,
            HasLocalLow = hasLocalLow,
            SteamUserDirs = steamUserDirs,
            TotalFiles = totalFiles,
            TotalBytes = totalBytes
        };
    }

    public static SaveBackupResult CreateBackup(
        string backupsDir,
        string? gameDir = null,
        string? note = null,
        string? fileTag = null,
        string? localLowDirOverride = null,
        IEnumerable<string>? steamRootsOverride = null)
    {
        var summary = DiscoverSaveLocations(gameDir, localLowDirOverride, steamRootsOverride);
        if (summary.TotalFiles == 0)
        {
            throw new InvalidOperationException(LocalizationService.T(
                "未在本机找到《失落城堡 2》的存档文件（LocalLow 或 Steam userdata\\2445690）。请先至少启动并进入过一次游戏。",
                "No Lost Castle 2 save files were found (LocalLow or Steam userdata\\2445690). Please launch the game at least once first."));
        }

        Directory.CreateDirectory(backupsDir);

        var tagPart = string.IsNullOrWhiteSpace(fileTag)
            ? string.Empty
            : "_" + string.Join("_", fileTag.Trim().Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        var baseName = $"LC2_SaveBackup_{DateTime.Now:yyyyMMdd_HHmmss}{tagPart}";
        var zipPath = Path.Combine(backupsDir, baseName + ".zip");
        int seq = 1;
        while (File.Exists(zipPath))
        {
            zipPath = Path.Combine(backupsDir, $"{baseName}_{seq++}.zip");
        }

        int fileCount = 0;
        long totalSourceBytes = 0;

        using (var outFs = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var zip = new ZipArchive(outFs, ZipArchiveMode.Create))
        {
            if (summary.HasLocalLow && Directory.Exists(summary.LocalLowGameDataDir))
            {
                foreach (var srcFile in Directory.EnumerateFiles(summary.LocalLowGameDataDir, "*", SearchOption.AllDirectories))
                {
                    var rel = Path.GetRelativePath(summary.LocalLowGameDataDir, srcFile).Replace('\\', '/');
                    AddFileToZip(zip, srcFile, LocalLowPrefix + rel, ref fileCount, ref totalSourceBytes);
                }
            }

            foreach (var (userId, appDir) in summary.SteamUserDirs)
            {
                foreach (var srcFile in Directory.EnumerateFiles(appDir, "*", SearchOption.AllDirectories))
                {
                    var rel = Path.GetRelativePath(appDir, srcFile).Replace('\\', '/');
                    AddFileToZip(zip, srcFile, $"{SteamCloudPrefix}{userId}/{rel}", ref fileCount, ref totalSourceBytes);
                }
            }

            var meta = new SaveBackupMeta
            {
                SchemaVersion = 1,
                CreatedAtUtc = DateTime.UtcNow,
                Note = note?.Trim() ?? string.Empty,
                FileCount = fileCount,
                TotalSourceBytes = totalSourceBytes,
                HasLocalLow = summary.HasLocalLow,
                SteamUserIds = summary.SteamUserDirs.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList()
            };

            var metaEntry = zip.CreateEntry(MetaFileName, CompressionLevel.Optimal);
            using var metaStream = metaEntry.Open();
            JsonSerializer.Serialize(metaStream, meta, JsonOptions);
        }

        return new SaveBackupResult
        {
            ZipPath = zipPath,
            FileCount = fileCount,
            TotalSourceBytes = totalSourceBytes,
            ZipSizeBytes = new FileInfo(zipPath).Length,
            SteamAccountCount = summary.SteamUserDirs.Count
        };
    }

    public static List<SaveBackupInfo> ListBackups(string backupsDir)
    {
        var list = new List<SaveBackupInfo>();
        if (string.IsNullOrWhiteSpace(backupsDir) || !Directory.Exists(backupsDir)) return list;

        foreach (var file in Directory.EnumerateFiles(backupsDir, "*.zip", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var fi = new FileInfo(file);
                string note = string.Empty;
                try
                {
                    using var zip = ZipFile.OpenRead(file);
                    var metaEntry = zip.GetEntry(MetaFileName);
                    if (metaEntry != null)
                    {
                        using var s = metaEntry.Open();
                        var meta = JsonSerializer.Deserialize<SaveBackupMeta>(s, JsonOptions);
                        if (meta != null) note = meta.Note;
                    }
                }
                catch { }

                list.Add(new SaveBackupInfo
                {
                    FilePath = fi.FullName,
                    FileName = fi.Name,
                    CreatedAt = fi.LastWriteTime,
                    SizeBytes = fi.Length,
                    Note = note
                });
            }
            catch { }
        }

        return list.OrderByDescending(x => x.CreatedAt).ToList();
    }

    public static SaveRestoreResult RestoreBackup(
        string zipPath,
        string backupsDir,
        string? gameDir = null,
        bool ignoreGameRunningCheck = false,
        string? localLowDirOverride = null,
        IEnumerable<string>? steamRootsOverride = null)
    {
        if (!ignoreGameRunningCheck && GameLocator.IsGameRunning())
        {
            throw new InvalidOperationException(LocalizationService.T(
                "检测到《失落城堡 2》正在运行，请先关闭游戏再还原存档！",
                "Lost Castle 2 is currently running. Please close the game before restoring saves."));
        }

        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
        {
            throw new FileNotFoundException(LocalizationService.T("找不到指定的存档备份文件。", "Save backup file not found."), zipPath);
        }

        var targetLocalLow = string.IsNullOrWhiteSpace(localLowDirOverride)
            ? GetDefaultLocalLowGameDataDir()
            : Path.GetFullPath(localLowDirOverride);
        var roots = steamRootsOverride != null
            ? steamRootsOverride.Where(r => !string.IsNullOrWhiteSpace(r) && Directory.Exists(r)).ToList()
            : GameLocator.DiscoverSteamRoots(gameDir);

        // Step 1: Pre-scan all entries to validate safety and reject Zip Slip BEFORE touching any file
        using var zip = ZipFile.OpenRead(zipPath);
        var restoreEntries = new List<(ZipArchiveEntry Entry, string DestPath, bool IsLocalLow, string? SteamUserId)>();
        var currentSummary = DiscoverSaveLocations(gameDir, localLowDirOverride, steamRootsOverride);

        foreach (var entry in zip.Entries)
        {
            var entryName = entry.FullName.Replace('\\', '/');
            if (string.IsNullOrEmpty(entryName) || entryName.EndsWith('/')) continue;
            if (entryName.Equals(MetaFileName, StringComparison.OrdinalIgnoreCase)) continue;

            if (entryName.StartsWith('/') || entryName.Contains(':') ||
                entryName.Split('/').Any(seg => seg == ".."))
            {
                throw new InvalidOperationException($"存档备份包含非法路径（已阻止 Zip Slip）：{entryName}");
            }

            if (entryName.StartsWith(LocalLowPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var rel = entryName[LocalLowPrefix.Length..];
                if (string.IsNullOrWhiteSpace(rel)) continue;
                var dest = EnsureContainedPath(targetLocalLow, rel);
                restoreEntries.Add((entry, dest, true, null));
            }
            else if (entryName.StartsWith(SteamCloudPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var rest = entryName[SteamCloudPrefix.Length..];
                var slashIdx = rest.IndexOf('/');
                if (slashIdx <= 0 || slashIdx >= rest.Length - 1)
                {
                    throw new InvalidOperationException($"存档备份包含无效的 SteamCloud 条目：{entryName}");
                }

                var steamUserId = rest[..slashIdx];
                if (!steamUserId.All(char.IsDigit))
                {
                    throw new InvalidOperationException($"存档备份包含非法的 Steam 用户 ID：{steamUserId}");
                }

                var rel = rest[(slashIdx + 1)..];
                string? targetAppDir = currentSummary.SteamUserDirs.TryGetValue(steamUserId, out var existing)
                    ? existing
                    : (roots.Count > 0 ? Path.Combine(roots[0], "userdata", steamUserId, GameLocator.SteamAppId) : null);

                if (string.IsNullOrWhiteSpace(targetAppDir)) continue;

                var dest = EnsureContainedPath(targetAppDir, rel);
                restoreEntries.Add((entry, dest, false, steamUserId));
            }
        }

        if (restoreEntries.Count == 0)
        {
            throw new InvalidOperationException(LocalizationService.T(
                "此压缩包中不包含有效的《失落城堡 2》存档数据。",
                "This zip archive does not contain valid Lost Castle 2 save entries."));
        }

        // Step 2: Create automatic safety backup of current saves before overwriting
        string? safetyBackupPath = null;
        if (currentSummary.TotalFiles > 0)
        {
            var safety = CreateBackup(
                backupsDir,
                gameDir,
                note: "Auto pre-restore backup",
                fileTag: "pre_restore",
                localLowDirOverride: localLowDirOverride,
                steamRootsOverride: steamRootsOverride);
            safetyBackupPath = safety.ZipPath;
        }

        // Step 3: Extract validated entries
        int restoredCount = 0;
        bool restoredLocalLow = false;
        var restoredAccounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (entry, destPath, isLocalLow, steamUserId) in restoreEntries)
        {
            var parentDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            using var inStream = entry.Open();
            using var outStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None);
            inStream.CopyTo(outStream);

            restoredCount++;
            if (isLocalLow) restoredLocalLow = true;
            else if (!string.IsNullOrEmpty(steamUserId)) restoredAccounts.Add(steamUserId);
        }

        return new SaveRestoreResult
        {
            SafetyBackupPath = safetyBackupPath,
            RestoredFileCount = restoredCount,
            RestoredLocalLow = restoredLocalLow,
            RestoredSteamAccounts = restoredAccounts.OrderBy(x => x, StringComparer.Ordinal).ToList()
        };
    }

    public static void DeleteBackupToRecycleBin(string zipPath)
    {
        RecycleBinService.SendToRecycleBin(zipPath);
    }

    private static string EnsureContainedPath(string baseDir, string relativePath)
    {
        var baseFull = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var combined = Path.GetFullPath(Path.Combine(baseFull, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!combined.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"存档路径越界（已阻止 Zip Slip）：{relativePath}");
        }
        return combined;
    }

    private static void AddFileToZip(ZipArchive zip, string srcFile, string entryName, ref int fileCount, ref long totalSourceBytes)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var inStream = new FileStream(srcFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var outStream = entry.Open();
        inStream.CopyTo(outStream);
        fileCount++;
        totalSourceBytes += inStream.Length;
    }
}
