using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public static class ModManifestService
{
    public const string ManifestFileName = "lc2mod.json";
    public const string StandardManifestFileName = "manifest.json";
    public const string StandardIconFileName = "icon.png";

    private const long MaxLocalIconBytes = 5 * 1024 * 1024;
    private static readonly string[] SupportedImageExtensions = { ".png", ".jpg", ".jpeg", ".webp" };

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonDocumentOptions DocOpts = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly Regex BepInExVersionRegex = new(
        @"^bepinex(?:\s*(?:>=|>|==|=|\s)\s*([^\s]*))?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ThunderstoreBepInExRegex = new(
        @"^BepInEx-BepInExPack(?:_[A-Za-z0-9]+)?-([0-9][0-9A-Za-z._-]*)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ThunderstoreDepRegex = new(
        @"^([A-Za-z0-9_]+)-([A-Za-z0-9_]+)-([0-9]+\.[0-9]+\.[0-9]+[0-9A-Za-z._-]*)$",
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

    /// <summary>
    /// Parses an industry-standard Thunderstore / r2modman manifest.json into the unified Lc2ModManifest model.
    /// Rejects non-mod manifests such as Chrome extensions (manifest_version) or PWAs (start_url / short_name).
    /// </summary>
    public static Lc2ModManifest? TryParseStandardManifestJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json, DocOpts);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            // Guard against Chrome extension / PWA web manifests
            if (HasPropertyIgnoreCase(root, "manifest_version") ||
                HasPropertyIgnoreCase(root, "start_url") ||
                HasPropertyIgnoreCase(root, "short_name"))
            {
                return null;
            }

            var name = GetStringIgnoreCase(root, "name").Trim();
            var version = GetStringIgnoreCase(root, "version_number").Trim();
            if (string.IsNullOrWhiteSpace(version)) version = GetStringIgnoreCase(root, "version").Trim();

            var description = GetStringIgnoreCase(root, "description").Trim();
            if (string.IsNullOrWhiteSpace(description)) description = GetStringIgnoreCase(root, "summary").Trim();

            var websiteUrl = GetStringIgnoreCase(root, "website_url").Trim();
            if (string.IsNullOrWhiteSpace(websiteUrl)) websiteUrl = GetStringIgnoreCase(root, "websiteUrl").Trim();

            var author = GetStringIgnoreCase(root, "author").Trim();
            if (string.IsNullOrWhiteSpace(author)) author = GetStringIgnoreCase(root, "author_name").Trim();

            bool hasDependenciesProp = TryGetPropertyIgnoreCase(root, "dependencies", out var depsEl);
            var deps = new List<string>();
            if (hasDependenciesProp && depsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in depsEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String) continue;
                    var s = item.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(s)) deps.Add(s);
                }
            }

            if (string.IsNullOrWhiteSpace(name)) return null;
            if (string.IsNullOrWhiteSpace(version) &&
                string.IsNullOrWhiteSpace(description) &&
                string.IsNullOrWhiteSpace(websiteUrl) &&
                !hasDependenciesProp)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(author) && !string.IsNullOrWhiteSpace(websiteUrl))
            {
                var slug = GitHubModService.NormalizeRepoSlug(websiteUrl);
                if (!string.IsNullOrWhiteSpace(slug))
                {
                    var owner = slug.Split('/', 2).FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(owner)) author = owner;
                }
            }

            return new Lc2ModManifest
            {
                Schema = 1,
                Id = !string.IsNullOrWhiteSpace(author) ? $"{author}.{name}" : name,
                Name = name,
                Author = author,
                Version = version,
                Summary = description,
                WebsiteUrl = websiteUrl,
                Dependencies = deps
            };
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
            var fileName = Path.GetFileName(filePath);
            return fileName.Equals(StandardManifestFileName, StringComparison.OrdinalIgnoreCase)
                ? TryParseStandardManifestJson(text)
                : TryParseJson(text);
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
            // Tier 2 (highest priority): lc2mod.json
            var lc2Manifest = FindAndParseByFileName(rootDir, ManifestFileName);
            if (lc2Manifest != null) return lc2Manifest;

            // Tier 1 (fallback): industry-standard Thunderstore / r2modman manifest.json
            return FindAndParseByFileName(rootDir, StandardManifestFileName);
        }
        catch
        {
            // Ignore unreadable paths gracefully
        }
        return null;
    }

    private static Lc2ModManifest? FindAndParseByFileName(string rootDir, string fileName)
    {
        var rootCandidate = Path.Combine(rootDir, fileName);
        if (File.Exists(rootCandidate))
        {
            var parsed = TryParseFile(rootCandidate);
            if (parsed != null) return parsed;
        }

        foreach (var path in Directory.EnumerateFiles(rootDir, fileName, SearchOption.AllDirectories)
                     .OrderBy(p => p.Length))
        {
            var parsed = TryParseFile(path);
            if (parsed != null) return parsed;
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

            var lc2Candidate = Path.Combine(dir, ManifestFileName);
            if (File.Exists(lc2Candidate))
            {
                var parsed = TryParseFile(lc2Candidate);
                if (parsed != null) return parsed;
            }

            var stdCandidate = Path.Combine(dir, StandardManifestFileName);
            if (File.Exists(stdCandidate))
            {
                return TryParseFile(stdCandidate);
            }
        }
        catch
        {
            return null;
        }
        return null;
    }

    public static string? FindIconInDirectory(string? rootDir, Lc2ModManifest? manifest = null)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir)) return null;
        try
        {
            var fullRoot = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar);

            // 1. Manifest-declared relative cover image (e.g. "assets/preview.png")
            if (!string.IsNullOrWhiteSpace(manifest?.Cover))
            {
                var rawCover = manifest.Cover.Trim();
                if (!rawCover.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !rawCover.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    var normalizedRel = rawCover.Replace('/', Path.DirectorySeparatorChar)
                                                .Replace('\\', Path.DirectorySeparatorChar);
                    if (!normalizedRel.Contains("..", StringComparison.Ordinal))
                    {
                        var relClean = normalizedRel.TrimStart('.').TrimStart(Path.DirectorySeparatorChar);
                        if (!string.IsNullOrWhiteSpace(relClean))
                        {
                            var fullCandidate = Path.GetFullPath(Path.Combine(fullRoot, relClean));
                            if (fullCandidate.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                                IsValidLocalIconFile(fullCandidate))
                            {
                                return fullCandidate;
                            }
                        }
                    }
                }
            }

            // 2. Standard root icon.png
            var rootIcon = Path.Combine(fullRoot, StandardIconFileName);
            if (IsValidLocalIconFile(rootIcon)) return rootIcon;

            // 3. Shallowest nested icon.png
            foreach (var candidate in Directory.EnumerateFiles(fullRoot, StandardIconFileName, SearchOption.AllDirectories)
                         .OrderBy(p => p.Count(c => c == Path.DirectorySeparatorChar || c == '/'))
                         .ThenBy(p => p.Length))
            {
                if (IsValidLocalIconFile(candidate)) return candidate;
            }
        }
        catch
        {
            // Ignore unreadable paths gracefully
        }
        return null;
    }

    public static string? FindAdjacentIcon(string? pluginFilePath, string? pluginsRootDir = null)
    {
        if (string.IsNullOrWhiteSpace(pluginFilePath)) return null;
        try
        {
            var dir = Path.GetDirectoryName(pluginFilePath);
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return null;

            if (!string.IsNullOrWhiteSpace(pluginsRootDir))
            {
                var normDir = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar);
                var normRoot = Path.GetFullPath(pluginsRootDir).TrimEnd(Path.DirectorySeparatorChar);
                if (string.Equals(normDir, normRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return null; // Don't let a loose BepInEx/plugins/icon.png taint unrelated bare DLLs
                }
            }

            var candidate = Path.Combine(dir, StandardIconFileName);
            return IsValidLocalIconFile(candidate) ? candidate : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsValidLocalIconFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            var ext = Path.GetExtension(path);
            if (!SupportedImageExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase)) return false;
            var len = new FileInfo(path).Length;
            return len > 0 && len <= MaxLocalIconBytes;
        }
        catch
        {
            return false;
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
                    foreach (var file in Directory.EnumerateFiles(pluginsDir, StandardManifestFileName, SearchOption.AllDirectories))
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

        // Tier 2: lc2mod.json
        var (lc2, lc2Branch) = await TryFetchRemoteManifestByNameAsync(http, normalized, ManifestFileName, TryParseJson, ct);
        if (lc2 != null) return (lc2, lc2Branch);

        // Tier 1 fallback: standard Thunderstore / r2modman manifest.json
        var (std, stdBranch) = await TryFetchRemoteManifestByNameAsync(http, normalized, StandardManifestFileName, TryParseStandardManifestJson, ct);
        if (std != null) return (std, stdBranch);

        return (null, "main");
    }

    private static async Task<(Lc2ModManifest? Manifest, string Branch)> TryFetchRemoteManifestByNameAsync(
        HttpClient http,
        string normalizedSlug,
        string fileName,
        Func<string?, Lc2ModManifest?> parser,
        CancellationToken ct)
    {
        foreach (var branch in new[] { "main", "master" })
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(5));
                var url = $"https://raw.githubusercontent.com/{normalizedSlug}/{branch}/{fileName}";
                using var resp = await http.GetAsync(url, cts.Token);
                if (!resp.IsSuccessStatusCode) continue;
                var json = await resp.Content.ReadAsStringAsync(cts.Token);
                var parsed = parser(json);
                if (parsed != null) return (parsed, branch);
                break; // File exists on this branch but invalid/non-mod JSON; do not hammer another branch
            }
            catch
            {
                // Ignore network failure or timeout gracefully
            }
        }
        return (null, "main");
    }

    public static async Task<string?> TryResolveRemoteIconUrlAsync(
        HttpClient http,
        string repoSlug,
        string preferredBranch = "main",
        CancellationToken ct = default)
    {
        var normalized = GitHubModService.NormalizeRepoSlug(repoSlug);
        if (string.IsNullOrWhiteSpace(normalized)) return null;

        var branches = new List<string>();
        foreach (var b in new[] { preferredBranch, "main", "master" })
        {
            if (string.IsNullOrWhiteSpace(b)) continue;
            var trimmed = b.Trim();
            if (!branches.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
                branches.Add(trimmed);
        }

        foreach (var branch in branches)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(4));
                var url = $"https://raw.githubusercontent.com/{normalized}/{branch}/{StandardIconFileName}";
                using var req = new HttpRequestMessage(HttpMethod.Head, url);
                using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                if (resp.IsSuccessStatusCode) return url;
            }
            catch
            {
                // Ignore network failure or timeout gracefully
            }
        }
        return null;
    }

    public static (string Kind, string Value, string? MinVersion) ParseReferenceToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return ("guid", string.Empty, null);
        var trimmed = token.Trim();

        var tsBepMatch = ThunderstoreBepInExRegex.Match(trimmed);
        if (tsBepMatch.Success)
        {
            var minVer = tsBepMatch.Groups[1].Value.Trim();
            return ("bepinex", "BepInEx", string.IsNullOrEmpty(minVer) ? null : minVer);
        }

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

        var tsDepMatch = ThunderstoreDepRegex.Match(trimmed);
        if (tsDepMatch.Success)
        {
            var author = tsDepMatch.Groups[1].Value;
            var package = tsDepMatch.Groups[2].Value;
            var version = tsDepMatch.Groups[3].Value;
            return ("thunderstore", $"{author}-{package}", version);
        }

        return ("guid", trimmed, null);
    }

    public static string NormalizePackageMatchKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        return new string(raw.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }

    private static bool HasPropertyIgnoreCase(JsonElement obj, string name) =>
        TryGetPropertyIgnoreCase(obj, name, out _);

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    private static string GetStringIgnoreCase(JsonElement obj, string name)
    {
        if (TryGetPropertyIgnoreCase(obj, name, out var el) && el.ValueKind == JsonValueKind.String)
            return el.GetString() ?? string.Empty;
        return string.Empty;
    }
}
