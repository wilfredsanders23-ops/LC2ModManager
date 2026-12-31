using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public sealed class ModChangelogEntry
{
    public string Version { get; set; } = string.Empty;
    public string DateText { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
}

public sealed class ModDetailData
{
    public string FullDescription { get; set; } = string.Empty;
    public List<ModChangelogEntry> Changelogs { get; set; } = new();
    public bool LoadedFromRemote { get; set; }
}

public static class ModDetailService
{
    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly Dictionary<string, ModDetailData> MemoryCache = new(StringComparer.OrdinalIgnoreCase);

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(18) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AppInfo.UserAgent);
        return client;
    }

    public static ModDetailData? TryGetCached(string cacheKey)
    {
        lock (MemoryCache)
        {
            return MemoryCache.TryGetValue(cacheKey, out var d) ? d : null;
        }
    }

    public static async Task<ModDetailData> FetchDetailAsync(
        int? nexusModId,
        string? gitHubRepo,
        string? fallbackSummary,
        CancellationToken ct = default)
    {
        string key = !string.IsNullOrWhiteSpace(gitHubRepo)
            ? $"gh:{gitHubRepo}"
            : (nexusModId.HasValue ? $"nx:{nexusModId.Value}" : string.Empty);

        if (!string.IsNullOrEmpty(key))
        {
            var cached = TryGetCached(key);
            if (cached != null) return cached;
        }

        var data = new ModDetailData
        {
            FullDescription = fallbackSummary ?? string.Empty
        };

        try
        {
            if (!string.IsNullOrWhiteSpace(gitHubRepo))
            {
                var readmeTask = FetchGitHubReadmeAsync(gitHubRepo, ct);
                var logTask = FetchGitHubChangelogsAsync(gitHubRepo, ct);
                await Task.WhenAll(readmeTask, logTask);

                if (!string.IsNullOrWhiteSpace(readmeTask.Result))
                {
                    data.FullDescription = readmeTask.Result;
                    data.LoadedFromRemote = true;
                }
                if (logTask.Result.Count > 0)
                {
                    data.Changelogs = logTask.Result;
                    data.LoadedFromRemote = true;
                }
            }
            else if (nexusModId.HasValue)
            {
                var descTask = FetchNexusDescriptionAsync(nexusModId.Value, ct);
                var logTask = FetchNexusChangelogsAsync(nexusModId.Value, ct);
                await Task.WhenAll(descTask, logTask);

                if (!string.IsNullOrWhiteSpace(descTask.Result))
                {
                    data.FullDescription = descTask.Result;
                    data.LoadedFromRemote = true;
                }
                if (logTask.Result.Count > 0)
                {
                    data.Changelogs = logTask.Result;
                    data.LoadedFromRemote = true;
                }
            }
        }
        catch
        {
            // Keep graceful fallback
        }

        if (!string.IsNullOrEmpty(key) && data.LoadedFromRemote)
        {
            lock (MemoryCache)
            {
                MemoryCache[key] = data;
            }
        }

        return data;
    }

    public static async Task<string> FetchNexusDescriptionAsync(int modId, CancellationToken ct = default)
    {
        var query = $"{{ legacyMods(ids: [{{ gameId: {NexusModsService.GameId}, modId: {modId} }}]) {{ nodes {{ modId description summary }} }} }}";
        var payload = JsonSerializer.Serialize(new { query });
        using var req = new HttpRequestMessage(HttpMethod.Post, NexusModsService.GraphQlUrl)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };

        using var resp = await Http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return string.Empty;
        var json = await resp.Content.ReadAsStringAsync(ct);

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("legacyMods", out var lm) ||
            !lm.TryGetProperty("nodes", out var nodes) ||
            nodes.ValueKind != JsonValueKind.Array ||
            nodes.GetArrayLength() == 0)
        {
            return string.Empty;
        }

        var node = nodes[0];
        var raw = node.TryGetProperty("description", out var descEl) && descEl.ValueKind == JsonValueKind.String
            ? descEl.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(raw) && node.TryGetProperty("summary", out var sumEl) && sumEl.ValueKind == JsonValueKind.String)
        {
            raw = sumEl.GetString();
        }
        return FormatRichTextToReadablePlainText(raw ?? string.Empty);
    }

    public static async Task<List<ModChangelogEntry>> FetchNexusChangelogsAsync(int modId, CancellationToken ct = default)
    {
        var files = await NexusModsService.FetchModFilesAsync(modId, ct);
        return files
            .OrderByDescending(f => f.Date)
            .Take(10)
            .Select(f =>
            {
                var dateText = f.Date > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(f.Date).ToLocalTime().ToString("yyyy-MM-dd")
                    : string.Empty;
                var notes = !string.IsNullOrWhiteSpace(f.Description)
                    ? FormatRichTextToReadablePlainText(f.Description)
                    : f.Name;
                return new ModChangelogEntry
                {
                    Version = string.IsNullOrWhiteSpace(f.Version) ? f.Name : (f.Version.StartsWith('v') ? f.Version : $"v{f.Version}"),
                    DateText = dateText,
                    Notes = notes
                };
            })
            .ToList();
    }

    public static async Task<string> FetchGitHubReadmeAsync(string repoSlug, CancellationToken ct = default)
    {
        foreach (var branch in new[] { "main", "master" })
        {
            try
            {
                var url = $"https://raw.githubusercontent.com/{repoSlug}/{branch}/README.md";
                using var resp = await Http.GetAsync(url, ct);
                if (!resp.IsSuccessStatusCode) continue;
                var md = await resp.Content.ReadAsStringAsync(ct);
                return FormatMarkdownToReadablePlainText(md);
            }
            catch { }
        }
        return string.Empty;
    }

    public static async Task<List<ModChangelogEntry>> FetchGitHubChangelogsAsync(string repoSlug, CancellationToken ct = default)
    {
        try
        {
            var url = $"https://github.com/{repoSlug}/releases.atom";
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return new List<ModChangelogEntry>();
            var xml = await resp.Content.ReadAsStringAsync(ct);
            return ParseGitHubAtomChangelogs(xml);
        }
        catch
        {
            return new List<ModChangelogEntry>();
        }
    }

    public static List<ModChangelogEntry> ParseGitHubAtomChangelogs(string xmlText, int maxEntries = 8)
    {
        var list = new List<ModChangelogEntry>();
        if (string.IsNullOrWhiteSpace(xmlText)) return list;

        try
        {
            XNamespace atom = "http://www.w3.org/2005/Atom";
            var doc = XDocument.Parse(xmlText);
            var entries = doc.Root?.Elements(atom + "entry").Take(maxEntries);
            if (entries == null) return list;

            foreach (var entry in entries)
            {
                var title = entry.Element(atom + "title")?.Value?.Trim() ?? string.Empty;
                var htmlUrl = entry.Element(atom + "link")?.Attribute("href")?.Value ?? string.Empty;
                var tagMatch = Regex.Match(htmlUrl, @"/releases/tag/([^?#]+)", RegexOptions.IgnoreCase);
                var version = tagMatch.Success ? Uri.UnescapeDataString(tagMatch.Groups[1].Value) : title;
                if (!string.IsNullOrWhiteSpace(version) && !version.StartsWith('v') && char.IsDigit(version[0]))
                {
                    version = "v" + version;
                }

                string dateText = string.Empty;
                var updStr = entry.Element(atom + "updated")?.Value;
                if (DateTime.TryParse(updStr, out var dt))
                {
                    dateText = dt.ToLocalTime().ToString("yyyy-MM-dd");
                }

                var rawContent = entry.Element(atom + "content")?.Value ?? string.Empty;
                var notes = FormatRichTextToReadablePlainText(rawContent);
                if (string.IsNullOrWhiteSpace(notes)) notes = title;

                list.Add(new ModChangelogEntry
                {
                    Version = version,
                    DateText = dateText,
                    Notes = notes
                });
            }
        }
        catch { }

        return list;
    }

    public static string FormatRichTextToReadablePlainText(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var s = raw;

        // Normalize HTML line breaks & list items
        s = Regex.Replace(s, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"</p\s*>", "\n\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"</div\s*>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"</h[1-6]\s*>", "\n\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<li[^>]*>", "• ", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"</li\s*>", "\n", RegexOptions.IgnoreCase);

        // Remove [img]...[/img] blocks and other tags
        s = Regex.Replace(s, @"\[img\].*?\[/img\]", string.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        s = Regex.Replace(s, @"\[\*\]", "• ", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\[/?(?:b|i|u|s|center|left|right|list|quote|code|spoiler|heading|line|font|size|color|url|youtube|video)(?:=[^\]]*)?\]", string.Empty, RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<[^>]+>", string.Empty);

        s = WebUtility.HtmlDecode(s);
        s = s.Replace("\r\n", "\n").Replace('\r', '\n');
        s = Regex.Replace(s, @"[ \t]+\n", "\n");
        s = Regex.Replace(s, @"\n{3,}", "\n\n");
        return s.Trim();
    }

    public static string FormatMarkdownToReadablePlainText(string md)
    {
        if (string.IsNullOrWhiteSpace(md)) return string.Empty;
        var s = md;

        // Strip markdown images & linked badge images
        s = Regex.Replace(s, @"\[!\[[^\]]*\]\([^)]+\)\]\([^)]+\)", string.Empty);
        s = Regex.Replace(s, @"!\[[^\]]*\]\([^)]+\)", string.Empty);
        // Convert markdown links [text](url) -> text
        s = Regex.Replace(s, @"\[([^\]]+)\]\([^)]+\)", "$1");
        // Convert headings
        s = Regex.Replace(s, @"^#{1,6}\s+", "▌ ", RegexOptions.Multiline);
        // Convert bullets
        s = Regex.Replace(s, @"^[\t ]*[-*]\s+", "• ", RegexOptions.Multiline);
        // Strip inline bold/italic markers & backticks lightly
        s = s.Replace("**", string.Empty).Replace("__", string.Empty).Replace("`", string.Empty);
        // Strip raw HTML tags
        s = Regex.Replace(s, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<[^>]+>", string.Empty);
        s = WebUtility.HtmlDecode(s);
        s = s.Replace("\r\n", "\n").Replace('\r', '\n');
        s = Regex.Replace(s, @"\n{3,}", "\n\n");
        return s.Trim();
    }
}
