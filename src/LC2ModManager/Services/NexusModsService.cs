using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public sealed class NexusModsService
{
    public const string GameDomain = "lostcastle2";
    public const int GameId = 6805;
    public const string GraphQlUrl = "https://api.nexusmods.com/v2/graphql";
    public const string ApiKeyPageUrl = "https://www.nexusmods.com/users/myaccount?tab=api";

    private static readonly Regex NexusFileNameModIdRegex = new(
        @"^.+?-(\d+)-.+?\.(zip|7z|rar|dll)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AppInfo.UserAgent);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Application-Name", AppInfo.ApplicationName);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Application-Version", AppInfo.Version);
        return client;
    }

    public static async Task<List<OnlineModInfo>> FetchCatalogAsync(CancellationToken ct = default)
    {
        const string query = """
            {
              mods(filter: { gameDomainName: [{ value: "lostcastle2", op: EQUALS }] }, count: 100) {
                totalCount
                nodes {
                  modId
                  name
                  summary
                  author
                  version
                  pictureUrl
                  updatedAt
                  downloads
                  endorsements
                }
              }
            }
            """;

        var payload = JsonSerializer.Serialize(new { query });
        using var req = new HttpRequestMessage(HttpMethod.Post, GraphQlUrl)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };

        using var resp = await Http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct);
        return ParseCatalogJson(json);
    }

    public static List<OnlineModInfo> ParseCatalogJson(string json)
    {
        var list = new List<OnlineModInfo>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("mods", out var mods) ||
            !mods.TryGetProperty("nodes", out var nodes) ||
            nodes.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var node in nodes.EnumerateArray())
        {
            var info = new OnlineModInfo
            {
                ModId = GetInt(node, "modId"),
                Name = GetString(node, "name"),
                Summary = GetString(node, "summary"),
                Author = GetString(node, "author"),
                Version = GetString(node, "version"),
                PictureUrl = GetString(node, "pictureUrl"),
                Downloads = GetInt(node, "downloads"),
                Endorsements = GetInt(node, "endorsements")
            };

            var updatedStr = GetString(node, "updatedAt");
            if (DateTime.TryParse(updatedStr, out var dt))
            {
                info.UpdatedAt = dt.ToLocalTime();
            }

            if (info.ModId > 0)
            {
                list.Add(info);
            }
        }

        return list;
    }

    public static async Task<List<OnlineModFile>> FetchModFilesAsync(int modId, CancellationToken ct = default)
    {
        var query = $"{{ modFiles(modId: {modId}, gameId: {GameId}) {{ fileId name version category categoryId sizeInBytes date description }} }}";
        var payload = JsonSerializer.Serialize(new { query });
        using var req = new HttpRequestMessage(HttpMethod.Post, GraphQlUrl)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };

        using var resp = await Http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct);
        return ParseModFilesJson(json);
    }

    public static List<OnlineModFile> ParseModFilesJson(string json)
    {
        var list = new List<OnlineModFile>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("modFiles", out var files) ||
            files.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var node in files.EnumerateArray())
        {
            long size = 0;
            if (node.TryGetProperty("sizeInBytes", out var sizeEl))
            {
                if (sizeEl.ValueKind == JsonValueKind.Number) sizeEl.TryGetInt64(out size);
                else if (sizeEl.ValueKind == JsonValueKind.String) long.TryParse(sizeEl.GetString(), out size);
            }

            long date = 0;
            if (node.TryGetProperty("date", out var dateEl))
            {
                if (dateEl.ValueKind == JsonValueKind.Number) dateEl.TryGetInt64(out date);
                else if (dateEl.ValueKind == JsonValueKind.String) long.TryParse(dateEl.GetString(), out date);
            }

            list.Add(new OnlineModFile
            {
                FileId = GetInt(node, "fileId"),
                Name = GetString(node, "name"),
                Version = GetString(node, "version"),
                Category = GetString(node, "category"),
                CategoryId = GetInt(node, "categoryId"),
                SizeInBytes = size,
                Date = date,
                Description = GetString(node, "description")
            });
        }

        return list;
    }

    public static OnlineModFile? SelectLatestMainFile(List<OnlineModFile> files)
    {
        if (files.Count == 0) return null;

        var mains = files
            .Where(f => f.Category.Equals("MAIN", StringComparison.OrdinalIgnoreCase) || f.CategoryId == 1)
            .OrderByDescending(f => f.Date)
            .FirstOrDefault();
        if (mains != null) return mains;

        var nonOld = files
            .Where(f => !f.Category.Equals("OLD_VERSION", StringComparison.OrdinalIgnoreCase) &&
                        !f.Category.Equals("ARCHIVED", StringComparison.OrdinalIgnoreCase) &&
                        f.CategoryId != 4 && f.CategoryId != 7)
            .OrderByDescending(f => f.Date)
            .FirstOrDefault();
        if (nonOld != null) return nonOld;

        return files.OrderByDescending(f => f.Date).First();
    }

    public static async Task<(bool Valid, string UserName, bool IsPremium, string Message)> ValidateApiKeyAsync(
        string apiKey,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return (false, string.Empty, false, "API Key 不能为空");
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.nexusmods.com/v1/users/validate.json");
            req.Headers.TryAddWithoutValidation("apikey", apiKey.Trim());
            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
            {
                return (false, string.Empty, false, $"验证失败 (HTTP {(int)resp.StatusCode})，请检查 API Key 是否正确。");
            }

            using var doc = JsonDocument.Parse(body);
            var name = GetString(doc.RootElement, "name");
            bool isPremium = doc.RootElement.TryGetProperty("is_premium", out var premEl) && premEl.ValueKind == JsonValueKind.True;
            var msg = isPremium
                ? $"已验证：{name}（Premium 会员，支持软件内直链下载）"
                : $"已验证：{name}（免费账号，支持 nxm:// 与下载监听自动安装）";
            return (true, name, isPremium, msg);
        }
        catch (Exception ex)
        {
            return (false, string.Empty, false, $"网络请求失败：{ex.Message}");
        }
    }

    public static async Task<string> GetDownloadLinkAsync(
        string apiKey,
        int modId,
        int fileId,
        string? key = null,
        long? expires = null,
        CancellationToken ct = default)
    {
        var url = $"https://api.nexusmods.com/v1/games/{GameDomain}/mods/{modId}/files/{fileId}/download_link.json";
        if (!string.IsNullOrWhiteSpace(key) && expires.HasValue)
        {
            url += $"?key={Uri.EscapeDataString(key)}&expires={expires.Value}";
        }

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("apikey", apiKey.Trim());
        using var resp = await Http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
        {
            if ((int)resp.StatusCode == 403)
            {
                throw new InvalidOperationException("Nexus Mods 免费账号无法直接通过 API 获取下载直链（403）。请通过浏览器下载或使用 nxm:// 链接。");
            }
            throw new InvalidOperationException($"获取下载链接失败 (HTTP {(int)resp.StatusCode})：{body}");
        }

        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0)
        {
            var uri = GetString(doc.RootElement[0], "URI");
            if (!string.IsNullOrWhiteSpace(uri)) return uri;
        }

        throw new InvalidOperationException("Nexus Mods 返回的下载链接列表为空。");
    }

    public static async Task DownloadFileAsync(
        string url,
        string destPath,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();

        var totalBytes = resp.Content.Headers.ContentLength;
        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await using var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

        var buffer = new byte[81920];
        long readTotal = 0;
        int read;
        while ((read = await src.ReadAsync(buffer, ct)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, read), ct);
            readTotal += read;
            if (totalBytes.HasValue && totalBytes.Value > 0)
            {
                progress?.Report(Math.Clamp(readTotal * 100.0 / totalBytes.Value, 0, 100));
            }
        }

        progress?.Report(100);
    }

    public static string GetModPageUrl(int modId) =>
        $"https://www.nexusmods.com/{GameDomain}/mods/{modId}";

    public static string GetFileDownloadPageUrl(int modId, int? fileId, bool useNmm)
    {
        var sb = new StringBuilder($"https://www.nexusmods.com/{GameDomain}/mods/{modId}?tab=files");
        if (fileId.HasValue && fileId.Value > 0)
        {
            sb.Append($"&file_id={fileId.Value}");
        }
        if (useNmm)
        {
            sb.Append("&nmm=1");
        }
        return sb.ToString();
    }

    public static bool IsNewerVersion(string? installedVersion, string? onlineVersion)
    {
        var inst = NormalizeVersionString(installedVersion);
        var online = NormalizeVersionString(onlineVersion);

        if (string.IsNullOrEmpty(online)) return false;
        if (string.IsNullOrEmpty(inst)) return true;
        if (string.Equals(inst, online, StringComparison.OrdinalIgnoreCase)) return false;

        if (TryParseNumericParts(inst, out var instParts) && TryParseNumericParts(online, out var onlineParts))
        {
            int max = Math.Max(instParts.Length, onlineParts.Length);
            for (int i = 0; i < max; i++)
            {
                int a = i < instParts.Length ? instParts[i] : 0;
                int b = i < onlineParts.Length ? onlineParts[i] : 0;
                if (b != a) return b > a;
            }
            return false;
        }

        return !string.Equals(inst, online, StringComparison.OrdinalIgnoreCase);
    }

    public static int? TryExtractModIdFromNexusFilename(string fileName)
    {
        var match = NexusFileNameModIdRegex.Match(fileName);
        if (match.Success && int.TryParse(match.Groups[1].Value, out int modId) && modId > 0)
        {
            return modId;
        }
        return null;
    }

    public static async Task<string?> GetOrDownloadThumbnailAsync(
        string? pictureUrl,
        int modId,
        string thumbsDir,
        CancellationToken ct = default)
    {
        if (modId <= 0) return null;
        Directory.CreateDirectory(thumbsDir);
        var localPath = Path.Combine(thumbsDir, $"{modId}.img");
        if (File.Exists(localPath) && new FileInfo(localPath).Length > 0)
        {
            return localPath;
        }

        if (string.IsNullOrWhiteSpace(pictureUrl)) return null;
        try
        {
            var bytes = await Http.GetByteArrayAsync(pictureUrl, ct);
            if (bytes.Length == 0) return null;
            await File.WriteAllBytesAsync(localPath, bytes, ct);
            return localPath;
        }
        catch
        {
            return null;
        }
    }

    private static string NormalizeVersionString(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return string.Empty;
        var s = v.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        return s.Trim();
    }

    private static bool TryParseNumericParts(string version, out int[] parts)
    {
        var tokens = version.Split(new[] { '.', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        var list = new List<int>();
        foreach (var tok in tokens)
        {
            if (int.TryParse(tok, out int n))
            {
                list.Add(n);
            }
            else
            {
                parts = Array.Empty<int>();
                return false;
            }
        }
        parts = list.ToArray();
        return parts.Length > 0;
    }

    private static string GetString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var val) && val.ValueKind == JsonValueKind.String
            ? val.GetString() ?? string.Empty
            : string.Empty;

    private static int GetInt(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var val)) return 0;
        if (val.ValueKind == JsonValueKind.Number && val.TryGetInt32(out int n)) return n;
        if (val.ValueKind == JsonValueKind.String && int.TryParse(val.GetString(), out int s)) return s;
        return 0;
    }
}
