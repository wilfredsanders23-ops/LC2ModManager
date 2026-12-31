using System.Text.RegularExpressions;

namespace LC2ModManager.Services;

public static class ModCacheService
{
    public static string BuildCachePrefix(int? nexusModId, string? gitHubRepo, string? version)
    {
        var safeVer = SanitizeToken(NormalizeVersion(version));
        if (string.IsNullOrEmpty(safeVer)) safeVer = "latest";

        if (nexusModId.HasValue && nexusModId.Value > 0)
        {
            return $"nx_{nexusModId.Value}_v{safeVer}__";
        }
        if (!string.IsNullOrWhiteSpace(gitHubRepo))
        {
            return $"gh_{SanitizeToken(gitHubRepo)}_v{safeVer}__";
        }
        return string.Empty;
    }

    public static string? StorePackage(
        string sourceFilePath,
        string cacheDir,
        int? nexusModId,
        string? gitHubRepo,
        string? version)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath)) return null;
        var prefix = BuildCachePrefix(nexusModId, gitHubRepo, version);
        if (string.IsNullOrEmpty(prefix)) return null;

        try
        {
            Directory.CreateDirectory(cacheDir);
            var origName = SanitizeFileName(Path.GetFileName(sourceFilePath));
            var destPath = Path.Combine(cacheDir, prefix + origName);
            if (string.Equals(Path.GetFullPath(sourceFilePath), Path.GetFullPath(destPath), StringComparison.OrdinalIgnoreCase))
            {
                return destPath;
            }
            File.Copy(sourceFilePath, destPath, overwrite: true);
            return destPath;
        }
        catch
        {
            return null;
        }
    }

    public static string? TryFindCachedPackage(
        string cacheDir,
        int? nexusModId,
        string? gitHubRepo,
        string? version)
    {
        if (string.IsNullOrWhiteSpace(cacheDir) || !Directory.Exists(cacheDir)) return null;
        if (string.IsNullOrWhiteSpace(version)) return null;

        var prefix = BuildCachePrefix(nexusModId, gitHubRepo, version);
        if (string.IsNullOrEmpty(prefix)) return null;

        try
        {
            return Directory.EnumerateFiles(cacheDir, prefix + "*")
                .Where(f =>
                {
                    var ext = Path.GetExtension(f).ToLowerInvariant();
                    return ext is ".zip" or ".rar" or ".7z" or ".dll";
                })
                .Select(f => new FileInfo(f))
                .Where(fi => fi.Exists && fi.Length > 0)
                .OrderByDescending(fi => fi.LastWriteTimeUtc)
                .Select(fi => fi.FullName)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    public static (int FileCount, long TotalBytes) GetCacheStats(string cacheDir)
    {
        if (string.IsNullOrWhiteSpace(cacheDir) || !Directory.Exists(cacheDir))
        {
            return (0, 0);
        }

        try
        {
            var files = Directory.EnumerateFiles(cacheDir, "*", SearchOption.TopDirectoryOnly)
                .Select(f => new FileInfo(f))
                .Where(fi => fi.Exists)
                .ToList();
            return (files.Count, files.Sum(fi => fi.Length));
        }
        catch
        {
            return (0, 0);
        }
    }

    public static int ClearCacheToRecycleBin(string cacheDir)
    {
        if (string.IsNullOrWhiteSpace(cacheDir) || !Directory.Exists(cacheDir)) return 0;
        int moved = 0;
        foreach (var file in Directory.EnumerateFiles(cacheDir, "*", SearchOption.TopDirectoryOnly).ToList())
        {
            RecycleBinService.SendToRecycleBin(file);
            moved++;
        }
        return moved;
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):0.0} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):0.00} GB";
    }

    private static string NormalizeVersion(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return string.Empty;
        var s = v.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        return s.Trim();
    }

    private static string SanitizeToken(string value) =>
        Regex.Replace(value ?? string.Empty, @"[^A-Za-z0-9._-]+", "_").Trim('_');

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(name.Select(ch => invalid.Contains(ch) ? '_' : ch));
    }
}
