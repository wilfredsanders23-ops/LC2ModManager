using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public sealed record CuratedGitHubMod(
    string RepoSlug,
    string DisplayName,
    string Author,
    string ChineseSummary,
    string EnglishSummary,
    int? LinkedNexusModId = null,
    string? EnglishName = null,
    IReadOnlyList<string>? Categories = null,
    bool? CoopSafe = null);

public static class GitHubModService
{
    public static readonly IReadOnlyList<CuratedGitHubMod> BuiltInLc2Repos = new List<CuratedGitHubMod>
    {
        new("2231825198/-", "海克斯锻体 (GitHub 官方源)", "2231825198",
            "《失落城堡 2》海克斯锻体大型肉鸽扩展模组及附属模块的 GitHub 官方发布源（常比 N 网更早更新，免登录一键直下）。",
            "Official GitHub release source for Hextech Body Tempering and companion modules (often updated earlier than Nexus Mods).",
            LinkedNexusModId: 28,
            EnglishName: "Hextech Body Tempering (Official GitHub)",
            Categories: new[] { "gameplay" },
            CoopSafe: false),
        new("lawrenceujgk80-sketch/CastleSolo", "CastleSolo · 单人冒险辅助面板", "lawrenceujgk80-sketch",
            "《失落城堡 2》单人冒险辅助面板（BepInEx IL2CPP），提供单人局实用信息显示与辅助功能。",
            "Lost Castle 2 solo adventure helper panel (BepInEx IL2CPP) with in-run utility info and stats.",
            EnglishName: "CastleSolo Helper Panel",
            Categories: new[] { "gameplay", "hud" },
            CoopSafe: false),
        new("Kagarinokirie1/LC2AutoWhirlwindMonitor", "双手武器自动旋风斩", "Kagarinokirie1",
            "《失落城堡 2》双手武器自动旋风斩 BepInEx 插件：自动完成二格蓄力、同帧预输入 J 与循环取消连招。",
            "Two-handed weapon auto-whirlwind BepInEx plugin: automatic charge, same-frame J buffer and combo cancel loop.",
            EnglishName: "Auto Whirlwind Combo",
            Categories: new[] { "gameplay" },
            CoopSafe: false),
        new("lluu-frost/LC2-FreeRefresh", "LC2 FreeRefresh · 免费刷新", "lluu-frost",
            "《失落城堡 2》商店/奖励免费刷新 BepInEx 模组，支持免登录直接安装。",
            "Lost Castle 2 free shop/reward refresh BepInEx mod with direct installation.",
            EnglishName: "LC2 FreeRefresh",
            Categories: new[] { "gameplay" },
            CoopSafe: false),
        new("King1309773/LC2ArmorHud", "LC2 Armor HUD · 护甲层数显示", "King1309773",
            "《失落城堡 2》护甲层数实时 HUD 提示插件（BepInEx IL2CPP），清晰掌握当前护甲状态。",
            "Lost Castle 2 armor stack HUD overlay plugin (BepInEx IL2CPP).",
            EnglishName: "LC2 Armor HUD",
            Categories: new[] { "hud", "coop-safe" },
            CoopSafe: true),
        new("greenhat616/LostCastle2CrispFont", "CrispChineseFont · 高清中文字体渲染", "greenhat616",
            "优化《失落城堡 2》中文字体渲染清晰度的 BepInEx 插件（仅客户端视觉优化，联机安全）。",
            "Improves Chinese font rendering crispness in Lost Castle 2 (client-side visual only, co-op safe).",
            EnglishName: "CrispChineseFont",
            Categories: new[] { "visual", "coop-safe" },
            CoopSafe: true)
    };

    /// <summary>Effective curated list: prefers remote registry/mods.json, falls back to local cache and BuiltInLc2Repos.</summary>
    public static IReadOnlyList<CuratedGitHubMod> CurrentCuratedRepos { get; private set; } = BuiltInLc2Repos;

