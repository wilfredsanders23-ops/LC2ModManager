namespace LC2ModManager.Services;

public sealed class AppPaths
{
    public string RootDir { get; }
    public string SettingsFile { get; }
    public string ThumbsCacheDir { get; }
    public string TranslationsCacheFile { get; }
    public string WebView2DataDir { get; }
    public string ModCacheDir { get; }
    public string RegistryCachePath { get; }
    public string SaveBackupsDir { get; }

    public AppPaths(string? rootDirOverride = null)
    {
        RootDir = string.IsNullOrWhiteSpace(rootDirOverride)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LC2ModManager")
            : Path.GetFullPath(rootDirOverride);

        SettingsFile = Path.Combine(RootDir, "state.json");
        ThumbsCacheDir = Path.Combine(RootDir, "thumbs");
        TranslationsCacheFile = Path.Combine(RootDir, "translations.json");
        WebView2DataDir = Path.Combine(RootDir, "webview2_profile");
        ModCacheDir = Path.Combine(RootDir, "mod_cache");
        RegistryCachePath = Path.Combine(RootDir, "registry_cache.json");
        SaveBackupsDir = Path.Combine(RootDir, "save_backups");
    }

    public void EnsureBaseDirectories()
    {
        Directory.CreateDirectory(RootDir);
        Directory.CreateDirectory(ThumbsCacheDir);
        Directory.CreateDirectory(ModCacheDir);
        Directory.CreateDirectory(SaveBackupsDir);
    }
}
