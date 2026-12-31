using System.Diagnostics;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public static class ModAutoMatcherService
{
    // Known DLL filename stems whose names differ slightly from Nexus Mods titles
    private static readonly Dictionary<string, int> KnownDllStemToModId = new(StringComparer.OrdinalIgnoreCase)
    {
        ["lc2modsettings"] = 32,
        ["lc2lootlens"] = 31,
        ["lootlens"] = 31,
        ["lc2dps"] = 33,
        ["lc2dpsmeter"] = 33,
        ["betterblackmarketshop"] = 30,
        ["blackmarketshop"] = 30,
        ["lc2blackmarket"] = 30,
        ["hexbody"] = 28,
        ["hextechbodytempering"] = 28,
        ["海克斯锻体"] = 28,
        ["lc2rpg"] = 27,
        ["lostcastle2exp"] = 27,
        ["etherealtoolbox"] = 23,
        ["lc2etherealtoolbox"] = 23,
        ["calchelper"] = 8,
        ["cooldownmultiplier"] = 7,
        ["soulstonespawner"] = 5,
        ["infiniteweaponammo"] = 2
    };

    public static int? TryGetKnownModIdByPlugin(PluginModItem plugin)
    {
        var stem = Path.GetFileNameWithoutExtension(plugin.RelativeKey);
        var rawStemNorm = NormalizeToken(stem, stripPrefix: false);
        if (KnownDllStemToModId.TryGetValue(rawStemNorm, out int mappedId)) return mappedId;

        var folderTop = plugin.FolderGroup.Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        if (!string.IsNullOrEmpty(folderTop))
        {
            var folderNorm = NormalizeToken(folderTop, stripPrefix: false);
            if (KnownDllStemToModId.TryGetValue(folderNorm, out mappedId)) return mappedId;
        }

        // Handle versioned filenames such as LC2BlackMarket_v2.4.8(en&zn)
        foreach (var kv in KnownDllStemToModId)
        {
            if (kv.Key.Length >= 5 && rawStemNorm.StartsWith(kv.Key, StringComparison.OrdinalIgnoreCase))
            {
                return kv.Value;
            }
        }

        return null;
    }

    public static OnlineModInfo? TryMatchCatalogMod(PluginModItem plugin, List<OnlineModInfo> catalog)
    {
        if (catalog.Count == 0) return null;

        var stem = Path.GetFileNameWithoutExtension(plugin.RelativeKey);
        var rawStemNorm = NormalizeToken(stem, stripPrefix: false);
        var folderTop = plugin.FolderGroup.Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        var folderNorm = NormalizeToken(folderTop, stripPrefix: false);

        // 1. High-confidence known DLL stem map
        if (KnownDllStemToModId.TryGetValue(rawStemNorm, out int mappedId) ||
            (!string.IsNullOrEmpty(folderNorm) && KnownDllStemToModId.TryGetValue(folderNorm, out mappedId)))
        {
            var found = catalog.FirstOrDefault(m => m.ModId == mappedId);
            if (found != null) return found;
        }

        // 2. Normalized candidate tokens (DLL stem, DisplayName, top-level plugin folder)
        var candidates = new[] { stem, plugin.DisplayName, folderTop }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => NormalizeToken(s, stripPrefix: true))
            .Where(s => s.Length >= 4)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Exact normalized match first
        foreach (var cand in candidates)
        {
            var exact = catalog.FirstOrDefault(m =>
                string.Equals(NormalizeToken(m.Name, stripPrefix: true), cand, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;
        }

        // Conservative containment match only for sufficiently specific tokens (>= 6 chars)
        foreach (var cand in candidates.Where(c => c.Length >= 6))
        {
            var contains = catalog.FirstOrDefault(m =>
            {
                var catNorm = NormalizeToken(m.Name, stripPrefix: true);
                return catNorm.Length >= 6 &&
                       (catNorm.Contains(cand, StringComparison.OrdinalIgnoreCase) ||
                        cand.Contains(catNorm, StringComparison.OrdinalIgnoreCase));
            });
            if (contains != null) return contains;
        }

        return null;
    }

    public static int AutoLinkUnmatchedPlugins(string gameDir, AppSettings settings, List<OnlineModInfo> catalog)
    {
        if (catalog.Count == 0 || !GameLocator.ValidateGameDirectory(gameDir)) return 0;

        var plugins = PluginManagerService.ScanPlugins(gameDir);
        var coveredKeys = new HashSet<string>(
            settings.InstalledMods.SelectMany(r => r.PluginKeys),
            StringComparer.OrdinalIgnoreCase);

        int linkedCount = 0;
        foreach (var plugin in plugins)
        {
            if (coveredKeys.Contains(plugin.RelativeKey)) continue;

            var match = TryMatchCatalogMod(plugin, catalog);
            if (match == null) continue;

            // Skip if another record already tracks this exact Nexus Mod ID
            if (settings.InstalledMods.Any(r => r.NexusModId == match.ModId))
            {
                continue;
            }

            string version = DetermineInstalledVersion(plugin);
            var rec = new InstalledModRecord
            {
                NexusModId = match.ModId,
                Name = match.Name,
                Version = version,
                Author = match.Author,
                Summary = match.Summary,
                PictureUrl = match.PictureUrl,
                NexusUpdatedAt = match.UpdatedAt == default ? null : match.UpdatedAt,
                InstalledAt = File.Exists(plugin.FullPath) ? File.GetLastWriteTimeUtc(plugin.FullPath) : DateTime.UtcNow,
                SourceFileName = Path.GetFileName(plugin.FullPath),
                PluginKeys = new List<string> { plugin.RelativeKey },
                ManagedFiles = new List<string> { $"plugins/{plugin.RelativeKey}" }
            };

            settings.InstalledMods.Add(rec);
            coveredKeys.Add(plugin.RelativeKey);
            linkedCount++;
        }

        return linkedCount;
    }

    public static int? ParseNexusModIdInput(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var trimmed = input.Trim();
        if (int.TryParse(trimmed, out int id) && id > 0) return id;

        var m = System.Text.RegularExpressions.Regex.Match(trimmed, @"/mods/(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (m.Success && int.TryParse(m.Groups[1].Value, out int urlId) && urlId > 0) return urlId;

        return null;
    }

    private static string DetermineInstalledVersion(PluginModItem plugin)
    {
        try
        {
            var vi = FileVersionInfo.GetVersionInfo(plugin.FullPath);
            if (!string.IsNullOrWhiteSpace(vi.FileVersion) && vi.FileVersion != "0.0.0.0")
            {
                return vi.FileVersion.Trim();
            }
        }
        catch { }
        return string.IsNullOrWhiteSpace(plugin.Version) ? "0.0.0" : plugin.Version;
    }

    internal static string NormalizeToken(string raw, bool stripPrefix)
    {
        var chars = raw.Where(char.IsLetterOrDigit).ToArray();
        var s = new string(chars).ToLowerInvariant();
        if (stripPrefix)
        {
            if (s.StartsWith("lostcastle2", StringComparison.Ordinal)) s = s["lostcastle2".Length..];
            else if (s.StartsWith("lc2", StringComparison.Ordinal)) s = s[3..];
        }
        return s;
    }
}
