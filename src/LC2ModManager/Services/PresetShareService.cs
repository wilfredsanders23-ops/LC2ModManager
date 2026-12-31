using System.IO.Compression;
using System.Text;
using System.Text.Json;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public static class PresetShareService
{
    private const string SharePrefix = "LC2P:";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static PresetExportPayload BuildPayload(ModPreset preset, AppSettings settings, string gameDir)
    {
        var enabledKeys = new HashSet<string>(preset.EnabledPluginKeys, StringComparer.OrdinalIgnoreCase);
        var mods = new List<PresetExportModItem>();
        var coveredKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rec in settings.InstalledMods)
        {
            if (!rec.PluginKeys.Any(k => enabledKeys.Contains(k))) continue;
            mods.Add(new PresetExportModItem
            {
                RelativeKeys = new List<string>(rec.PluginKeys),
                Name = rec.Name,
                Version = rec.Version,
                NexusModId = rec.NexusModId,
                NexusFileId = rec.NexusFileId,
                GitHubRepo = string.IsNullOrWhiteSpace(rec.GitHubRepo) ? null : rec.GitHubRepo
            });
            foreach (var k in rec.PluginKeys) coveredKeys.Add(k);
        }

        // Include any manually dropped plugins not in InstalledMods
        var plugins = PluginManagerService.ScanPlugins(gameDir);
        foreach (var key in preset.EnabledPluginKeys)
        {
            if (coveredKeys.Contains(key)) continue;
            var p = plugins.FirstOrDefault(x => x.RelativeKey.Equals(key, StringComparison.OrdinalIgnoreCase));
            mods.Add(new PresetExportModItem
            {
                RelativeKeys = new List<string> { key },
                Name = p?.DisplayName ?? Path.GetFileNameWithoutExtension(key),
                Version = p?.Version ?? "1.0.0"
            });
        }

        return new PresetExportPayload
        {
            SchemaVersion = 1,
            PresetName = preset.Name,
            ExportedAt = DateTime.UtcNow,
            Mods = mods
        };
    }

    public static string ExportToJson(ModPreset preset, AppSettings settings, string gameDir)
    {
        var payload = BuildPayload(preset, settings, gameDir);
        return JsonSerializer.Serialize(payload, JsonOptions);
    }

    public static string ExportToShareCode(ModPreset preset, AppSettings settings, string gameDir)
    {
        var json = ExportToJson(preset, settings, gameDir);
        var raw = Encoding.UTF8.GetBytes(json);
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            gz.Write(raw, 0, raw.Length);
        }
        return SharePrefix + Convert.ToBase64String(ms.ToArray());
    }

    public static PresetExportPayload ParseExportOrShareCode(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException("导入内容为空。");
        }

        var trimmed = text.Trim();
        string json;
        if (trimmed.StartsWith(SharePrefix, StringComparison.Ordinal))
        {
            var b64 = trimmed[SharePrefix.Length..];
            var compressed = Convert.FromBase64String(b64);
            using var input = new MemoryStream(compressed);
            using var gz = new GZipStream(input, CompressionMode.Decompress);
            using var reader = new StreamReader(gz, Encoding.UTF8);
            json = reader.ReadToEnd();
        }
        else
        {
            json = trimmed;
        }

        var payload = JsonSerializer.Deserialize<PresetExportPayload>(json, JsonOptions);
        if (payload == null || payload.Mods == null)
        {
            throw new InvalidOperationException("无法解析方案文件或分享码。");
        }
        return payload;
    }

    public static (ModPreset CreatedPreset, List<PresetExportModItem> MissingMods) ImportPayload(
        PresetExportPayload payload,
        AppSettings settings,
        string gameDir)
    {
        var localPlugins = PluginManagerService.ScanPlugins(gameDir);
        var localKeySet = new HashSet<string>(localPlugins.Select(p => p.RelativeKey), StringComparer.OrdinalIgnoreCase);

        var enabledKeys = new List<string>();
        var missing = new List<PresetExportModItem>();

        foreach (var item in payload.Mods)
        {
            var matched = item.RelativeKeys.Where(k => localKeySet.Contains(k)).ToList();
            if (matched.Count > 0)
            {
                enabledKeys.AddRange(matched);
            }
            else if (item.NexusModId.HasValue)
            {
                var tracked = settings.InstalledMods.FirstOrDefault(r => r.NexusModId == item.NexusModId.Value);
                if (tracked != null && tracked.PluginKeys.Any(k => localKeySet.Contains(k)))
                {
                    enabledKeys.AddRange(tracked.PluginKeys.Where(k => localKeySet.Contains(k)));
                }
                else
                {
                    missing.Add(item);
                }
            }
            else if (!string.IsNullOrWhiteSpace(item.GitHubRepo))
            {
                var tracked = settings.InstalledMods.FirstOrDefault(r =>
                    !string.IsNullOrWhiteSpace(r.GitHubRepo) &&
                    string.Equals(r.GitHubRepo, item.GitHubRepo, StringComparison.OrdinalIgnoreCase));
                if (tracked != null && tracked.PluginKeys.Any(k => localKeySet.Contains(k)))
                {
                    enabledKeys.AddRange(tracked.PluginKeys.Where(k => localKeySet.Contains(k)));
                }
                else
                {
                    missing.Add(item);
                }
            }
            else
            {
                missing.Add(item);
            }
        }

        var preset = new ModPreset
        {
            Name = string.IsNullOrWhiteSpace(payload.PresetName) ? "导入的方案" : $"{payload.PresetName} (导入)",
            EnabledPluginKeys = enabledKeys.Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        };

        settings.Presets.Add(preset);
        settings.ActivePresetId = preset.Id;
        return (preset, missing);
    }
}
