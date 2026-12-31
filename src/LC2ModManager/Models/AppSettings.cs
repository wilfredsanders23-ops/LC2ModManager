namespace LC2ModManager.Models;

public sealed class AppSettings
{
    public string GameDirectory { get; set; } = string.Empty;
    public bool LaunchViaSteam { get; set; } = true;
    public string SteamAppId { get; set; } = "2445690";
    public bool DisableWinHttpOnVanilla { get; set; } = false;
    public string? ActivePresetId { get; set; }
    public List<ModPreset> Presets { get; set; } = new();

    // v2.0+: Online store, Downloads watcher & Nexus Mods API
    public string UiLanguage { get; set; } = "zh-CN";
    public bool UseBuiltInBrowser { get; set; } = true;
    public bool TranslateDescriptions { get; set; } = true;
    public int AutoCheckIntervalMinutes { get; set; } = 30;
    public string InstalledBepInExVersion { get; set; } = string.Empty;
    public bool AutoLinkManualPlugins { get; set; } = true;
    public bool WatchDownloadsFolder { get; set; } = true;
    public bool EnableModCache { get; set; } = true;
    public string DownloadsFolderPath { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    public string NexusApiKey { get; set; } = string.Empty;
    public bool NexusAccountIsPremium { get; set; } = false;
    public string NexusUserName { get; set; } = string.Empty;
    public List<InstalledModRecord> InstalledMods { get; set; } = new();
    public List<string> CustomGitHubRepos { get; set; } = new();
}
