using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LC2ModManager.Services;

public sealed class ModTranslationService
{
    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AppInfo.UserAgent);
        return client;
    }

    private static readonly Dictionary<int, string> BuiltInSummaries = new()
    {
        [30] = "营地黑市地精商店原本只有 1 个武器槽，容易反复花钱刷新。本 Mod 将第一行扩展为 7 格：5 把武器 + 1 个宝藏 + 1 枚刷新币，其余保持原版；按武器技能键可锁定商品。",
        [29] = "海克斯炼体配套游戏工具箱。",
        [28] = "受《英雄联盟》海克斯大乱斗启发的大型肉鸽玩法扩展：包含 125 种海克斯强化、137 种炼体奖励池与 80 种独特角色体质，大幅重塑每局构筑体验。",
        [27] = "为角色加入本地经验与升级系统：按 L 键打开加点面板，可自由分配攻击、防御、生命、吸血、攻速与移速。支持中英文，适用于单人模式（BepInEx 6）。",
        [24] = "《王国之心》主题外观与武器材质替换包（含索拉、凯丽、利库、米奇、唐老鸭、高飞等角色与武器，需配合 Special K 材质注入）。",
        [23] = "一站式局内多功能工具箱：按 F10 打开 6 大面板（材料、道具、灵魂石、配装、武器附魔、内置指南）；按 F9 打开快捷材料条。",
        [20] = "泰语完整汉化包（覆盖 10,000+ 条文本，自带旧版 BepInEx 与泰文字体注入，中文玩家无需安装）。",
        [15] = "修复双人联机房间 Bug：解决第 2 名玩家加入时重复发送加入请求导致被系统误判满员踢出的问题。",
        [9] = "西班牙语翻译包（适配游戏版本 1.0.0.20_1，中文玩家无需安装）。",
        [7] = "自定义所有被动（道具）技能的冷却时间倍率，通过单一配置项统一调整。",
        [6] = "巴西葡萄牙语翻译包（中文玩家无需安装）。",
        [5] = "BepInEx 6 插件，提供简洁的局内 GUI 面板用于直接生成灵魂石。",
        [4] = "意大利语翻译包（中文玩家无需安装）。",
        [3] = "西班牙语翻译包（抢先体验版，中文玩家无需安装）。",
        [2] = "武器无限弹药 Mod。",
        [1] = "巴西葡萄牙语翻译包（抢先体验版，中文玩家无需安装）。"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _cacheFilePath;
    private readonly object _lock = new();
    private Dictionary<string, string> _cache = new(StringComparer.Ordinal);

    public ModTranslationService(string cacheFilePath)
    {
        _cacheFilePath = cacheFilePath;
        LoadCache();
    }

    public static bool IsMostlyChinese(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return true;

        int cjk = 0;
        int nonWs = 0;
        foreach (char ch in text)
        {
            if (char.IsWhiteSpace(ch)) continue;
            nonWs++;
            if (ch >= '\u4E00' && ch <= '\u9FFF') cjk++;
        }

        if (nonWs == 0) return true;
        return cjk >= 4 && (double)cjk / nonWs >= 0.12;
    }

    private static (int CjkCount, int AsciiLetters) CountScriptChars(string text)
    {
        int cjk = 0;
        int ascii = 0;
        foreach (char ch in text)
        {
            if (ch >= '\u4E00' && ch <= '\u9FFF') cjk++;
            else if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z')) ascii++;
        }
        return (cjk, ascii);
    }

    /// <summary>Splits bilingual "中文。 English..." or "English. 中文..." summaries to show only the active language.</summary>
    public static string ExtractSingleLanguageSummary(string? summary, bool preferChinese)
    {
        if (string.IsNullOrWhiteSpace(summary)) return string.Empty;
        var text = summary.Trim();

        // Case 1: Chinese segment followed by English-only tail (e.g. "支持中英文。 Configure DPS, LootLens...")
        var zhThenEn = System.Text.RegularExpressions.Regex.Match(
            text,
            @"^(.+?[。！？\n])\s+([A-Za-z][^\u4E00-\u9FFF]*)$",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        if (zhThenEn.Success)
        {
            var first = zhThenEn.Groups[1].Value.Trim();
            var second = zhThenEn.Groups[2].Value.Trim();
            var (cjk1, _) = CountScriptChars(first);
            var (cjk2, asc2) = CountScriptChars(second);
            if (cjk1 >= 8 && cjk2 == 0 && asc2 >= 25)
            {
                return preferChinese ? first : second;
            }
        }

        // Case 2: English-only segment followed by Chinese tail
        var enThenZh = System.Text.RegularExpressions.Regex.Match(
            text,
            @"^([^\u4E00-\u9FFF]+?[.!?\n])\s+(.+)$",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        if (enThenZh.Success)
        {
            var first = enThenZh.Groups[1].Value.Trim();
            var second = enThenZh.Groups[2].Value.Trim();
            var (cjk1, asc1) = CountScriptChars(first);
            var (cjk2, _) = CountScriptChars(second);
            if (cjk1 == 0 && asc1 >= 25 && cjk2 >= 8)
            {
                return preferChinese ? second : first;
            }
        }

        return text;
    }

    public string GetDisplaySummary(int? modId, string? originalSummary, bool translateEnabled)
    {
        var orig = originalSummary ?? string.Empty;
        if (!translateEnabled || string.IsNullOrWhiteSpace(orig))
        {
            return orig;
        }

        if (modId.HasValue && BuiltInSummaries.TryGetValue(modId.Value, out var curated))
        {
            return curated;
        }

        if (IsMostlyChinese(orig))
        {
            return orig;
        }

        var key = BuildCacheKey(modId, orig);
        lock (_lock)
        {
            if (_cache.TryGetValue(key, out var cached) && !string.IsNullOrWhiteSpace(cached))
            {
                return cached;
            }
        }

        return orig;
    }

    public bool NeedsRemoteTranslation(int? modId, string? originalSummary)
    {
        if (string.IsNullOrWhiteSpace(originalSummary)) return false;
        if (modId.HasValue && BuiltInSummaries.ContainsKey(modId.Value)) return false;
        if (IsMostlyChinese(originalSummary)) return false;

        var key = BuildCacheKey(modId, originalSummary);
        lock (_lock)
        {
            return !_cache.ContainsKey(key);
        }
    }

    public void PutCacheEntry(int? modId, string originalSummary, string translatedText)
    {
        if (string.IsNullOrWhiteSpace(originalSummary) || string.IsNullOrWhiteSpace(translatedText)) return;
        var key = BuildCacheKey(modId, originalSummary);
        lock (_lock)
        {
            _cache[key] = translatedText.Trim();
            SaveCacheLocked();
        }
    }

    public async Task<string?> TranslateAndCacheAsync(int? modId, string originalSummary, CancellationToken ct = default)
    {
        if (!NeedsRemoteTranslation(modId, originalSummary))
        {
            return GetDisplaySummary(modId, originalSummary, translateEnabled: true);
        }

        string? translated = await TryGoogleTranslateAsync(originalSummary, ct)
            ?? await TryMyMemoryTranslateAsync(originalSummary, ct);

        if (!string.IsNullOrWhiteSpace(translated))
        {
            PutCacheEntry(modId, originalSummary, translated);
            return translated;
        }

        return null;
    }

    public static string? ParseGoogleTranslateJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
                return null;

            var segments = doc.RootElement[0];
            if (segments.ValueKind != JsonValueKind.Array) return null;

            var sb = new StringBuilder();
            foreach (var seg in segments.EnumerateArray())
            {
                if (seg.ValueKind == JsonValueKind.Array &&
                    seg.GetArrayLength() > 0 &&
                    seg[0].ValueKind == JsonValueKind.String)
                {
                    sb.Append(seg[0].GetString());
                }
            }

            var result = sb.ToString().Trim();
            return string.IsNullOrWhiteSpace(result) ? null : result;
        }
        catch
        {
            return null;
        }
    }

    public static string? ParseMyMemoryJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("responseData", out var respData) &&
                respData.TryGetProperty("translatedText", out var textEl) &&
                textEl.ValueKind == JsonValueKind.String)
            {
                var result = textEl.GetString()?.Trim();
                return string.IsNullOrWhiteSpace(result) ? null : result;
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static async Task<string?> TryGoogleTranslateAsync(string text, CancellationToken ct)
    {
        try
        {
            var url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=zh-CN&dt=t&q={Uri.EscapeDataString(text)}";
            var json = await Http.GetStringAsync(url, ct);
            return ParseGoogleTranslateJson(json);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<string?> TryMyMemoryTranslateAsync(string text, CancellationToken ct)
    {
        try
        {
            var url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(text)}&langpair=en|zh-CN";
            var json = await Http.GetStringAsync(url, ct);
            return ParseMyMemoryJson(json);
        }
        catch
        {
            return null;
        }
    }

    private static string BuildCacheKey(int? modId, string originalSummary)
    {
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(originalSummary.Trim()));
        var hashHex = Convert.ToHexString(hashBytes)[..12];
        return modId.HasValue ? $"{modId.Value}:{hashHex}" : $"txt:{hashHex}";
    }

    private void LoadCache()
    {
        lock (_lock)
        {
            try
            {
                if (!File.Exists(_cacheFilePath)) return;
                var json = File.ReadAllText(_cacheFilePath, Encoding.UTF8);
                var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                if (loaded != null)
                {
                    _cache = new Dictionary<string, string>(loaded, StringComparer.Ordinal);
                }
            }
            catch
            {
                _cache = new Dictionary<string, string>(StringComparer.Ordinal);
            }
        }
    }

    private void SaveCacheLocked()
    {
        try
        {
            var dir = Path.GetDirectoryName(_cacheFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(_cache, JsonOptions);
            File.WriteAllText(_cacheFilePath, json, new UTF8Encoding(false));
        }
        catch
        {
            // Non-fatal cache write failure
        }
    }
}
