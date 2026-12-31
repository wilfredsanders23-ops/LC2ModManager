using System.Text;
using System.Text.Json;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly AppPaths _paths;
    private readonly bool _readOnly;

    public SettingsService(AppPaths paths, bool readOnly = false)
    {
        _paths = paths;
        _readOnly = readOnly;
    }

    public AppSettings Load()
    {
        _paths.EnsureBaseDirectories();
        AppSettings settings;
        if (!File.Exists(_paths.SettingsFile))
        {
            settings = new AppSettings();
        }
        else
        {
            try
            {
                var json = File.ReadAllText(_paths.SettingsFile, Encoding.UTF8);
                settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
            catch
            {
                settings = new AppSettings();
            }
        }

        EnsureDefaultPreset(settings);
        return settings;
    }

    public void Save(AppSettings settings)
    {
        if (_readOnly) return;
        _paths.EnsureBaseDirectories();
        EnsureDefaultPreset(settings);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(_paths.SettingsFile, json, new UTF8Encoding(false));
    }

    public static void EnsureDefaultPreset(AppSettings settings)
    {
        if (settings.Presets.Count == 0)
        {
            var preset = new ModPreset { Name = "默认方案" };
            settings.Presets.Add(preset);
            settings.ActivePresetId = preset.Id;
        }
        else if (string.IsNullOrEmpty(settings.ActivePresetId) ||
                 settings.Presets.All(p => p.Id != settings.ActivePresetId))
        {
            settings.ActivePresetId = settings.Presets[0].Id;
        }
    }
}
