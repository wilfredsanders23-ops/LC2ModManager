using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public static class ModManifestService
{
    public const string ManifestFileName = "lc2mod.json";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly Regex BepInExVersionRegex = new(
        @"^bepinex\s*(?:>=|>|==|=)?\s*([^\s]*)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static Lc2ModManifest? TryParseJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var manifest = JsonSerializer.Deserialize<Lc2ModManifest>(json, JsonOpts);
            if (manifest == null || !manifest.HasAnyUsefulMetadata()) return null;
            manifest.Categories ??= new List<string>();
            manifest.Dependencies ??= new List<string>();
            manifest.Conflicts ??= new List<string>();
            manifest.ConfigSections ??= new Dictionary<string, string>();
            manifest.ConfigLabels ??= new Dictionary<string, Lc2ConfigLabelManifest>();
            return manifest;
        }
        catch
        {
            return null;
        }
    }

    public static Lc2ModManifest? TryParseFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return null;
        try
        {
            var text = File.ReadAllText(filePath);
            return TryParseJson(text);
        }
        catch
        {
            return null;
        }
    }

    public static Lc2ModManifest? FindAndParseInDirectory(string? rootDir)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir)) return null;
        try
        {
            var rootManifest = Path.Combine(rootDir, ManifestFileName);
            if (File.Exists(rootManifest))
            {
                var parsed = TryParseFile(rootManifest);
                if (parsed != null) return parsed;
            }

            foreach (var path in Directory.EnumerateFiles(rootDir, ManifestFileName, SearchOption.AllDirectories))
            {
                var parsed = TryParseFile(path);
                if (parsed != null) return parsed;
            }
        }
        catch
        {
            // Ignore unreadable paths gracefully
        }
        return null;
    }

    public static Lc2ModManifest? FindAdjacentToPlugin(string? pluginFilePath)
    {
        if (string.IsNullOrWhiteSpace(pluginFilePath)) return null;
        try
        {
            var dir = Path.GetDirectoryName(pluginFilePath);
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return null;
            var candidate = Path.Combine(dir, ManifestFileName);
            return File.Exists(candidate) ? TryParseFile(candidate) : null;
        }
        catch
        {
            return null;
        }
    }

    public static List<Lc2ModManifest> ScanInstalledManifests(
        string? gameDir,
        IEnumerable<InstalledModRecord>? trackedRecords = null)
    {
        var result = new List<Lc2ModManifest>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddIfUnique(Lc2ModManifest m)
        {
            var key = !string.IsNullOrWhiteSpace(m.Id)
                ? $"id:{m.Id.Trim()}"
                : !string.IsNullOrWhiteSpace(m.ConfigFile)
                    ? $"cfg:{m.ConfigFile.Trim()}"
                    : $"name:{m.Name.Trim()}|{m.NameZh.Trim()}";
            if (seen.Add(key)) result.Add(m);
        }

        if (trackedRecords != null)
        {
            foreach (var rec in trackedRecords)
            {
                if (rec.Manifest != null && rec.Manifest.HasAnyUsefulMetadata())
                {
                    AddIfUnique(rec.Manifest);
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(gameDir))
        {
            var pluginsDir = PluginManagerService.GetPluginsDir(gameDir);
            if (Directory.Exists(pluginsDir))
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(pluginsDir, ManifestFileName, SearchOption.AllDirectories))
                    {
                        var parsed = TryParseFile(file);
                        if (parsed != null) AddIfUnique(parsed);
                    }
                }
                catch { }
            }
        }

        return result;
    }

    public static string? ResolveCoverUrl(string? rawCover, string? repoSlug, string branch = "main")
    {
        if (string.IsNullOrWhiteSpace(rawCover)) return null;
        var trimmed = rawCover.Trim();

        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (trimmed.Contains("avatars.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
                Regex.IsMatch(trimmed, @"^https?://github\.com/[^/]+\.png", RegexOptions.IgnoreCase))
            {
                return null;
            }
            return trimmed;
        }

        if (string.IsNullOrWhiteSpace(repoSlug)) return null;

        // Reject path traversal attempts
        var normalizedRel = trimmed.Replace('\\', '/');
        if (normalizedRel.Contains("..", StringComparison.Ordinal) ||
            normalizedRel.StartsWith("/", StringComparison.Ordinal))
        {
            normalizedRel = normalizedRel.TrimStart('/');
            if (normalizedRel.Contains("..", StringComparison.Ordinal)) return null;
        }
        normalizedRel = normalizedRel.TrimStart('.').TrimStart('/');
        if (string.IsNullOrWhiteSpace(normalizedRel)) return null;

        var safeBranch = string.IsNullOrWhiteSpace(branch) ? "main" : branch.Trim();
        return $"https://raw.githubusercontent.com/{repoSlug}/{safeBranch}/{normalizedRel}";
    }

    public static async Task<(Lc2ModManifest? Manifest, string Branch)> TryFetchRemoteGitHubManifestAsync(
        HttpClient http,
        string repoSlug,
        CancellationToken ct = default)
    {
        var normalized = GitHubModService.NormalizeRepoSlug(repoSlug);
        if (string.IsNullOrWhiteSpace(normalized)) return (null, "main");

        foreach (var branch in new[] { "main", "master" })
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(5));
                var url = $"https://raw.githubusercontent.com/{normalized}/{branch}/{ManifestFileName}";
                using var resp = await http.GetAsync(url, cts.Token);
                if (!resp.IsSuccessStatusCode) continue;
                var json = await resp.Content.ReadAsStringAsync(cts.Token);
                var parsed = TryParseJson(json);
                if (parsed != null) return (parsed, branch);
                break; // File exists on this branch but invalid JSON; do not hammer another branch
            }
            catch
            {
                // Ignore network failure or timeout gracefully
            }
        }
        return (null, "main");
    }

    public static (string Kind, string Value, string? MinVersion) ParseReferenceToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return ("guid", string.Empty, null);
        var trimmed = token.Trim();

        var bepMatch = BepInExVersionRegex.Match(trimmed);
        if (bepMatch.Success)
        {
            var minVer = bepMatch.Groups[1].Value.Trim();
            return ("bepinex", "BepInEx", string.IsNullOrEmpty(minVer) ? null : minVer);
        }

        if (trimmed.StartsWith("github:", StringComparison.OrdinalIgnoreCase))
        {
            var rawSlug = trimmed["github:".Length..].Trim();
            var norm = GitHubModService.NormalizeRepoSlug(rawSlug) ?? rawSlug;
            return ("github", norm, null);
        }

        if (trimmed.StartsWith("nexus:", StringComparison.OrdinalIgnoreCase))
        {
            var idPart = trimmed["nexus:".Length..].Trim();
            return ("nexus", idPart, null);
        }

        return ("guid", trimmed, null);
    }
}