    private static readonly Regex RepoSlugRegex = new(
        @"^(?:https?://(?:www\.)?github\.com/)?([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+?)(?:\.git)?(?:/.*)?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex MarkdownImageRegex = new(
        @"!\[[^\]]*\]\(([^)\s]+)(?:\s+""[^""]*"")?\)|<img[^>]+src=[""']([^""']+)[""']",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly string[] IgnoredImageHints =
    {
        "shields.io",
        "badgen.net",
        "/badge",
        "travis-ci",
        "codecov",
        "github/workflows",
        "star-history",
        "avatars.githubusercontent.com"
    };

    private static readonly string[] PreferredCoverKeywords =
    {
        "battle",
        "preview",
        "cover",
        "banner",
        "screenshot",
        "gameplay",
        "hud",
        "main"
    };

    private static readonly string[] AssetPriority = { ".zip", ".dll", ".7z", ".rar" };

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AppInfo.UserAgent);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        return client;
    }

    public static string? NormalizeRepoSlug(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var match = RepoSlugRegex.Match(input.Trim());
        if (!match.Success) return null;

        var owner = match.Groups[1].Value;
        var repo = match.Groups[2].Value;
        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo)) return null;
        return $"{owner}/{repo}";
    }

    public static string GetRepoUrl(string repoSlug) => $"https://github.com/{repoSlug}";

    public static string? ExtractFirstRealImageFromMarkdown(string repoSlug, string branch, string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return null;
        var candidates = new List<(string Url, int Priority)>();

        foreach (Match m in MarkdownImageRegex.Matches(markdown))
        {
            var raw = !string.IsNullOrWhiteSpace(m.Groups[1].Value)
                ? m.Groups[1].Value.Trim()
                : m.Groups[2].Value.Trim();

            if (string.IsNullOrWhiteSpace(raw)) continue;
            if (raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;

            var lower = raw.ToLowerInvariant();
            if (lower.EndsWith(".svg", StringComparison.Ordinal) ||
                lower.Contains(".svg?", StringComparison.Ordinal) ||
                IgnoredImageHints.Any(h => lower.Contains(h, StringComparison.Ordinal)))
            {
                continue;
            }

            string resolved;
            if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                resolved = raw;
            }
            else
            {
                var rel = raw.TrimStart('.').TrimStart('/');
                if (string.IsNullOrWhiteSpace(rel)) continue;
                resolved = $"https://raw.githubusercontent.com/{repoSlug}/{branch}/{rel}";
            }

            int prio = PreferredCoverKeywords.Any(k => raw.Contains(k, StringComparison.OrdinalIgnoreCase)) ? 0 : 1;
            candidates.Add((resolved, prio));
        }

        return candidates.OrderBy(c => c.Priority).Select(c => c.Url).FirstOrDefault();
    }

    public static async Task<string?> ResolveRepoCoverUrlAsync(
        string repoSlug,
        string? releaseBody,
        CancellationToken ct = default)
    {
        // 1. Check release body markdown first
        var fromRelease = ExtractFirstRealImageFromMarkdown(repoSlug, "main", releaseBody);
        if (!string.IsNullOrWhiteSpace(fromRelease)) return fromRelease;

        // 2. Check repository README.md on main / master branch (raw.githubusercontent.com has no 60/hr API limit)
        foreach (var branch in new[] { "main", "master" })
        {
            try
            {
                var url = $"https://raw.githubusercontent.com/{repoSlug}/{branch}/README.md";
                using var resp = await Http.GetAsync(url, ct);
                if (!resp.IsSuccessStatusCode) continue;
                var md = await resp.Content.ReadAsStringAsync(ct);
                var img = ExtractFirstRealImageFromMarkdown(repoSlug, branch, md);
                if (!string.IsNullOrWhiteSpace(img)) return img;
                break; // README found on this branch, no need to check another branch
            }
            catch
            {
                // Ignore network failure gracefully
            }
        }

        return null;
    }

    public static OnlineModInfo ToOnlineModInfo(
        string repoSlug,
        GitHubReleaseInfo? release,
        CuratedGitHubMod? curated = null,
        string? resolvedCoverUrl = null,
        Lc2ModManifest? manifest = null,
        int? stars = null)
    {
        var parts = repoSlug.Split('/', 2);
        var ownerFallback = parts.Length > 0 ? parts[0] : string.Empty;
        var repoFallback = parts.Length > 1 ? parts[1] : repoSlug;
        bool useZh = !LocalizationService.IsEnglish;

        string? manifestName = manifest?.GetDisplayName(useZh);
        string name = !string.IsNullOrWhiteSpace(manifestName)
            ? manifestName!
            : (LocalizationService.IsEnglish && !string.IsNullOrWhiteSpace(curated?.EnglishName)
                ? curated!.EnglishName!
                : curated?.DisplayName
                    ?? (!string.IsNullOrWhiteSpace(release?.ReleaseName) ? release!.ReleaseName.Trim() : repoFallback));

        string author = !string.IsNullOrWhiteSpace(manifest?.Author)
            ? manifest!.Author.Trim()
            : (!string.IsNullOrWhiteSpace(release?.Author)
                ? release!.Author
                : (curated?.Author ?? ownerFallback));

        string? manifestSummary = manifest?.GetDisplaySummary(useZh);
        string summary;
        if (!string.IsNullOrWhiteSpace(manifestSummary))
        {
            summary = manifestSummary!;
        }
        else if (curated != null)
        {
            summary = LocalizationService.IsEnglish && !string.IsNullOrWhiteSpace(curated.EnglishSummary)
                ? curated.EnglishSummary
                : curated.ChineseSummary;
        }
        else if (!string.IsNullOrWhiteSpace(release?.Summary))
        {
            var lines = release!.Summary
                .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim().TrimStart('#', '-', '*', ' '))
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Take(2);
            summary = string.Join(" ", lines);
        }
        else
        {
            summary = LocalizationService.T(
                $"来自 GitHub 仓库 {repoSlug}，支持免登录直接拉取最新 Release。",
                $"GitHub repository {repoSlug} — direct release install without login.");
        }

        // Synthesize lightweight metadata from registry entry if repository has no lc2mod.json yet
        Lc2ModManifest? effectiveManifest = manifest;
        if (effectiveManifest == null && curated != null && (curated.Categories is { Count: > 0 } || curated.CoopSafe.HasValue))
        {
            effectiveManifest = new Lc2ModManifest
            {
                Categories = curated.Categories?.ToList() ?? new List<string>(),
                CoopSafe = curated.CoopSafe
            };
        }

        // Only use genuine mod/project screenshots — NEVER fall back to GitHub identicon avatars
        string coverUrl = !string.IsNullOrWhiteSpace(resolvedCoverUrl)
            ? resolvedCoverUrl!
            : string.Empty;

        return new OnlineModInfo
        {
            GitHubRepo = repoSlug,
            Name = name,
            Author = author,
            Version = release?.TagName ?? (!string.IsNullOrWhiteSpace(manifest?.Version) ? manifest!.Version : string.Empty),
            Summary = summary,
            PictureUrl = coverUrl,
            UpdatedAt = release?.PublishedAt ?? default,
            Downloads = release?.TotalDownloads ?? 0,
            Endorsements = stars ?? 0,
            HasGitHubStars = stars.HasValue,
            ReleaseHtmlUrl = !string.IsNullOrWhiteSpace(release?.HtmlUrl) ? release!.HtmlUrl : GetRepoUrl(repoSlug),
            DirectDownloadUrl = release?.AssetDownloadUrl ?? string.Empty,
            DirectAssetName = release?.AssetName ?? string.Empty,
            Manifest = effectiveManifest
        };
    }

    public static async Task<List<OnlineModInfo>> FetchCatalogAsync(
        IEnumerable<string>? extraRepoSlugs = null,
        string? registryCachePath = null,
        CancellationToken ct = default)
    {
        var (effectiveCurated, _) = await RegistryService.FetchEffectiveRegistryAsync(
            registryCachePath, BuiltInLc2Repos, httpClient: Http, ct: ct);
        CurrentCuratedRepos = effectiveCurated;

        var curatedMap = effectiveCurated.ToDictionary(c => c.RepoSlug, StringComparer.OrdinalIgnoreCase);
        var orderedSlugs = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var c in effectiveCurated)
        {
            if (seen.Add(c.RepoSlug)) orderedSlugs.Add(c.RepoSlug);
        }

        if (extraRepoSlugs != null)
        {
            foreach (var raw in extraRepoSlugs)
            {
                var norm = NormalizeRepoSlug(raw);
                if (!string.IsNullOrEmpty(norm) && seen.Add(norm))
                {
                    orderedSlugs.Add(norm);
                }
            }
        }

        var tasks = orderedSlugs.Select(async slug =>
        {
            curatedMap.TryGetValue(slug, out var curated);
            using var repoCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            repoCts.CancelAfter(TimeSpan.FromSeconds(8));
            var rct = repoCts.Token;

            var releaseTask = Task.Run(async () =>
            {
                try { return await FetchLatestReleaseAsync(slug, rct); }
                catch { return (GitHubReleaseInfo?)null; }
            }, rct);

            var manifestTask = Task.Run(async () =>
            {
                try { return await ModManifestService.TryFetchRemoteGitHubManifestAsync(Http, slug, rct); }
                catch { return ((Lc2ModManifest?)null, string.Empty); }
            }, rct);

            var starsTask = Task.Run(async () =>
            {
                try { return await FetchRepoStarsAsync(slug, rct); }
                catch { return (int?)null; }
            }, rct);

            await Task.WhenAll(releaseTask, manifestTask, starsTask);

            var release = releaseTask.Status == TaskStatus.RanToCompletion ? releaseTask.Result : null;
            var (manifest, manifestBranch) = manifestTask.Status == TaskStatus.RanToCompletion
                ? manifestTask.Result
                : (null, null);
            var resolvedBranch = string.IsNullOrWhiteSpace(manifestBranch) ? "main" : manifestBranch;
            var stars = starsTask.Status == TaskStatus.RanToCompletion ? starsTask.Result : null;

            string? coverUrl = ModManifestService.ResolveCoverUrl(manifest?.Cover, slug, resolvedBranch);
            if (string.IsNullOrWhiteSpace(coverUrl) && (curated == null || !curated.LinkedNexusModId.HasValue))
            {
                try { coverUrl = await ModManifestService.TryResolveRemoteIconUrlAsync(Http, slug, resolvedBranch, rct); }
                catch { }
            }
            if (string.IsNullOrWhiteSpace(coverUrl) && (curated == null || !curated.LinkedNexusModId.HasValue))
            {
                try { coverUrl = await ResolveRepoCoverUrlAsync(slug, release?.Summary, rct); }
                catch { }
            }

            if (release != null || curated != null || manifest != null)
            {
                return ToOnlineModInfo(slug, release, curated, coverUrl, manifest, stars: stars);
            }
            return null;
        }).ToArray();

        var fetched = await Task.WhenAll(tasks);
        return fetched.Where(x => x != null).Select(x => x!).ToList();
    }

    public static int? ParseRepoStarsFromJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("stargazers_count", out var el) &&
                el.ValueKind == JsonValueKind.Number &&
                el.TryGetInt32(out var count))
            {
                return Math.Max(0, count);
            }
        }
        catch { }
        return null;
    }

    public static int? ParseRepoStarsFromHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        var jsonMatch = Regex.Match(html, @"""stargazerCount""\s*:\s*(\d+)", RegexOptions.IgnoreCase);
        if (jsonMatch.Success && int.TryParse(jsonMatch.Groups[1].Value, out var count))
            return Math.Max(0, count);

        var titleMatch = Regex.Match(html, @"id=""repo-stars-counter-star""[^>]*title=""([0-9,]+)""", RegexOptions.IgnoreCase);
        if (titleMatch.Success && int.TryParse(titleMatch.Groups[1].Value.Replace(",", string.Empty), out var titleCount))
            return Math.Max(0, titleCount);

        var ariaMatch = Regex.Match(html, @"aria-label=""([0-9,]+)\s+users?\s+starred", RegexOptions.IgnoreCase);
        if (ariaMatch.Success && int.TryParse(ariaMatch.Groups[1].Value.Replace(",", string.Empty), out var ariaCount))
            return Math.Max(0, ariaCount);

        return null;
    }

    public static async Task<int?> FetchRepoStarsAsync(string repoSlug, CancellationToken ct = default)
    {
        var normalized = NormalizeRepoSlug(repoSlug);
        if (string.IsNullOrWhiteSpace(normalized)) return null;

        try
        {
            using var resp = await Http.GetAsync($"https://api.github.com/repos/{normalized}", ct);
            if (resp.IsSuccessStatusCode)
            {
                var json = await resp.Content.ReadAsStringAsync(ct);
                var parsed = ParseRepoStarsFromJson(json);
                if (parsed.HasValue) return parsed;
            }

            if (resp.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.TooManyRequests ||
                !resp.IsSuccessStatusCode)
            {
                using var htmlResp = await Http.GetAsync($"https://github.com/{normalized}", ct);
                if (htmlResp.IsSuccessStatusCode)
                {
                    var html = await htmlResp.Content.ReadAsStringAsync(ct);
                    return ParseRepoStarsFromHtml(html);
                }
            }
        }
        catch
        {
            // Ignore network failures gracefully
        }

        return null;
    }

    public static async Task<GitHubReleaseInfo?> FetchLatestReleaseAsync(string repoSlug, CancellationToken ct = default)
    {
        var normalized = NormalizeRepoSlug(repoSlug)
            ?? throw new ArgumentException("无效的 GitHub 仓库地址，请输入 owner/repo 或完整 GitHub 链接。", nameof(repoSlug));

        var latestUrl = $"https://api.github.com/repos/{normalized}/releases/latest";
        using var resp = await Http.GetAsync(latestUrl, ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.Forbidden ||
            resp.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
        {
            return await FetchLatestReleaseFromAtomAsync(normalized, ct);
        }

        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            var listUrl = $"https://api.github.com/repos/{normalized}/releases?per_page=1";
            using var listResp = await Http.GetAsync(listUrl, ct);
            if (listResp.StatusCode == System.Net.HttpStatusCode.Forbidden ||
                listResp.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            {
                return await FetchLatestReleaseFromAtomAsync(normalized, ct);
            }
            if (!listResp.IsSuccessStatusCode)
            {
                if (listResp.StatusCode == System.Net.HttpStatusCode.NotFound)
                    throw new InvalidOperationException($"找不到 GitHub 仓库或 Release：{normalized}");
                listResp.EnsureSuccessStatusCode();
            }
            var listJson = await listResp.Content.ReadAsStringAsync(ct);
            return ParseReleaseJson(normalized, listJson);
        }

        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct);
        return ParseReleaseJson(normalized, json);
    }

    private static async Task<GitHubReleaseInfo?> FetchLatestReleaseFromAtomAsync(string normalized, CancellationToken ct)
    {
        var atomUrl = $"https://github.com/{normalized}/releases.atom";
        using var resp = await Http.GetAsync(atomUrl, ct);
        if (!resp.IsSuccessStatusCode) return null;
        var xmlText = await resp.Content.ReadAsStringAsync(ct);
        var info = ParseReleaseAtomXml(normalized, xmlText);
        if (info == null || string.IsNullOrWhiteSpace(info.TagName)) return info;

        try
        {
            var assetsUrl = $"https://github.com/{normalized}/releases/expanded_assets/{Uri.EscapeDataString(info.TagName)}";
            using var assetsResp = await Http.GetAsync(assetsUrl, ct);
            if (assetsResp.IsSuccessStatusCode)
            {
                var html = await assetsResp.Content.ReadAsStringAsync(ct);
                var (assetName, assetUrl) = SelectBestAssetFromExpandedHtml(html);
                if (!string.IsNullOrEmpty(assetUrl))
                {
                    info.AssetName = assetName;
                    info.AssetDownloadUrl = assetUrl;
                }
            }
        }
        catch { }

        return info;
    }

    public static GitHubReleaseInfo? ParseReleaseAtomXml(string repoSlug, string xmlText)
    {
        try
        {
            XNamespace atom = "http://www.w3.org/2005/Atom";
            var doc = XDocument.Parse(xmlText);
            var entry = doc.Root?.Element(atom + "entry");
            if (entry == null) return null;

            var owner = repoSlug.Split('/', 2).FirstOrDefault() ?? string.Empty;
            var htmlUrl = entry.Element(atom + "link")?.Attribute("href")?.Value ?? GetRepoUrl(repoSlug);
            var tag = string.Empty;
            var tagMatch = Regex.Match(htmlUrl, @"/releases/tag/([^?#]+)", RegexOptions.IgnoreCase);
            if (tagMatch.Success) tag = Uri.UnescapeDataString(tagMatch.Groups[1].Value);

            var info = new GitHubReleaseInfo
            {
                RepoSlug = repoSlug,
                TagName = tag,
                ReleaseName = entry.Element(atom + "title")?.Value?.Trim() ?? string.Empty,
                HtmlUrl = htmlUrl,
                Author = owner,
                AvatarUrl = string.Empty
            };

            var updStr = entry.Element(atom + "updated")?.Value;
            if (DateTime.TryParse(updStr, out var dt))
            {
                info.PublishedAt = dt.ToLocalTime();
            }

            return info;
        }
        catch
        {
            return null;
        }
    }

    public static (string AssetName, string AssetUrl) SelectBestAssetFromExpandedHtml(string html)
    {
        var matches = Regex.Matches(html, @"href=""([^""]*/releases/download/[^""]+)""", RegexOptions.IgnoreCase);
        var candidates = new List<(string Name, string Url, int Rank, bool IsSubModule, int Len)>();
        foreach (Match m in matches)
        {
            var href = m.Groups[1].Value;
            var fullUrl = href.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? href
                : "https://github.com" + href;
            var name = Uri.UnescapeDataString(Path.GetFileName(href.Split('?')[0]));
            var ext = Path.GetExtension(name).ToLowerInvariant();
            int rank = Array.IndexOf(AssetPriority, ext);
            if (rank < 0) continue;
            bool isSub = name.Contains("Module", StringComparison.OrdinalIgnoreCase) ||
                         name.Contains("Patch", StringComparison.OrdinalIgnoreCase);
            candidates.Add((name, fullUrl, rank, isSub, name.Length));
        }

        var best = candidates
            .OrderBy(c => c.Rank)
            .ThenBy(c => c.IsSubModule)
            .ThenBy(c => c.Len)
            .FirstOrDefault();

        return string.IsNullOrEmpty(best.Url) ? (string.Empty, string.Empty) : (best.Name, best.Url);
    }

    public static GitHubReleaseInfo? ParseReleaseJson(string repoSlug, string json)
    {
        using var doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.ValueKind == JsonValueKind.Array)
        {
            if (root.GetArrayLength() == 0) return null;
            root = root[0];
        }

        if (root.ValueKind != JsonValueKind.Object) return null;

        var ownerFallback = repoSlug.Split('/', 2).FirstOrDefault() ?? string.Empty;
        string author = ownerFallback;
        if (root.TryGetProperty("author", out var authorEl) && authorEl.ValueKind == JsonValueKind.Object)
        {
            var login = GetString(authorEl, "login");
            if (!string.IsNullOrWhiteSpace(login)) author = login;
        }

        var info = new GitHubReleaseInfo
        {
            RepoSlug = repoSlug,
            TagName = GetString(root, "tag_name"),
            ReleaseName = GetString(root, "name"),
            Summary = GetString(root, "body"),
            HtmlUrl = GetString(root, "html_url"),
            Author = author,
            AvatarUrl = string.Empty
        };

        var pubStr = GetString(root, "published_at");
        if (DateTime.TryParse(pubStr, out var dt))
        {
            info.PublishedAt = dt.ToLocalTime();
        }

        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            int totalDownloads = 0;
            var candidates = new List<(string Name, string Url, long Size, int Rank, int Downloads)>();
            foreach (var asset in assets.EnumerateArray())
            {
                int dlCount = 0;
                if (asset.TryGetProperty("download_count", out var dlEl) && dlEl.ValueKind == JsonValueKind.Number)
                    dlEl.TryGetInt32(out dlCount);
                totalDownloads += dlCount;

                var name = GetString(asset, "name");
                var dlUrl = GetString(asset, "browser_download_url");
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dlUrl)) continue;

                var ext = Path.GetExtension(name).ToLowerInvariant();
                int rank = Array.IndexOf(AssetPriority, ext);
                if (rank < 0) continue;

                long size = 0;
                if (asset.TryGetProperty("size", out var sizeEl) && sizeEl.ValueKind == JsonValueKind.Number)
                    sizeEl.TryGetInt64(out size);

                candidates.Add((name, dlUrl, size, rank, dlCount));
            }

            info.TotalDownloads = totalDownloads;
            var best = candidates
                .OrderBy(c => c.Rank)
                .ThenByDescending(c => c.Downloads)
                .FirstOrDefault();
            if (!string.IsNullOrEmpty(best.Url))
            {
                info.AssetName = best.Name;
                info.AssetDownloadUrl = best.Url;
                info.AssetSize = best.Size;
            }
        }

        return info;
    }

    /// <summary>Downloads and caches a real mod screenshot/cover (never fetches GitHub user identicons).</summary>
    public static async Task<string?> GetOrDownloadCoverAsync(
        string? imageUrl,
        string repoSlug,
        string cacheDir,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(imageUrl) || string.IsNullOrWhiteSpace(repoSlug)) return null;
        if (imageUrl.Contains("avatars.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(imageUrl, @"^https?://github\.com/[^/]+\.png", RegexOptions.IgnoreCase))
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(cacheDir);
            var safeName = Regex.Replace(repoSlug, @"[^A-Za-z0-9_.-]+", "_");
            var cachePath = Path.Combine(cacheDir, $"ghcov_{safeName}.img");
            if (File.Exists(cachePath) && new FileInfo(cachePath).Length > 0)
            {
                return cachePath;
            }

            var bytes = await Http.GetByteArrayAsync(imageUrl, ct);
            if (bytes.Length == 0) return null;
            await File.WriteAllBytesAsync(cachePath, bytes, ct);
            return cachePath;
        }
        catch
        {
            return null;
        }
    }

    private static string GetString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var val) && val.ValueKind == JsonValueKind.String
            ? val.GetString() ?? string.Empty
            : string.Empty;
}
