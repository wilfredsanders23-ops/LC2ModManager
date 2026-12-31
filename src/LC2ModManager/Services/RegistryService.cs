using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LC2ModManager.Services;

public sealed class RegistryDocument
{
    [JsonPropertyName("schema")]
    public int Schema { get; set; } = 1;

    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = string.Empty;

    [JsonPropertyName("mods")]
    public List<RegistryModEntry> Mods { get; set; } = new();
}

public sealed class RegistryModEntry
{
    [JsonPropertyName("repo")]
    public string Repo { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("name_en")]
    public string NameEn { get; set; } = string.Empty;

    [JsonPropertyName("author")]
    public string Author { get; set; } = string.Empty;

    [JsonPropertyName("summary_zh")]
    public string SummaryZh { get; set; } = string.Empty;

    [JsonPropertyName("summary_en")]
    public string SummaryEn { get; set; } = string.Empty;

    [JsonPropertyName("linkedNexusModId")]
    public int? LinkedNexusModId { get; set; }

    [JsonPropertyName("categories")]
    public List<string> Categories { get; set; } = new();

    [JsonPropertyName("coopSafe")]
    public bool? CoopSafe { get; set; }
}

public static class RegistryService
{
    public const string DefaultRegistryUrl =
        "https://raw.githubusercontent.com/wilfredsanders23-ops/LC2ModManager/main/registry/mods.json";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly HttpClient DefaultHttp = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AppInfo.UserAgent);
        return client;
    }

    public static List<CuratedGitHubMod> ParseRegistryJson(string? json)
    {
        var result = new List<CuratedGitHubMod>();
        if (string.IsNullOrWhiteSpace(json)) return result;

        try
        {
            var doc = JsonSerializer.Deserialize<RegistryDocument>(json, JsonOpts);
            if (doc?.Mods == null) return result;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in doc.Mods)
            {
                var slug = GitHubModService.NormalizeRepoSlug(entry.Repo);
                if (string.IsNullOrWhiteSpace(slug) || !seen.Add(slug)) continue;

                var ownerFallback = slug.Split('/', 2).FirstOrDefault() ?? string.Empty;
                var repoFallback = slug.Split('/', 2).Skip(1).FirstOrDefault() ?? slug;

                var zhName = !string.IsNullOrWhiteSpace(entry.Name) ? entry.Name.Trim() : repoFallback;
                var enName = !string.IsNullOrWhiteSpace(entry.NameEn) ? entry.NameEn.Trim() : null;
                var author = !string.IsNullOrWhiteSpace(entry.Author) ? entry.Author.Trim() : ownerFallback;
                var zhSum = entry.SummaryZh?.Trim() ?? string.Empty;
                var enSum = entry.SummaryEn?.Trim() ?? string.Empty;
                var cats = entry.Categories?.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToList();

                result.Add(new CuratedGitHubMod(
                    RepoSlug: slug,
                    DisplayName: zhName,
                    Author: author,
                    ChineseSummary: zhSum,
                    EnglishSummary: string.IsNullOrWhiteSpace(enSum) ? zhSum : enSum,
                    LinkedNexusModId: entry.LinkedNexusModId,
                    EnglishName: enName,
                    Categories: (cats != null && cats.Count > 0) ? cats : null,
                    CoopSafe: entry.CoopSafe));
            }
        }
        catch
        {
            return new List<CuratedGitHubMod>();
        }

        return result;
    }

    public static async Task<(List<CuratedGitHubMod> Mods, string Source)> FetchEffectiveRegistryAsync(
        string? cacheFilePath,
        IReadOnlyList<CuratedGitHubMod> builtInFallback,
        string? registryUrl = null,
        HttpClient? httpClient = null,
        CancellationToken ct = default)
    {
        var url = string.IsNullOrWhiteSpace(registryUrl) ? DefaultRegistryUrl : registryUrl.Trim();
        var client = httpClient ?? DefaultHttp;

        // 1. Remote JSON registry (allows old clients to discover newly listed mods)
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(6));
            using var resp = await client.GetAsync(url, cts.Token);
            if (resp.IsSuccessStatusCode)
            {
                var json = await resp.Content.ReadAsStringAsync(cts.Token);
                var parsed = ParseRegistryJson(json);
                if (parsed.Count > 0)
                {
                    if (!string.IsNullOrWhiteSpace(cacheFilePath))
                    {
                        try
                        {
                            var dir = Path.GetDirectoryName(cacheFilePath);
                            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                            await File.WriteAllTextAsync(cacheFilePath, json, cts.Token);
                        }
                        catch { }
                    }
                    return (parsed, "remote");
                }
            }
        }
        catch
        {
            // Fall through to local cache
        }

        // 2. Local cache fallback
        if (!string.IsNullOrWhiteSpace(cacheFilePath) && File.Exists(cacheFilePath))
        {
            try
            {
                var cachedJson = await File.ReadAllTextAsync(cacheFilePath, ct);
                var parsedCache = ParseRegistryJson(cachedJson);
                if (parsedCache.Count > 0)
                {
                    return (parsedCache, "cache");
                }
            }
            catch { }
        }

        // 3. Built-in fallback
        return (builtInFallback.ToList(), "builtin");
    }
}
