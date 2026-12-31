using System.IO.Compression;
using System.Text;
using LC2ModManager.Models;
using LC2ModManager.Services;

var rootTemp = Path.Combine(Path.GetTempPath(), "LC2MM_v2Tests_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(rootTemp);

int passed = 0;
try
{
    RunTest("CfgParser parse, modify, preserve comments", () => TestCfgParser(rootTemp));
    RunTest("DoorstopService extract, toggle enabled, winhttp rename safeguard", () => TestDoorstopService(rootTemp));
    RunTest("PluginManagerService tracked install, clean update, uninstall, Zip Slip block", () => TestPluginManagerAndTrackedUpdates(rootTemp));
    RunTest("Nexus, NXM, version comparator & BepInEx HTML parsers", () => TestNexusNxmAndBepInExParsers());
    RunTest("PresetShareService JSON & LC2P share code round-trip", () => TestPresetExportImport(rootTemp));
    RunTest("ModTranslationService detection, curated map, JSON parsers & cache", () => TestModTranslationService(rootTemp));
    RunTest("Auto-update BepInEx build tracking & manual DLL auto-matcher", () => TestAutoUpdateAndMatcher(rootTemp));
    RunTest("GitHubModService slug normalize, release parse & clean updates", () => TestGitHubModService(rootTemp));
    RunTest("LogService level classification & FileShare.ReadWrite", () => TestLogService(rootTemp));
    RunTest("CompatibilityCheckService rules, PE metadata, duplicate DLLs & log attribution", () => TestCompatibilityCheckService(rootTemp));
    RunTest("LocalizationService & CfgTranslationService Chinese/English switching", () => TestLocalizationAndCfgTranslation());
    RunTest("ModCatalogService classification, trending score & dependencies", () => TestModCatalogService(rootTemp));
    RunTest("ModDetailService rich text cleanup & Atom changelog parser", () => TestModDetailService());
    RunTest("ModCacheService store, lookup & stats", () => TestModCacheService(rootTemp));
    RunTest("Friendly config titles & DiagnosticsService report", () => TestFriendlyCfgAndDiagnostics(rootTemp));
    RunTest("GameLocator VDF/ACF parsing & Steam library auto-detection", () => TestGameLocatorSteamDetection(rootTemp));
    RunTest("DiagnosticsService privacy redaction & AppInfo", () => TestPrivacyRedaction());
    RunTest("ModManifestService lc2mod.json parse, overrides & conflict check", () => TestModManifestAndOverrides(rootTemp));
    RunTest("RegistryService remote registry JSON parsing & cache fallback", () => TestRemoteRegistryParsingAndFallback(rootTemp));
    RunTest("Lc2ProtocolService & PresetShareService GitHub share round-trip", () => TestLc2ProtocolAndPresetGitHubShare(rootTemp));
    RunTest("SaveBackupService create, safe restore, pre-restore backup & Zip Slip block", () => TestSaveBackupAndSafeRestore(rootTemp));
    RunTest("Standard Thunderstore manifest.json, icon.png fallback & JSON Schemas", () => TestStandardManifestIconAndSchemas(rootTemp));
    RunTest("SettingsService read-only mode prevents writing state.json", () => TestReadOnlySettingsService(rootTemp));

    Console.WriteLine();
    Console.WriteLine($"ALL TESTS PASSED ({passed}/23)");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"TEST FAILED: {ex}");
    return 1;
}
finally
{
    try
    {
        if (Directory.Exists(rootTemp))
            Directory.Delete(rootTemp, true);
    }
    catch { }
}

void RunTest(string name, Action action)
{
    Console.Write($"[RUN] {name} ... ");
    action();
    passed++;
    Console.WriteLine("PASS");
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException($"Assertion failed: {message}");
}

static string CreateMockGameDir(string tempRoot, string name)
{
    var dir = Path.Combine(tempRoot, name);
    Directory.CreateDirectory(Path.Combine(dir, "LostCastle2_Data"));
    File.WriteAllText(Path.Combine(dir, "LostCastle2.exe"), "ORIGINAL_EXE");
    File.WriteAllText(Path.Combine(dir, "LostCastle2_Data", "data.txt"), "ORIGINAL_DATA");
    return dir;
}

static void TestCfgParser(string tempRoot)
{
    var cfgPath = Path.Combine(tempRoot, "TestMod.cfg");
    var sample = """
        ## Settings file
        [General]
        ## Enable balance
        # Setting type: Boolean
        # Default value: true
        Enabled = true
        # Setting type: Int32
        # Default value: 100
        # Acceptable value range: From 10 to 500
        DamagePercent = 100
        [Display]
        # Setting type: PositionMode
        # Default value: TopRight
        # Acceptable values: TopLeft, TopRight, BottomLeft, BottomRight
        Position = TopRight
        """;
    File.WriteAllText(cfgPath, sample, new UTF8Encoding(false));

    var doc = CfgParser.Parse(cfgPath);
    Assert(doc.Sections.Count == 2, "Expected 2 sections");
    doc.Sections[0].Entries[0].Value = "false";
    doc.Sections[0].Entries[1].Value = "175";
    doc.Sections[1].Entries[0].Value = "BottomLeft";
    CfgParser.Save(doc);

    var saved = File.ReadAllText(cfgPath, Encoding.UTF8);
    Assert(saved.Contains("## Enable balance") && saved.Contains("Enabled = false") && saved.Contains("DamagePercent = 175") && saved.Contains("Position = BottomLeft"), "Cfg save mismatch");
}

static void TestDoorstopService(string tempRoot)
{
    var gameDir = CreateMockGameDir(tempRoot, "MockGame_Doorstop");
    var bepZip = Path.Combine(tempRoot, "BepInEx-Unity.IL2CPP-win-x64.zip");
    using (var zip = ZipFile.Open(bepZip, ZipArchiveMode.Create))
    {
        AddZipText(zip, "BepRoot/winhttp.dll", "WINHTTP");
        AddZipText(zip, "BepRoot/LostCastle2.exe", "MUST_NOT_OVERWRITE");
        AddZipText(zip, "BepRoot/doorstop_config.ini", "[General]\n# keep comment\nenabled = false\n");
        AddZipText(zip, "BepRoot/BepInEx/core/BepInEx.Unity.IL2CPP.dll", "CORE");
    }

    Assert(DoorstopService.IsBepInExZip(bepZip), "Should detect BepInEx 6 zip");
    DoorstopService.ExtractBepInExZipToGameDir(bepZip, gameDir);
    Assert(File.ReadAllText(Path.Combine(gameDir, "LostCastle2.exe")) == "ORIGINAL_EXE", "Exe must stay untouched");
    Assert(DoorstopService.ReadDoorstopEnabled(Path.Combine(gameDir, "doorstop_config.ini")), "enabled should be true");

    DoorstopService.SetModMode(gameDir, false, true);
    Assert(!DoorstopService.ReadDoorstopEnabled(Path.Combine(gameDir, "doorstop_config.ini")), "enabled should be false");
    Assert(File.Exists(Path.Combine(gameDir, "winhttp.dll.disabled")), "winhttp should be renamed");

    DoorstopService.SetModMode(gameDir, true, true);
    Assert(File.Exists(Path.Combine(gameDir, "winhttp.dll")), "winhttp should be restored");
    Assert(DoorstopService.ReadDoorstopEnabled(Path.Combine(gameDir, "doorstop_config.ini")), "enabled should be true again");
}

static void TestPluginManagerAndTrackedUpdates(string tempRoot)
{
    var gameDir = CreateMockGameDir(tempRoot, "MockGame_Tracked");
    var settings = new AppSettings { GameDirectory = gameDir };
    var pluginsDir = PluginManagerService.GetPluginsDir(gameDir);
    var configDir = PluginManagerService.GetConfigDir(gameDir);
    Directory.CreateDirectory(pluginsDir);
    Directory.CreateDirectory(configDir);

    // 1. Install v1.0 of a tracked mod
    var v1Zip = Path.Combine(tempRoot, "MyMod_v1.zip");
    using (var zip = ZipFile.Open(v1Zip, ZipArchiveMode.Create))
    {
        AddZipText(zip, "BepInEx/plugins/MyMod/MyMod.dll", "V1");
        AddZipText(zip, "BepInEx/plugins/MyMod/legacy_helper.dat", "OLD_ASSET");
        AddZipText(zip, "BepInEx/config/MyMod.cfg", "[General]\nScale = 1.0\n");
    }
    var metaV1 = new PendingNexusInstall { ModId = 33, FileId = 145, Name = "LC2-DPS Meter", Version = "0.1.38", Author = "AuthorA" };
    var outV1 = PluginManagerService.ImportPackageWithTracking(v1Zip, gameDir, settings, metaV1);
    Assert(!outV1.IsUpdate && outV1.Record != null && settings.InstalledMods.Count == 1, "Initial tracked install failed");
    Assert(File.Exists(Path.Combine(pluginsDir, "MyMod", "legacy_helper.dat")), "Legacy asset should exist in v1");

    // User edits config & disables mod before updating
    var cfgPath = Path.Combine(configDir, "MyMod.cfg");
    File.WriteAllText(cfgPath, "[General]\nScale = 2.5\n");
    PluginManagerService.SetTrackedModEnabled(outV1.Record!, gameDir, false);
    Assert(File.Exists(Path.Combine(pluginsDir, "MyMod", "MyMod.dll.disabled")), "Should be disabled before update");

    // 2. Update to v2.0 -> old legacy_helper.dat must vanish, user cfg preserved, disabled state preserved!
    var v2Zip = Path.Combine(tempRoot, "MyMod_v2.zip");
    using (var zip = ZipFile.Open(v2Zip, ZipArchiveMode.Create))
    {
        AddZipText(zip, "BepInEx/plugins/MyMod/MyMod.dll", "V2");
        AddZipText(zip, "BepInEx/plugins/MyMod/new_asset.dat", "NEW_ASSET");
        AddZipText(zip, "BepInEx/config/MyMod.cfg", "[General]\nScale = 9.9\n");
    }
    var metaV2 = new PendingNexusInstall { ModId = 33, FileId = 147, Name = "LC2-DPS Meter", Version = "0.1.40", Author = "AuthorA" };
    var outV2 = PluginManagerService.ImportPackageWithTracking(v2Zip, gameDir, settings, metaV2);
    Assert(outV2.IsUpdate && settings.InstalledMods.Count == 1, "Update should reuse existing record");
    Assert(outV2.Record!.Version == "0.1.40" && outV2.Record.NexusFileId == 147, "Version/FileId should update");
    Assert(!File.Exists(Path.Combine(pluginsDir, "MyMod", "legacy_helper.dat")), "Old orphan file MUST be removed on update");
    Assert(File.Exists(Path.Combine(pluginsDir, "MyMod", "new_asset.dat")), "New asset must be installed");
    Assert(File.ReadAllText(cfgPath).Contains("Scale = 2.5"), "User config MUST be preserved across update");
    Assert(File.Exists(Path.Combine(pluginsDir, "MyMod", "MyMod.dll.disabled")), "Disabled state MUST be preserved across update");

    // 3. Uninstall tracked mod -> removes files, preserves user cfg
    PluginManagerService.UninstallTrackedMod(outV2.Record, gameDir, settings);
    Assert(settings.InstalledMods.Count == 0, "Record should be removed");
    Assert(!File.Exists(Path.Combine(pluginsDir, "MyMod", "MyMod.dll.disabled")), "Mod dll should be deleted");
    Assert(!File.Exists(Path.Combine(pluginsDir, "MyMod", "new_asset.dat")), "Asset should be deleted");
    Assert(File.Exists(cfgPath), "User config must remain after uninstall");

    // 4. Zip Slip must throw
    var evilZip = Path.Combine(tempRoot, "evil.zip");
    using (var zip = ZipFile.Open(evilZip, ZipArchiveMode.Create))
        AddZipText(zip, "../../evil.txt", "BAD");
    bool blocked = false;
    try { PluginManagerService.ImportPackageWithTracking(evilZip, gameDir, settings); }
    catch (InvalidOperationException ex) when (ex.Message.Contains("Zip Slip")) { blocked = true; }
    Assert(blocked, "Zip Slip must be blocked");

    // 5. Unsupported extension message mentions zip/rar/7z/dll
    var badTxt = Path.Combine(tempRoot, "notes.txt");
    File.WriteAllText(badTxt, "hi");
    bool badExtThrown = false;
    try { PluginManagerService.ImportPackageWithTracking(badTxt, gameDir, settings); }
    catch (NotSupportedException ex) when (ex.Message.Contains(".rar") && ex.Message.Contains(".7z")) { badExtThrown = true; }
    Assert(badExtThrown, "Unsupported extension error should mention .rar and .7z");
}

static void TestNexusNxmAndBepInExParsers()
{
    var catalogJson = """
        { "data": { "mods": { "totalCount": 1, "nodes": [
          { "modId": 33, "name": "LC2-DPS Meter", "summary": "DPS meter", "author": "baixiaoxiao831",
            "version": "0.1.40", "pictureUrl": "https://example.com/a.png",
            "updatedAt": "2026-12-27T13:42:59Z", "downloads": 42, "endorsements": 5 }
        ] } } }
        """;
    var catalog = NexusModsService.ParseCatalogJson(catalogJson);
    Assert(catalog.Count == 1 && catalog[0].ModId == 33 && catalog[0].Version == "0.1.40" && catalog[0].Downloads == 42, "Catalog parse failed");

    var filesJson = """
        { "data": { "modFiles": [
          { "fileId": 145, "name": "Old", "version": "0.1.38", "category": "OLD_VERSION", "categoryId": 4, "sizeInBytes": "100", "date": 1000, "description": "" },
          { "fileId": 147, "name": "Main", "version": "0.1.40", "category": "MAIN", "categoryId": 1, "sizeInBytes": "200", "date": 2000, "description": "" }
        ] } }
        """;
    var files = NexusModsService.ParseModFilesJson(filesJson);
    var main = NexusModsService.SelectLatestMainFile(files);
    Assert(main != null && main.FileId == 147 && main.SizeInBytes == 200, "Main file selection failed");

    Assert(NexusModsService.IsNewerVersion("0.1.38", "0.1.40"), "0.1.40 > 0.1.38");
    Assert(!NexusModsService.IsNewerVersion("v2.4.8", "2.4.8"), "v2.4.8 == 2.4.8");
    Assert(!NexusModsService.IsNewerVersion("1.2.0", "1.1.9"), "1.1.9 < 1.2.0");
    Assert(NexusModsService.IsNewerVersion("1", "1.1"), "1.1 > 1");

    Assert(NexusModsService.TryExtractModIdFromNexusFilename("LC2 DPS 0.140-33-0-1-40-1798378979.zip") == 33, "Nexus filename modId parse failed");
    Assert(NexusModsService.TryExtractModIdFromNexusFilename("random_file.zip") == null, "Random filename should return null");

    var nxm = NxmProtocolService.ParseNxmUrl("nxm://lostcastle2/mods/33/files/147?key=abc123&expires=1799000000&user_id=999");
    Assert(nxm != null && nxm.GameDomain == "lostcastle2" && nxm.ModId == 33 && nxm.FileId == 147 && nxm.Key == "abc123" && nxm.Expires == 1799000000 && nxm.UserId == "999", "NXM parse failed");

    var html = """<a href="/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip">Download</a>""";
    var rel = BepInExDownloaderService.ParseLatestReleaseFromHtml(html);
    Assert(rel != null && rel.BuildNumber == "794" && rel.VersionLabel == "6.0.0-be.794" && rel.DownloadUrl.StartsWith("https://builds.bepinex.dev/"), "BepInEx HTML parse failed");
}

static void TestPresetExportImport(string tempRoot)
{
    var gameDir = CreateMockGameDir(tempRoot, "MockGame_Share");
    var pluginsDir = PluginManagerService.GetPluginsDir(gameDir);
    Directory.CreateDirectory(pluginsDir);
    File.WriteAllText(Path.Combine(pluginsDir, "LocalMod.dll"), "LOCAL");

    var settings = new AppSettings
    {
        GameDirectory = gameDir,
        InstalledMods = new List<InstalledModRecord>
        {
            new() { Name = "LocalMod", Version = "1.0.0", NexusModId = 31, PluginKeys = new() { "LocalMod.dll" } },
            new() { Name = "MissingMod", Version = "2.0.0", NexusModId = 32, PluginKeys = new() { "MissingMod.dll" } }
        }
    };
    var preset = new ModPreset { Name = "联机方案", EnabledPluginKeys = new() { "LocalMod.dll", "MissingMod.dll" } };

    var code = PresetShareService.ExportToShareCode(preset, settings, gameDir);
    Assert(code.StartsWith("LC2P:"), "Share code should start with LC2P:");

    var parsed = PresetShareService.ParseExportOrShareCode(code);
    Assert(parsed.PresetName == "联机方案" && parsed.Mods.Count == 2, "Share code round-trip mismatch");

    var (imported, missing) = PresetShareService.ImportPayload(parsed, settings, gameDir);
    Assert(imported.EnabledPluginKeys.Contains("LocalMod.dll"), "LocalMod should match");
    Assert(missing.Count == 1 && missing[0].Name == "MissingMod", "MissingMod should be reported");
}

static void TestModTranslationService(string tempRoot)
{
    var cacheFile = Path.Combine(tempRoot, "translations.json");
    var svc = new ModTranslationService(cacheFile);

    Assert(ModTranslationService.IsMostlyChinese("在《失落城堡 2》中统一管理模组选项。"), "Chinese text should be detected");
    Assert(ModTranslationService.IsMostlyChinese("支持中英文，Configure LootLens and DPS in-game."), "Bilingual text with enough Chinese should pass through");
    Assert(!ModTranslationService.IsMostlyChinese("Infinite Weapon Ammo Mod for Lost Castle 2"), "English text must NOT be detected as Chinese");

    var curated = svc.GetDisplaySummary(30, "The camp Goblin Merchant's Black Market...", translateEnabled: true);
    Assert(curated.Contains("地精商店") && curated.Contains("5 把武器"), "Curated built-in summary missing for mod 30");

    var rawOff = svc.GetDisplaySummary(30, "Original EN summary", translateEnabled: false);
    Assert(rawOff == "Original EN summary", "Toggle off must return original text");

    var gJson = """[[["失落城堡 2 的","Lost Castle 2 ",null,null,1],["无限弹药模组","infinite ammo",null,null,1]],null,"en"]""";
    Assert(ModTranslationService.ParseGoogleTranslateJson(gJson) == "失落城堡 2 的无限弹药模组", "Google multi-segment parse failed");

    var mJson = """{"responseData":{"translatedText":"测试翻译结果"}}""";
    Assert(ModTranslationService.ParseMyMemoryJson(mJson) == "测试翻译结果", "MyMemory parse failed");

    svc.PutCacheEntry(999, "New future English mod", "未来的新英语模组");
    Assert(File.Exists(cacheFile), "Cache file should be written to disk");

    var svcReloaded = new ModTranslationService(cacheFile);
    Assert(svcReloaded.GetDisplaySummary(999, "New future English mod", true) == "未来的新英语模组", "Cached translation should persist across instances");

    var bilingual = "在游戏内调整 DPS、LootLens 等模组设置。支持中英文和手柄。 Configure DPS, LootLens and other mods in game. Supports English, Chinese and controllers.";
    Assert(ModTranslationService.ExtractSingleLanguageSummary(bilingual, preferChinese: true) == "在游戏内调整 DPS、LootLens 等模组设置。支持中英文和手柄。", "Bilingual summary should extract Chinese");
    Assert(ModTranslationService.ExtractSingleLanguageSummary(bilingual, preferChinese: false).StartsWith("Configure DPS"), "Bilingual summary should extract English");
    Assert(ModTranslationService.ExtractSingleLanguageSummary("纯中文单语简介，不含英文长段落。", preferChinese: true) == "纯中文单语简介，不含英文长段落。", "Single-language summary must pass through unchanged");

    var defaultSettings = new AppSettings();
    Assert(defaultSettings.UseBuiltInBrowser, "UseBuiltInBrowser should default to true");
    var testPaths = new AppPaths(tempRoot);
    Assert(testPaths.WebView2DataDir.EndsWith("webview2_profile", StringComparison.OrdinalIgnoreCase), "WebView2DataDir mismatch");
}

static void TestAutoUpdateAndMatcher(string tempRoot)
{
    var defaults = new AppSettings();
    Assert(defaults.AutoCheckIntervalMinutes == 30 && defaults.AutoLinkManualPlugins, "Auto-check defaults mismatch");

    Assert(BepInExDownloaderService.ExtractBuildLabel("6.0.0-be.794+54792c7c5050542a") == "6.0.0-be.794", "Build label extraction failed");
    Assert(BepInExDownloaderService.IsNewerBuild("6.0.0-be.794", "6.0.0-be.795"), "795 > 794 should be true");
    Assert(!BepInExDownloaderService.IsNewerBuild("6.0.0-be.794", "6.0.0-be.794"), "794 == 794 should be false");
    Assert(!BepInExDownloaderService.IsNewerBuild("6.0.0-be.800", "6.0.0-be.795"), "795 < 800 should be false");

    var gameDir = CreateMockGameDir(tempRoot, "MockGame_Matcher");
    var pluginsDir = PluginManagerService.GetPluginsDir(gameDir);
    Directory.CreateDirectory(Path.Combine(pluginsDir, "LC2Rpg"));
    File.WriteAllText(Path.Combine(pluginsDir, "LC2LootLens.dll"), "DUMMY");
    File.WriteAllText(Path.Combine(pluginsDir, "LC2Rpg", "LC2Rpg.dll"), "DUMMY");
    File.WriteAllText(Path.Combine(pluginsDir, "MyUnknownCustomTool.dll"), "DUMMY");

    var catalog = new List<OnlineModInfo>
    {
        new() { ModId = 31, Name = "LootLens", Version = "0.1.34", Author = "baixiaoxiao", UpdatedAt = new DateTime(2026, 12, 27) },
        new() { ModId = 27, Name = "Lost Castle 2 EXP", Version = "1.1.7", Author = "Qiqi", UpdatedAt = new DateTime(2026, 12, 5) },
        new() { ModId = 32, Name = "LC2 ModSettings", Version = "0.1.11", Author = "baixiaoxiao831" }
    };

    var settings = new AppSettings { GameDirectory = gameDir };
    int linked = ModAutoMatcherService.AutoLinkUnmatchedPlugins(gameDir, settings, catalog);
    Assert(linked == 2, $"Expected 2 auto-linked mods, got {linked}");
    Assert(settings.InstalledMods.Any(r => r.NexusModId == 31), "LC2LootLens.dll should auto-link to #31");
    Assert(settings.InstalledMods.Any(r => r.NexusModId == 27), "LC2Rpg.dll should auto-link to #27");
    Assert(!settings.InstalledMods.Any(r => r.SourceFileName.Contains("Unknown", StringComparison.OrdinalIgnoreCase)), "Unknown DLL must NOT false-match");

    Assert(ModAutoMatcherService.ParseNexusModIdInput("31") == 31, "Plain ID parse failed");
    Assert(ModAutoMatcherService.ParseNexusModIdInput("https://www.nexusmods.com/lostcastle2/mods/33?tab=files") == 33, "URL ID parse failed");
    Assert(ModAutoMatcherService.ParseNexusModIdInput("not-a-mod") == null, "Invalid input should return null");
}

static void TestGitHubModService(string tempRoot)
{
    Assert(GitHubModService.NormalizeRepoSlug("King1309773/LC2ArmorHud") == "King1309773/LC2ArmorHud", "Short slug failed");
    Assert(GitHubModService.NormalizeRepoSlug("https://github.com/King1309773/LC2ArmorHud/releases/latest") == "King1309773/LC2ArmorHud", "Full URL normalize failed");
    Assert(GitHubModService.NormalizeRepoSlug("not_a_repo") == null, "Invalid slug should return null");

    var singleJson = """
        {
          "tag_name": "v1.2.0",
          "name": "LC2 Armor HUD",
          "body": "Shows armor stacks.\nMore details.",
          "html_url": "https://github.com/King1309773/LC2ArmorHud/releases/tag/v1.2.0",
          "published_at": "2026-10-02T10:55:48Z",
          "author": { "login": "King1309773", "avatar_url": "https://avatars.githubusercontent.com/u/12345" },
          "assets": [
            { "name": "notes.txt", "browser_download_url": "https://example.com/notes.txt", "size": 100, "download_count": 1 },
            { "name": "LC2ArmorHud.dll", "browser_download_url": "https://example.com/LC2ArmorHud.dll", "size": 5000, "download_count": 50 },
            { "name": "SubModule.zip", "browser_download_url": "https://example.com/SubModule.zip", "size": 6000, "download_count": 5 },
            { "name": "LC2ArmorHud.zip", "browser_download_url": "https://example.com/LC2ArmorHud.zip", "size": 8000, "download_count": 30 }
          ]
        }
        """;
    var rel = GitHubModService.ParseReleaseJson("King1309773/LC2ArmorHud", singleJson);
    Assert(rel != null && rel.TagName == "v1.2.0" && rel.AssetName == "LC2ArmorHud.zip" && rel.AssetSize == 8000, "GitHub release parse / .zip + download_count priority failed");
    Assert(rel!.Author == "King1309773" && string.IsNullOrEmpty(rel.AvatarUrl) && rel.TotalDownloads == 86, "GitHub author/downloads parse failed (should NOT store identicon avatar)");

    Assert(GitHubModService.BuiltInLc2Repos.Count >= 6, "Expected >= 6 curated built-in LC2 GitHub repos");
    var armorCurated = GitHubModService.BuiltInLc2Repos.First(r => r.RepoSlug == "King1309773/LC2ArmorHud");
    var onlineItem = GitHubModService.ToOnlineModInfo("King1309773/LC2ArmorHud", rel, armorCurated);
    Assert(onlineItem.IsGitHub && onlineItem.GitHubRepo == "King1309773/LC2ArmorHud" && onlineItem.Downloads == 86 && string.IsNullOrEmpty(onlineItem.PictureUrl), "ToOnlineModInfo mapping failed");
    Assert(new AppSettings().CustomGitHubRepos != null && new AppSettings().CustomGitHubRepos.Count == 0, "CustomGitHubRepos default mismatch");

    // Extract real project screenshot from README markdown (skips shields.io and .svg badges)
    var sampleMd = """
        ![build](https://img.shields.io/badge/build-passing-green)
        ![logo](docs/logo.svg)
        ![gems](docs/gems.png)
        ![battle](docs/battle.png)
        """;
    var extracted = GitHubModService.ExtractFirstRealImageFromMarkdown("lawrenceujgk80-sketch/CastleSolo", "main", sampleMd);
    Assert(extracted == "https://raw.githubusercontent.com/lawrenceujgk80-sketch/CastleSolo/main/docs/battle.png", $"Expected battle.png cover, got: {extracted}");

    // Rate-limit Atom feed + expanded_assets fallback parsers
    var sampleAtom = """
        <feed xmlns="http://www.w3.org/2005/Atom">
          <entry>
            <updated>2026-12-27T05:01:14Z</updated>
            <link rel="alternate" type="text/html" href="https://github.com/2231825198/-/releases/tag/v0.4.830"/>
            <title>海克斯锻体 v0.4.830</title>
          </entry>
        </feed>
        """;
    var atomRel = GitHubModService.ParseReleaseAtomXml("2231825198/-", sampleAtom);
    Assert(atomRel != null && atomRel.TagName == "v0.4.830" && string.IsNullOrEmpty(atomRel.AvatarUrl), "Atom fallback parse failed");
    var eaHtml = """
        <a href="/2231825198/-/releases/download/v0.4.830/HexBodyModule-Core-v0.4.830.zip">core</a>
        <a href="/2231825198/-/releases/download/v0.4.830/HexBody-v0.4.830.zip">main</a>
        """;
    var (aName, aUrl) = GitHubModService.SelectBestAssetFromExpandedHtml(eaHtml);
    Assert(aName == "HexBody-v0.4.830.zip" && aUrl.StartsWith("https://github.com/"), "Expanded assets picker should prefer main zip");

    // GitHub star count parsers & ToOnlineModInfo propagation
    Assert(GitHubModService.ParseRepoStarsFromJson("""{"stargazers_count": 42}""") == 42, "GitHub stars JSON parse failed");
    Assert(GitHubModService.ParseRepoStarsFromHtml("""{"stargazerCount":123,"forksCount":4}""") == 123, "GitHub stars HTML embedded JSON parse failed");
    Assert(GitHubModService.ParseRepoStarsFromHtml("""<span id="repo-stars-counter-star" title="1,234">1.2k</span>""") == 1234, "GitHub stars HTML counter title parse failed");
    var starInfo = GitHubModService.ToOnlineModInfo("King1309773/LC2ArmorHud", atomRel, stars: 42);
    Assert(starInfo.Endorsements == 42 && starInfo.HasGitHubStars, "GitHub stars should propagate to OnlineModInfo");

    // Pre-release array fallback
    var arrJson = $"[{singleJson}]";
    var rel2 = GitHubModService.ParseReleaseJson("King1309773/LC2ArmorHud", arrJson);
    Assert(rel2 != null && rel2.TagName == "v1.2.0", "GitHub array release parse failed");

    // Tracked GitHub install + clean update preserving .cfg
    var gameDir = CreateMockGameDir(tempRoot, "MockGame_GH");
    var settings = new AppSettings { GameDirectory = gameDir };
    var v1 = Path.Combine(tempRoot, "gh_v1.zip");
    using (var zip = ZipFile.Open(v1, ZipArchiveMode.Create))
    {
        AddZipText(zip, "BepInEx/plugins/ArmorHud/ArmorHud.dll", "GH_V1");
        AddZipText(zip, "BepInEx/plugins/ArmorHud/old.txt", "OLD");
        AddZipText(zip, "BepInEx/config/ArmorHud.cfg", "Scale = 1.0\n");
    }
    var m1 = new PendingNexusInstall { GitHubRepo = "King1309773/LC2ArmorHud", Name = "LC2 Armor HUD", Version = "v1.0.0" };
    var out1 = PluginManagerService.ImportPackageWithTracking(v1, gameDir, settings, m1);
    Assert(!out1.IsUpdate && out1.Record!.GitHubRepo == "King1309773/LC2ArmorHud", "GitHub initial install failed");

    var cfg = Path.Combine(PluginManagerService.GetConfigDir(gameDir), "ArmorHud.cfg");
    File.WriteAllText(cfg, "Scale = 2.0\n");

    var v2 = Path.Combine(tempRoot, "gh_v2.zip");
    using (var zip = ZipFile.Open(v2, ZipArchiveMode.Create))
    {
        AddZipText(zip, "BepInEx/plugins/ArmorHud/ArmorHud.dll", "GH_V2");
        AddZipText(zip, "BepInEx/config/ArmorHud.cfg", "Scale = 9.0\n");
    }
    var m2 = new PendingNexusInstall { GitHubRepo = "King1309773/LC2ArmorHud", Name = "LC2 Armor HUD", Version = "v1.2.0" };
    var out2 = PluginManagerService.ImportPackageWithTracking(v2, gameDir, settings, m2);
    Assert(out2.IsUpdate && settings.InstalledMods.Count == 1 && out2.Record!.Version == "v1.2.0", "GitHub update tracking failed");
    Assert(!File.Exists(Path.Combine(PluginManagerService.GetPluginsDir(gameDir), "ArmorHud", "old.txt")), "Old GitHub asset should be removed on update");
    Assert(File.ReadAllText(cfg).Contains("Scale = 2.0"), "User cfg must persist across GitHub update");
}

static void TestLogService(string tempRoot)
{
    var logPath = Path.Combine(tempRoot, "LogOutput.log");
    var content = "[Fatal  : BepInEx] A\n[Error  : Mod] B\n[Warning: Mod] C\n[Message: BepInEx] D\n[Info   : BepInEx] E\n[Debug  : Trace] F";
    using (var fs = new FileStream(logPath, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite))
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        fs.Write(bytes, 0, bytes.Length);
        fs.Flush();
        var lines = LogService.ReadLog(logPath);
        Assert(lines.Count == 6 && lines[0].Level == LogLevel.Fatal && lines[5].Level == LogLevel.Debug, "Log parsing mismatch");
    }
}

static void TestCompatibilityCheckService(string tempRoot)
{
    // 1. Clean game directory with BepInEx 6 installed and no conflicting plugins
    var gameDir = CreateMockGameDir(tempRoot, "MockGame_Compat");
    var bepCoreDir = Path.Combine(gameDir, "BepInEx", "core");
    var pluginsDir = PluginManagerService.GetPluginsDir(gameDir);
    Directory.CreateDirectory(bepCoreDir);
    Directory.CreateDirectory(pluginsDir);

    // First test missing BepInEx 6 with an enabled plugin -> Error
    File.WriteAllText(Path.Combine(pluginsDir, "LC2ModSettings.dll"), "DUMMY");
    var settings = new AppSettings { GameDirectory = gameDir };
    var missingBepReport = CompatibilityCheckService.Analyze(gameDir, settings);
    Assert(missingBepReport.ErrorCount >= 1 && missingBepReport.Issues.Any(i => i.Title.Contains("尚未安装 BepInEx 6")), "Missing BepInEx 6 should trigger Error");

    // Now simulate valid BepInEx 6 IL2CPP install
    File.WriteAllText(Path.Combine(gameDir, "winhttp.dll"), "WINHTTP");
    File.WriteAllText(Path.Combine(gameDir, "doorstop_config.ini"), "[General]\nenabled = true\n");
    File.WriteAllText(Path.Combine(bepCoreDir, "BepInEx.Unity.IL2CPP.dll"), "CORE");
    var cleanReport = CompatibilityCheckService.Analyze(gameDir, settings);
    Assert(cleanReport.IsClean, $"Expected clean report, got {cleanReport.ErrorCount} errors / {cleanReport.WarningCount} warnings");

    // 2. Rogue winmm.dll -> Warning
    File.WriteAllText(Path.Combine(gameDir, "winmm.dll"), "ROGUE");
    var rogueReport = CompatibilityCheckService.Analyze(gameDir, settings);
    Assert(rogueReport.Issues.Any(i => i.Title.Contains("代理 DLL") && i.Detail.Contains("winmm.dll")), "Rogue winmm.dll should trigger Warning");
    File.Delete(Path.Combine(gameDir, "winmm.dll"));

    // 3. Duplicate DLL across subfolders -> Error
    Directory.CreateDirectory(Path.Combine(pluginsDir, "SubA"));
    File.WriteAllText(Path.Combine(pluginsDir, "SubA", "LC2ModSettings.dll"), "DUP");
    var dupReport = CompatibilityCheckService.Analyze(gameDir, settings);
    Assert(dupReport.Issues.Any(i => i.Title.Contains("同名重复 DLL") && i.Title.Contains("LC2ModSettings.dll")), "Duplicate DLL should trigger Error");
    File.Delete(Path.Combine(pluginsDir, "SubA", "LC2ModSettings.dll"));

    // 4. #31 LootLens enabled while #32 LC2 ModSettings disabled -> Warning with EnableMod quick action
    File.Move(Path.Combine(pluginsDir, "LC2ModSettings.dll"), Path.Combine(pluginsDir, "LC2ModSettings.dll.disabled"));
    File.WriteAllText(Path.Combine(pluginsDir, "LC2LootLens.dll"), "LENS");
    var depDisabledReport = CompatibilityCheckService.Analyze(gameDir, settings);
    var depIssue = depDisabledReport.Issues.FirstOrDefault(i => i.Title.Contains("LootLens") && i.Title.Contains("ModSettings"));
    Assert(depIssue != null && depIssue.QuickActionKind == CompatibilityQuickActionKind.EnableMod, "LootLens with disabled ModSettings should offer EnableMod");

    // Remove disabled ModSettings -> OpenOnlineStore quick action
    File.Delete(Path.Combine(pluginsDir, "LC2ModSettings.dll.disabled"));
    var depMissingReport = CompatibilityCheckService.Analyze(gameDir, settings);
    var depMissingIssue = depMissingReport.Issues.FirstOrDefault(i => i.Title.Contains("LootLens") && i.Title.Contains("ModSettings"));
    Assert(depMissingIssue != null && depMissingIssue.QuickActionKind == CompatibilityQuickActionKind.OpenOnlineStore, "LootLens without ModSettings should offer OpenOnlineStore");

    // 5. #28 + #27 conflict pair toggling on/off
    File.WriteAllText(Path.Combine(pluginsDir, "LC2Rpg.dll"), "RPG");
    File.WriteAllText(Path.Combine(pluginsDir, "海克斯锻体.dll"), "HEX");
    var pairReport = CompatibilityCheckService.Analyze(gameDir, settings);
    Assert(pairReport.Issues.Any(i => i.Title.Contains("海克斯锻体") && i.Title.Contains("Lost Castle 2 EXP")), "#28+#27 pair should trigger conflict Warning");

    // Disable one -> conflict warning disappears
    File.Move(Path.Combine(pluginsDir, "LC2Rpg.dll"), Path.Combine(pluginsDir, "LC2Rpg.dll.disabled"));
    var pairOffReport = CompatibilityCheckService.Analyze(gameDir, settings);
    Assert(!pairOffReport.Issues.Any(i => i.Title.Contains("海克斯锻体") && i.Title.Contains("Lost Castle 2 EXP")), "Disabling #27 must clear #28+#27 conflict");

    // 6. Real PE metadata inspection via InspectAssembly on LC2ModManager.Tests.dll itself
    var selfDll = typeof(AppSettings).Assembly.Location;
    var insp = CompatibilityCheckService.InspectAssembly(selfDll, "LC2ModManager.dll", true);
    Assert(insp.IsManagedAssembly && !insp.IsInvalidPe && insp.AssemblyName == "LC2ModManager", "Real PE metadata inspection failed");

    // 7. LogOutput.log error attribution
    var logPath = Path.Combine(gameDir, "BepInEx", "LogOutput.log");
    File.WriteAllText(logPath, "[Error  : BrokenMod] MissingMethodException: Method not found\n[Error  : BrokenMod] Second crash\n[Info   : LC2 DPS] OK\n");
    var logReport = CompatibilityCheckService.Analyze(gameDir, settings);
    var logIssue = logReport.Issues.FirstOrDefault(i => i.Category == "运行日志" && i.Title.Contains("BrokenMod"));
    Assert(logIssue != null && logIssue.Severity == CompatibilitySeverity.Error && logIssue.QuickActionKind == CompatibilityQuickActionKind.OpenLogs, "Log error attribution failed");

    // 8. Stale mod warning when UpdatedAt > 90 days ago and older than GameAssembly.dll
    var gameAsm = Path.Combine(gameDir, "GameAssembly.dll");
    File.WriteAllText(gameAsm, "ASM");
    File.SetLastWriteTime(gameAsm, new DateTime(2026, 12, 20));
    settings.InstalledMods.Add(new InstalledModRecord
    {
        NexusModId = 31,
        Name = "LootLens",
        Version = "0.1.0",
        NexusUpdatedAt = DateTime.Now.AddDays(-140),
        PluginKeys = new List<string> { "LC2LootLens.dll" }
    });
    var staleReport = CompatibilityCheckService.Analyze(gameDir, settings);
    Assert(staleReport.Issues.Any(i => i.Category == "版本时效" && i.Title.Contains("LootLens")), "Stale mod warning should trigger");

    // 9. Duplicate-counting guard in CheckMultiplayerSafety: tracked #30 with LC2BlackMarket DLL counts ONCE, not twice
    var bmDll = Path.Combine(pluginsDir, "LC2BlackMarket_v2.4.8.dll");
    File.WriteAllText(bmDll, "BM");
    settings.InstalledMods.Add(new InstalledModRecord
    {
        NexusModId = 30,
        Name = "Better Black Market Shop for Lost Castle 2",
        Version = "2.4.8",
        PluginKeys = new List<string> { "LC2BlackMarket_v2.4.8.dll" }
    });
    var mpReport = CompatibilityCheckService.Analyze(gameDir, settings);
    var mpIssue = mpReport.Issues.FirstOrDefault(i => i.Category == "联机提醒");
    Assert(mpIssue != null && mpIssue.AffectedMods.Count == 2 && mpIssue.AffectedMods.Any(m => m.Contains("Black Market")) && mpIssue.AffectedMods.Any(m => m.Contains("海克斯锻体")) && !mpIssue.AffectedMods.Any(m => m.Contains("LC2BlackMarket_v2.4.8")), $"Expected 2 deduplicated gameplay mods, got: {string.Join(", ", mpIssue?.AffectedMods ?? new())}");
}

static void TestLocalizationAndCfgTranslation()
{
    LocalizationService.SetLanguage("zh-CN");
    Assert(!LocalizationService.IsEnglish && LocalizationService.T("中文", "English") == "中文", "zh-CN switch failed");
    LocalizationService.SetLanguage("en-US");
    Assert(LocalizationService.IsEnglish && LocalizationService.T("中文", "English") == "English", "en-US switch failed");
    LocalizationService.SetLanguage("zh-CN");

    Assert(CfgTranslationService.GetSectionDisplay("Caching", true).Contains("缓存"), "Section translation missing");
    Assert(CfgTranslationService.GetSectionDisplay("Caching", false) == "[Caching]", "English section passthrough failed");
    Assert(CfgTranslationService.GetKeyDisplay("Harmony.Logger", "LogChannels", true).Contains("监听日志通道"), "BepInEx key translation missing");
    Assert(CfgTranslationService.GetKeyDisplay("Bars", "Boss", true).Contains("首领"), "DPS cfg key translation missing");
    Assert(CfgTranslationService.GetDescriptionDisplay("IL2CPP", "UpdateInteropAssemblies", "Original EN", null, false) == "Original EN", "English desc passthrough failed");

    // Embedded Chinese author note in BepInEx.cfg must be preserved
    var withNote = "Automatically load all interop assemblies.\n[失落城堡2 虚灵工具箱] 本作 Unity 6000.3 环境下，预加载全部 interop 会解析到不合法类型。";
    var zhDesc = CfgTranslationService.GetDescriptionDisplay("IL2CPP", "PreloadIL2CPPInteropAssemblies", withNote, null, true);
    Assert(zhDesc.Contains("预加载所有 Interop") && zhDesc.Contains("[失落城堡2 虚灵工具箱]"), "Embedded Chinese note should be preserved");
}

static void TestModCatalogService(string tempRoot)
{
    var thai = new OnlineModInfo { ModId = 20, Name = "Thai Language Pack", Summary = "Full Thai translation" };
    Assert(ModCatalogService.IsForeignLanguagePack(thai), "Thai pack must be detected as foreign language");
    Assert(!ModCatalogService.IsCoopSafeClientOnly(thai), "Foreign language pack should not be tagged co-op safe");

    var armorHud = new OnlineModInfo
    {
        GitHubRepo = "King1309773/LC2ArmorHud",
        Name = "LC2 Armor HUD",
        Summary = "Armor stack HUD overlay",
        Downloads = 50,
        UpdatedAt = DateTime.Now.AddDays(-5)
    };
    Assert(ModCatalogService.MatchesCategory(armorHud, OnlineModCategory.HudUi), "Armor HUD should match HudUi");
    Assert(ModCatalogService.MatchesCategory(armorHud, OnlineModCategory.CoopSafe), "Armor HUD should be co-op safe");

    var hex = new OnlineModInfo
    {
        ModId = 28,
        Name = "Hextech Body Tempering",
        Summary = "125 augments",
        Downloads = 1000,
        Endorsements = 40,
        UpdatedAt = DateTime.Now.AddDays(-2)
    };
    var ancient = new OnlineModInfo
    {
        ModId = 2,
        Name = "Infinite Ammo",
        Summary = "Old mod",
        Downloads = 1000,
        Endorsements = 40,
        UpdatedAt = DateTime.Now.AddDays(-360)
    };
    Assert(ModCatalogService.IsGameplayMod(hex), "Hextech should be gameplay");
    Assert(ModCatalogService.ComputeTrendingScore(hex) > ModCatalogService.ComputeTrendingScore(ancient), "Recent mod must outrank ancient mod in trending");

    var modSettings = new OnlineModInfo { ModId = 32, Name = "LC2 ModSettings", Summary = "In-game mod settings" };
    var lootLens = new OnlineModInfo { ModId = 31, Name = "LootLens", Summary = "Compare treasure gains" };
    var dpsMeter = new OnlineModInfo { ModId = 33, Name = "LC2-DPS Meter", Summary = "Real-time damage meter" };
    var catalog = new[] { hex, modSettings, lootLens, dpsMeter };
    Assert(!ModCatalogService.IsGameplayMod(lootLens), "LootLens (#31) must not be classified as gameplay");
    Assert(!ModCatalogService.IsGameplayMod(modSettings), "LC2 ModSettings (#32) must not be classified as gameplay");
    Assert(!ModCatalogService.IsGameplayMod(dpsMeter), "LC2-DPS Meter (#33) must not be classified as gameplay");

    var gameDir = CreateMockGameDir(tempRoot, "MockGame_Deps");
    var deps33 = ModCatalogService.GetKnownDependencies(33, null, null, gameDir, new AppSettings { GameDirectory = gameDir }, catalog);
    Assert(deps33.Any(d => d.Name.Contains("BepInEx 6") && !d.IsInstalled), "Missing BepInEx should appear in deps");
    Assert(!deps33.Any(d => d.Name.Contains("海克斯")), "LC2-DPS Meter (#33) must not depend on Hextech (#28)");
    Assert(deps33.Any(d => d.Name.Contains("LC2 ModSettings") && d.IsOptionalOrExternal && d.ActionTargetType == "Nexus" && d.ActionTarget == "32"), "LC2-DPS Meter (#33) should list LC2 ModSettings as optional");

    var deps31 = ModCatalogService.GetKnownDependencies(31, null, null, gameDir, new AppSettings { GameDirectory = gameDir }, catalog);
    Assert(!deps31.Any(d => d.Name.Contains("海克斯")), "LootLens (#31) must not depend on Hextech (#28)");
    Assert(deps31.Any(d => d.Name.Contains("LC2 ModSettings") && d.IsOptionalOrExternal && d.ActionTargetType == "Nexus" && d.ActionTarget == "32"), "LootLens (#31) should list LC2 ModSettings as optional");

    var deps32 = ModCatalogService.GetKnownDependencies(32, null, null, gameDir, new AppSettings { GameDirectory = gameDir }, catalog);
    Assert(deps32.Count == 1 && deps32[0].Name.Contains("BepInEx 6"), "LC2 ModSettings (#32) should only list BepInEx 6");

    var hexAddonPath = Path.Combine(PluginManagerService.GetPluginsDir(gameDir), "海克斯锻体附属-刻印强化.dll");
    var depsHexAddon = ModCatalogService.GetKnownDependencies(null, null, hexAddonPath, gameDir, new AppSettings { GameDirectory = gameDir }, catalog);
    Assert(depsHexAddon.Any(d => d.Name.Contains("海克斯") && d.ActionTargetType == "Nexus" && d.ActionTarget == "28"), "Real Hextech add-on DLL should depend on #28");
}

static void TestModDetailService()
{
    var rich = "[b]Hello[/b]<br />[list][*]One &amp; Two[/*][*][i]Three[/i][/*][/list][img]https://a.png[/img]";
    var plain = ModDetailService.FormatRichTextToReadablePlainText(rich);
    Assert(plain.Contains("Hello") && plain.Contains("• One & Two") && plain.Contains("Three") && !plain.Contains("[b]") && !plain.Contains("a.png"), $"Bad rich text cleanup: {plain}");

    var md = "# Title\n![badge](https://img.shields.io/badge.svg)\n- Item **A** via [link](https://example.com)";
    var mdPlain = ModDetailService.FormatMarkdownToReadablePlainText(md);
    Assert(mdPlain.Contains("Title") && mdPlain.Contains("• Item A via link") && !mdPlain.Contains("shields.io"), $"Bad markdown cleanup: {mdPlain}");

    var atomXml = """
        <feed xmlns="http://www.w3.org/2005/Atom">
          <entry>
            <title>Release 0.8.0</title>
            <link href="https://github.com/owner/repo/releases/tag/v0.8.0"/>
            <updated>2026-12-20T10:00:00Z</updated>
            <content type="html">&lt;ul&gt;&lt;li&gt;Added HUD&lt;/li&gt;&lt;/ul&gt;</content>
          </entry>
        </feed>
        """;
    var logs = ModDetailService.ParseGitHubAtomChangelogs(atomXml);
    Assert(logs.Count == 1 && logs[0].Version == "v0.8.0" && logs[0].Notes.Contains("Added HUD"), "GitHub Atom changelog parse failed");

    var bb = "[size=4]安装说明[/size]\n[b]注意事项[/b]\n普通说明文本";
    var lightMd = ModDetailService.ConvertNexusMarkupToLightMarkdown(bb);
    Assert(lightMd.Contains("## 安装说明") && lightMd.Contains("### 注意事项") && lightMd.Contains("普通说明文本"), $"BBCode heading conversion failed: {lightMd}");
}

static void TestModCacheService(string tempRoot)
{
    var cacheDir = Path.Combine(tempRoot, "mod_cache");
    var src = Path.Combine(tempRoot, "LootLens.zip");
    File.WriteAllText(src, "ZIPDATA123");

    var stored = ModCacheService.StorePackage(src, cacheDir, 31, null, "v1.2.3");
    Assert(!string.IsNullOrEmpty(stored) && File.Exists(stored), "Cache store failed");

    var found = ModCacheService.TryFindCachedPackage(cacheDir, 31, null, "1.2.3");
    Assert(!string.IsNullOrEmpty(found) && File.Exists(found), "Cache lookup by normalized version failed");

    var miss = ModCacheService.TryFindCachedPackage(cacheDir, 31, null, "2.0.0");
    Assert(string.IsNullOrEmpty(miss), "Cache should miss on different version");

    var (count, bytes) = ModCacheService.GetCacheStats(cacheDir);
    Assert(count == 1 && bytes == 10, $"Expected 1 file / 10 bytes, got {count} / {bytes}");
}

static void TestFriendlyCfgAndDiagnostics(string tempRoot)
{
    Assert(CfgTranslationService.GetFriendlyConfigTitle("lc2.local.dps.cfg", null, true).Contains("DPS"), "Friendly Chinese title missing for DPS cfg");
    Assert(CfgTranslationService.GetFriendlyConfigTitle("BepInEx.cfg", null, false) == "BepInEx Core", "Friendly English title missing for BepInEx.cfg");

    var custom = new List<InstalledModRecord>
    {
        new() { Name = "My Cool Mod", PluginKeys = new List<string> { "CoolMod.dll" } }
    };
    Assert(CfgTranslationService.GetFriendlyConfigTitle("lc2.coolmod.cfg", custom, true) == "My Cool Mod", "Friendly title fallback match failed");

    var gameDir = CreateMockGameDir(tempRoot, "MockGame_Diag");
    var report = DiagnosticsService.BuildDiagnosticReport(gameDir, new AppSettings { GameDirectory = gameDir });
    Assert(report.Contains(AppInfo.ShortVersion) && report.Contains("有效") && report.Contains("已启用插件"), "Diagnostic report content incomplete");
}

static void TestGameLocatorSteamDetection(string tempRoot)
{
    var modernVdf = """
        "libraryfolders"
        {
            "0"
            {
                "path"		"C:\\Program Files (x86)\\Steam"
            }
            "1"
            {
                "path"		"D:\\Games\\SteamLibrary"
            }
        }
        """;
    var modernPaths = GameLocator.ParseVdfLibraryPaths(modernVdf);
    Assert(modernPaths.Count == 2 && modernPaths.Contains(@"D:\Games\SteamLibrary"), $"Modern VDF parse failed: {string.Join(", ", modernPaths)}");

    var legacyVdf = """
        "LibraryFolders"
        {
            "1"		"E:\\Steam"
            "2"		"F:\\SteamLib"
        }
        """;
    var legacyPaths = GameLocator.ParseVdfLibraryPaths(legacyVdf);
    Assert(legacyPaths.Count == 2 && legacyPaths.Contains(@"F:\SteamLib"), $"Legacy VDF parse failed: {string.Join(", ", legacyPaths)}");

    var acf = """
        "AppState"
        {
            "appid"		"2445690"
            "installdir"		"Lost Castle 2 Custom"
        }
        """;
    Assert(GameLocator.ParseInstallDirFromAppManifest(acf) == "Lost Castle 2 Custom", "ACF installdir parse failed");

    // End-to-end mock Steam root + secondary library referenced via config/libraryfolders.vdf
    var mockSteam = Path.Combine(tempRoot, "MockSteamRoot");
    var mockLib = Path.Combine(tempRoot, "MockSteamLib2");
    var mockGame = Path.Combine(mockLib, "steamapps", "common", "Lost Castle 2 Custom");
    Directory.CreateDirectory(Path.Combine(mockSteam, "config"));
    Directory.CreateDirectory(mockGame);
    File.WriteAllText(Path.Combine(mockGame, GameLocator.GameExecutableName), "EXE");
    File.WriteAllText(Path.Combine(mockLib, "steamapps", GameLocator.AppManifestName), acf);
    var escapedLib = mockLib.Replace("\\", "\\\\");
    File.WriteAllText(Path.Combine(mockSteam, "config", "libraryfolders.vdf"), $"\"libraryfolders\" {{ \"0\" {{ \"path\" \"{escapedLib}\" }} }}");

    var found = GameLocator.FindGameInSteamRoot(mockSteam);
    Assert(!string.IsNullOrEmpty(found) && string.Equals(Path.GetFullPath(found), Path.GetFullPath(mockGame), StringComparison.OrdinalIgnoreCase), $"Expected {mockGame}, got {found}");

    // Verify real host Steam auto-detection finds game without hardcoded personal path
    var hostFound = GameLocator.DetectGameDirectory();
    Assert(GameLocator.ValidateGameDirectory(hostFound), $"Host auto-detect failed: '{hostFound}'");
}

static void TestPrivacyRedaction()
{
    var sample = @"Error in C:\Users\Alice\AppData\Local\Temp\x.log and C:/Users/Alice/Downloads/mod.zip and \Users\Alice\secret.txt";
    var redacted = DiagnosticsService.RedactPersonalInfo(sample, @"C:\Users\Alice", "Alice");
    Assert(!redacted.Contains("Alice", StringComparison.OrdinalIgnoreCase), $"Username leaked after redaction: {redacted}");
    Assert(redacted.Contains(@"C:\Users\<User>") && redacted.Contains("C:/Users/<User>"), $"Redaction placeholders missing: {redacted}");
    Assert(AppInfo.UserAgent == $"LC2ModManager/{AppInfo.Version}", "AppInfo.UserAgent mismatch");
}

static void TestModManifestAndOverrides(string tempRoot)
{
    var sampleJson = """
        {
          // supports JSONC comments and trailing commas
          "schema": 1,
          "id": "author.SampleHud",
          "name": "Sample HUD",
          "name_zh": "示例 HUD 面板",
          "author": "TestAuthor",
          "version": "1.2.3",
          "summary": "English sample summary",
          "summary_zh": "中文示例简介",
          "categories": ["hud", "coop-safe"],
          "coopSafe": true,
          "cover": "assets/preview.png",
          "configFile": "author.samplehud.cfg",
          "dependencies": ["BepInEx>=6.0.0-be.794", "github:baixiaoxiao831/LC2-ModSettings", "nexus:28"],
          "conflicts": ["author.ConflictingMod"],
          "configSections": { "SampleSec": "示例分区" },
          "configLabels": {
            "SampleSec.EnableBar": {
              "zh": "开启示例条",
              "en": "Enable Sample Bar",
              "desc_zh": "作者提供的中文说明",
              "desc_en": "Author English description",
            },
          },
        }
        """;

    var parsed = ModManifestService.TryParseJson(sampleJson);
    Assert(parsed != null, "Manifest JSON should parse");
    Assert(parsed!.GetDisplayName(true) == "示例 HUD 面板", "Chinese display name mismatch");
    Assert(parsed.GetDisplayName(false) == "Sample HUD", "English display name mismatch");
    Assert(parsed.CoopSafe == true, "CoopSafe mismatch");

    // Cover URL resolution & security checks
    Assert(ModManifestService.ResolveCoverUrl("assets/preview.png", "owner/repo", "main")
        == "https://raw.githubusercontent.com/owner/repo/main/assets/preview.png", "Relative cover URL mismatch");
    Assert(ModManifestService.ResolveCoverUrl("../secret.png", "owner/repo", "main") == null, "Path traversal cover must be rejected");
    Assert(ModManifestService.ResolveCoverUrl("https://avatars.githubusercontent.com/u/123", "owner/repo", "main") == null, "GitHub avatar cover must be rejected");

    // Reference token parser
    var (k1, v1, mv1) = ModManifestService.ParseReferenceToken("BepInEx>=6.0.0-be.794");
    Assert(k1 == "bepinex" && v1 == "BepInEx" && mv1 == "6.0.0-be.794", "BepInEx token parse failed");
    var (k2, v2, _) = ModManifestService.ParseReferenceToken("github:https://github.com/baixiaoxiao831/LC2-ModSettings");
    Assert(k2 == "github" && v2 == "baixiaoxiao831/LC2-ModSettings", "GitHub token parse failed");
    var (k3, v3, _) = ModManifestService.ParseReferenceToken("nexus:28");
    Assert(k3 == "nexus" && v3 == "28", "Nexus token parse failed");

    // Store classification honors manifest
    var onlineMod = new OnlineModInfo { GitHubRepo = "owner/sample", Name = "Anything", Summary = "Random", Manifest = parsed };
    var cats = ModCatalogService.ClassifyCategories(onlineMod);
    Assert(cats.Contains(OnlineModCategory.HudUi) && cats.Contains(OnlineModCategory.CoopSafe) && !cats.Contains(OnlineModCategory.Gameplay),
        "Manifest categories should override heuristics");
    Assert(ModCatalogService.IsCoopSafeClientOnly(onlineMod), "Manifest coopSafe=true should be honored");

    // Import zip containing lc2mod.json
    var gameDir = CreateMockGameDir(tempRoot, "ManifestGame");
    var bepDir = Path.Combine(gameDir, "BepInEx", "core");
    Directory.CreateDirectory(bepDir);
    File.WriteAllText(Path.Combine(gameDir, "winhttp.dll"), "WINHTTP");
    File.WriteAllText(Path.Combine(gameDir, "doorstop_config.ini"), "enabled=true");

    var zip1 = Path.Combine(tempRoot, "sample_hud.zip");
    using (var zip = ZipFile.Open(zip1, ZipArchiveMode.Create))
    {
        AddZipText(zip, "lc2mod.json", sampleJson);
        AddZipText(zip, "BepInEx/plugins/SampleHud/SampleHud.dll", "FAKE_DLL");
    }
    var zip2 = Path.Combine(tempRoot, "conflict_mod.zip");
    using (var zip = ZipFile.Open(zip2, ZipArchiveMode.Create))
    {
        AddZipText(zip, "lc2mod.json", "{\"schema\":1,\"id\":\"author.ConflictingMod\",\"name\":\"Conflicting Mod\"}");
        AddZipText(zip, "BepInEx/plugins/ConflictingMod/ConflictingMod.dll", "FAKE_DLL_2");
    }

    var settings = new AppSettings { GameDirectory = gameDir };
    var out1 = PluginManagerService.ImportPackageWithTracking(zip1, gameDir, settings, null);
    var out2 = PluginManagerService.ImportPackageWithTracking(zip2, gameDir, settings, null);
    Assert(out1.Record?.Manifest?.Id == "author.SampleHud", "Installed record should carry lc2mod.json manifest");
    Assert(out1.Record!.Name == "示例 HUD 面板", "Record name should use manifest name_zh");
    Assert(out2.Record?.Manifest?.Id == "author.ConflictingMod", "Second record manifest missing");

    // Config overrides
    var installedManifests = ModManifestService.ScanInstalledManifests(gameDir, settings.InstalledMods);
    CfgTranslationService.LoadManifestOverrides(installedManifests);
    Assert(CfgTranslationService.GetFriendlyConfigTitle("author.samplehud.cfg", settings.InstalledMods, true) == "示例 HUD 面板",
        "Manifest configFile friendly title failed");
    Assert(CfgTranslationService.GetSectionDisplay("SampleSec", true).Contains("示例分区"),
        "Manifest section label override failed");
    Assert(CfgTranslationService.GetKeyDisplay("SampleSec", "EnableBar", true).Contains("开启示例条"),
        "Manifest key label override failed");
    Assert(CfgTranslationService.GetDescriptionDisplay("SampleSec", "EnableBar", "Fallback", null, true) == "作者提供的中文说明",
        "Manifest description override failed");
    CfgTranslationService.LoadManifestOverrides(Array.Empty<Lc2ModManifest>());

    // CompatibilityCheckService detects manifest conflict
    var report = CompatibilityCheckService.Analyze(gameDir, settings, new List<OnlineModInfo> { onlineMod });
    Assert(report.Issues.Any(i => i.Category == "清单冲突" && i.Title.Contains("Conflicting Mod")),
        "Compatibility check should report manifest-declared conflict");
}

static void TestRemoteRegistryParsingAndFallback(string tempRoot)
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    string? registryPath = null;
    for (int i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
    {
        var candidate = Path.Combine(dir.FullName, "registry", "mods.json");
        if (File.Exists(candidate)) { registryPath = candidate; break; }
    }
    Assert(registryPath != null, "Could not locate repository registry/mods.json");

    var repoJson = File.ReadAllText(registryPath!);
    var mods = RegistryService.ParseRegistryJson(repoJson);
    Assert(mods.Count >= 6, $"Expected >= 6 mods in registry/mods.json, got {mods.Count}");
    Assert(mods.Any(m => m.RepoSlug.Equals("greenhat616/LostCastle2CrispFont", StringComparison.OrdinalIgnoreCase)),
        "CrispChineseFont should be listed in registry/mods.json");
    Assert(mods.All(m => GitHubModService.NormalizeRepoSlug(m.RepoSlug) == m.RepoSlug),
        "All registry slugs must be normalized owner/repo");

    // Fallback: unreachable URL -> local cache
    var cacheFile = Path.Combine(tempRoot, "registry_cache.json");
    File.WriteAllText(cacheFile, """
        {
          "schema": 1,
          "mods": [{ "repo": "cacheowner/cacherepo", "name": "Cached Mod", "categories": ["hud"], "coopSafe": true }]
        }
        """);
    var (cachedList, cacheSrc) = RegistryService.FetchEffectiveRegistryAsync(
        cacheFile,
        GitHubModService.BuiltInLc2Repos,
        registryUrl: "http://127.0.0.1:1/nonexistent.json").GetAwaiter().GetResult();
    Assert(cacheSrc == "cache" && cachedList.Count == 1 && cachedList[0].RepoSlug == "cacheowner/cacherepo",
        $"Expected cache fallback, got source={cacheSrc}, count={cachedList.Count}");

    // Fallback: unreachable URL + missing cache -> built-in
    var (builtinList, builtinSrc) = RegistryService.FetchEffectiveRegistryAsync(
        Path.Combine(tempRoot, "missing_cache.json"),
        GitHubModService.BuiltInLc2Repos,
        registryUrl: "http://127.0.0.1:1/nonexistent.json").GetAwaiter().GetResult();
    Assert(builtinSrc == "builtin" && builtinList.Count == GitHubModService.BuiltInLc2Repos.Count,
        $"Expected builtin fallback, got source={builtinSrc}");
}

static void TestLc2ProtocolAndPresetGitHubShare(string tempRoot)
{
    var ghAction = Lc2ProtocolService.ParseUrl("lc2mm://install/github/King1309773/LC2ArmorHud");
    Assert(ghAction != null && ghAction.Kind == Lc2UriActionKind.InstallGitHub && ghAction.GitHubRepo == "King1309773/LC2ArmorHud",
        "lc2mm GitHub install parse failed");

    var nxAction = Lc2ProtocolService.ParseUrl("lc2mm://install/nexus/33");
    Assert(nxAction != null && nxAction.Kind == Lc2UriActionKind.InstallNexus && nxAction.NexusModId == 33,
        "lc2mm Nexus install parse failed");

    var openAction = Lc2ProtocolService.ParseUrl("lc2mm://open");
    Assert(openAction != null && openAction.Kind == Lc2UriActionKind.Open, "lc2mm open parse failed");

    Assert(Lc2ProtocolService.ParseUrl("http://install/github/a/b") == null, "Non-lc2mm scheme must be rejected");
    Assert(Lc2ProtocolService.ParseUrl("lc2mm://install/github/../evil") == null, "Path traversal must be rejected");
    Assert(Lc2ProtocolService.ParseUrl("lc2mm://install/nexus/abc") == null, "Non-numeric modId must be rejected");

    Assert(Lc2ProtocolService.BuildGitHubInstallLink("https://github.com/King1309773/LC2ArmorHud") == "lc2mm://install/github/King1309773/LC2ArmorHud",
        "BuildGitHubInstallLink failed");
    Assert(Lc2ProtocolService.BuildNexusInstallLink(42) == "lc2mm://install/nexus/42",
        "BuildNexusInstallLink failed");

    // Preset export with GitHubRepo -> lc2mm://preset/ -> parse back -> import matching & missing GitHub mod
    var gameDir = CreateMockGameDir(tempRoot, "MockGame_Lc2Share");
    var pluginsDir = PluginManagerService.GetPluginsDir(gameDir);
    Directory.CreateDirectory(pluginsDir);
    File.WriteAllText(Path.Combine(pluginsDir, "LocalGh.dll"), "LOCAL_GH");

    var settings = new AppSettings
    {
        GameDirectory = gameDir,
        InstalledMods = new List<InstalledModRecord>
        {
            new() { Name = "LocalGH", Version = "1.0.0", GitHubRepo = "owner/local-gh", PluginKeys = new() { "LocalGh.dll" } },
            new() { Name = "RemoteGH", Version = "2.0.0", GitHubRepo = "owner/remote-gh", PluginKeys = new() { "RemoteGh.dll" } }
        }
    };
    var preset = new ModPreset { Name = "联机 GitHub 方案", EnabledPluginKeys = new() { "LocalGh.dll", "RemoteGh.dll" } };

    var shareCode = PresetShareService.ExportToShareCode(preset, settings, gameDir);
    var link = Lc2ProtocolService.BuildPresetLink(shareCode);
    Assert(link.StartsWith("lc2mm://preset/", StringComparison.Ordinal), "Preset link prefix mismatch");
    var b64Part = link["lc2mm://preset/".Length..];
    Assert(b64Part.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_'), "Preset link must be URL-safe base64url");

    var parsedAction = Lc2ProtocolService.ParseUrl(link);
    Assert(parsedAction != null && parsedAction.Kind == Lc2UriActionKind.ImportPreset && parsedAction.ShareCode!.StartsWith("LC2P:"),
        "Preset link decode failed");

    var payload = PresetShareService.ParseExportOrShareCode(parsedAction!.ShareCode!);
    Assert(payload.Mods.Any(m => m.GitHubRepo == "owner/local-gh") && payload.Mods.Any(m => m.GitHubRepo == "owner/remote-gh"),
        "Preset payload must retain GitHubRepo");

    var (imported, missing) = PresetShareService.ImportPayload(payload, settings, gameDir);
    Assert(imported.EnabledPluginKeys.Contains("LocalGh.dll"), "Tracked GitHub mod should match local plugin");
    Assert(missing.Count == 1 && missing[0].GitHubRepo == "owner/remote-gh", "Missing GitHub mod should preserve GitHubRepo");
}

static void TestSaveBackupAndSafeRestore(string tempRoot)
{
    var mockLocalLow = Path.Combine(tempRoot, "MockLocalLow", "GameData");
    var mockSteamRoot = Path.Combine(tempRoot, "MockSteam");
    var mockSteamRemote = Path.Combine(mockSteamRoot, "userdata", "123456", "2445690", "remote");
    var backupsDir = Path.Combine(tempRoot, "SaveBackups");

    Directory.CreateDirectory(mockLocalLow);
    Directory.CreateDirectory(mockSteamRemote);

    var localSave = Path.Combine(mockLocalLow, "SaveData_0");
    var steamSave = Path.Combine(mockSteamRemote, "SaveData_0");
    File.WriteAllText(localSave, "ORIGINAL_LOCAL_SAVE");
    File.WriteAllText(steamSave, "ORIGINAL_STEAM_SAVE");

    var loc = SaveBackupService.DiscoverSaveLocations(null, mockLocalLow, new[] { mockSteamRoot });
    Assert(loc.HasLocalLow && loc.SteamUserDirs.ContainsKey("123456") && loc.TotalFiles == 2,
        $"Save discovery mismatch: hasLocal={loc.HasLocalLow}, files={loc.TotalFiles}");

    var backup = SaveBackupService.CreateBackup(backupsDir, null, note: "UnitTest", fileTag: "manual", mockLocalLow, new[] { mockSteamRoot });
    Assert(File.Exists(backup.ZipPath) && backup.FileCount == 2 && backup.SteamAccountCount == 1,
        "Backup zip creation mismatch");

    using (var z = ZipFile.OpenRead(backup.ZipPath))
    {
        Assert(z.GetEntry("backup_meta.json") != null, "backup_meta.json missing");
        Assert(z.GetEntry("LocalLow/GameData/SaveData_0") != null, "LocalLow entry missing");
        Assert(z.GetEntry("SteamCloud/123456/remote/SaveData_0") != null, "SteamCloud entry missing");
    }

    // Corrupt both saves, then restore safely
    File.WriteAllText(localSave, "CORRUPTED_LOCAL");
    File.WriteAllText(steamSave, "CORRUPTED_STEAM");

    var restore = SaveBackupService.RestoreBackup(
        backup.ZipPath,
        backupsDir,
        null,
        ignoreGameRunningCheck: true,
        localLowDirOverride: mockLocalLow,
        steamRootsOverride: new[] { mockSteamRoot });

    Assert(restore.RestoredFileCount == 2 && restore.RestoredLocalLow && restore.RestoredSteamAccounts.Contains("123456"),
        "Restore result mismatch");
    Assert(File.ReadAllText(localSave) == "ORIGINAL_LOCAL_SAVE", "Local save not restored");
    Assert(File.ReadAllText(steamSave) == "ORIGINAL_STEAM_SAVE", "Steam save not restored");
    Assert(!string.IsNullOrEmpty(restore.SafetyBackupPath) && File.Exists(restore.SafetyBackupPath) &&
           Path.GetFileName(restore.SafetyBackupPath).Contains("pre_restore"),
        "Auto pre_restore safety backup missing");

    // Malicious Zip Slip backup must be blocked without writing outside target
    var evilZip = Path.Combine(tempRoot, "evil_save.zip");
    using (var z = ZipFile.Open(evilZip, ZipArchiveMode.Create))
    {
        AddZipText(z, "LocalLow/GameData/../../evil.txt", "PWNED");
    }
    bool blocked = false;
    try
    {
        SaveBackupService.RestoreBackup(evilZip, backupsDir, null, ignoreGameRunningCheck: true, mockLocalLow, new[] { mockSteamRoot });
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains("Zip Slip"))
    {
        blocked = true;
    }
    Assert(blocked, "Malicious save zip must be blocked");
    Assert(!File.Exists(Path.Combine(tempRoot, "MockLocalLow", "evil.txt")) &&
           !File.Exists(Path.Combine(tempRoot, "evil.txt")), "Zip Slip must not write outside target");
}

static void AddZipText(ZipArchive zip, string entryName, string content)
{
    var entry = zip.CreateEntry(entryName);
    using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
    writer.Write(content);
}

static void TestStandardManifestIconAndSchemas(string tempRoot)
{
    // 1. Parse standard Thunderstore / r2modman manifest.json (infers GitHub author from website_url)
    var tsJson = """
        {
          "name": "TsSampleHud",
          "version_number": "1.4.2",
          "website_url": "https://github.com/SampleAuthor/TsSampleHud",
          "description": "Thunderstore compatible HUD overlay for Lost Castle 2.",
          "dependencies": [
            "BepInEx-BepInExPack_IL2CPP-6.0.794",
            "baixiaoxiao831-LC2_ModSettings-0.1.11"
          ]
        }
        """;
    var ts = ModManifestService.TryParseStandardManifestJson(tsJson);
    Assert(ts != null, "Thunderstore manifest.json should parse");
    Assert(ts!.Name == "TsSampleHud" && ts.Version == "1.4.2", "Name/version mismatch");
    Assert(ts.Author == "SampleAuthor", $"Expected inferred author SampleAuthor, got '{ts.Author}'");
    Assert(ts.Summary.Contains("HUD overlay"), "Description mismatch");
    Assert(ts.WebsiteUrl == "https://github.com/SampleAuthor/TsSampleHud", "WebsiteUrl mismatch");
    Assert(ts.Dependencies.Count == 2, "Dependencies count mismatch");

    // 2. Reject Chrome extension & PWA web manifests
    var chromeExt = """{ "manifest_version": 3, "name": "MyExt", "version": "1.0.0", "description": "Ext" }""";
    var pwaManifest = """{ "name": "MyPWA", "short_name": "PWA", "start_url": "/" }""";
    Assert(ModManifestService.TryParseStandardManifestJson(chromeExt) == null, "Chrome extension manifest must be ignored");
    Assert(ModManifestService.TryParseStandardManifestJson(pwaManifest) == null, "PWA manifest must be ignored");

    // 3. Thunderstore reference token parsing
    var (bk, bv, bmv) = ModManifestService.ParseReferenceToken("BepInEx-BepInExPack_IL2CPP-6.0.794");
    Assert(bk == "bepinex" && bv == "BepInEx" && bmv == "6.0.794", $"BepInEx token mismatch: {bk}/{bv}/{bmv}");
    var (tk, tv, tmv) = ModManifestService.ParseReferenceToken("baixiaoxiao831-LC2_ModSettings-0.1.11");
    Assert(tk == "thunderstore" && tv == "baixiaoxiao831-LC2_ModSettings" && tmv == "0.1.11", $"TS dep token mismatch: {tk}/{tv}/{tmv}");

    // 4. Priority: lc2mod.json overrides manifest.json; manifest.json + icon.png work when alone
    var bothDir = Path.Combine(tempRoot, "BothManifests");
    Directory.CreateDirectory(bothDir);
    File.WriteAllText(Path.Combine(bothDir, "lc2mod.json"), """{ "schema": 1, "name": "FromLc2", "name_zh": "来自 lc2mod" }""");
    File.WriteAllText(Path.Combine(bothDir, "manifest.json"), tsJson);
    var preferred = ModManifestService.FindAndParseInDirectory(bothDir);
    Assert(preferred != null && preferred.Name == "FromLc2", "lc2mod.json must take priority over manifest.json");

    var stdOnlyDir = Path.Combine(tempRoot, "StdManifestOnly");
    Directory.CreateDirectory(stdOnlyDir);
    File.WriteAllText(Path.Combine(stdOnlyDir, "manifest.json"), tsJson);
    var fakePng = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00 };
    File.WriteAllBytes(Path.Combine(stdOnlyDir, "icon.png"), fakePng);
    var fallback = ModManifestService.FindAndParseInDirectory(stdOnlyDir);
    Assert(fallback != null && fallback.Name == "TsSampleHud", "manifest.json fallback failed");
    var foundIcon = ModManifestService.FindIconInDirectory(stdOnlyDir, fallback);
    Assert(!string.IsNullOrEmpty(foundIcon) && File.Exists(foundIcon), "icon.png discovery failed");

    // 5. Import Thunderstore zip with icon.png -> caches icon locally & populates record metadata
    var gameDir = CreateMockGameDir(tempRoot, "TsGame");
    Directory.CreateDirectory(Path.Combine(gameDir, "BepInEx", "core"));
    File.WriteAllText(Path.Combine(gameDir, "winhttp.dll"), "WINHTTP");
    File.WriteAllText(Path.Combine(gameDir, "doorstop_config.ini"), "enabled=true");
    File.WriteAllText(Path.Combine(gameDir, "BepInEx", "core", "BepInEx.Unity.IL2CPP.dll"), "CORE");

    var tsZip = Path.Combine(tempRoot, "TsSampleHud-1.4.2.zip");
    using (var zip = ZipFile.Open(tsZip, ZipArchiveMode.Create))
    {
        AddZipText(zip, "manifest.json", tsJson);
        var iconEntry = zip.CreateEntry("icon.png");
        using (var s = iconEntry.Open()) s.Write(fakePng, 0, fakePng.Length);
        AddZipText(zip, "BepInEx/plugins/TsHud/TsHud.dll", "FAKE_TS_DLL");
    }

    var thumbsDir = Path.Combine(tempRoot, "thumbs_cache");
    var settings = new AppSettings { GameDirectory = gameDir };
    var outcome = PluginManagerService.ImportPackageWithTracking(tsZip, gameDir, settings, nexusMeta: null, thumbsCacheDir: thumbsDir);
    Assert(outcome.Record != null, "Import outcome record missing");
    Assert(outcome.Record!.Name == "TsSampleHud", $"Expected TsSampleHud, got {outcome.Record.Name}");
    Assert(outcome.Record.Version == "1.4.2", $"Expected 1.4.2, got {outcome.Record.Version}");
    Assert(outcome.Record.Author == "SampleAuthor", $"Expected SampleAuthor, got {outcome.Record.Author}");
    Assert(outcome.Record.Summary.Contains("HUD overlay"), "Record summary missing");
    Assert(outcome.Record.Manifest?.Name == "TsSampleHud", "Record manifest missing");
    Assert(!string.IsNullOrWhiteSpace(outcome.Record.PictureUrl) && File.Exists(outcome.Record.PictureUrl), "Local icon.png must be cached before tempDir cleanup");

    // 6. CompatibilityCheckService ignores BepInEx pack token, warns on missing TS dep, clears when enabled
    var reportMissing = CompatibilityCheckService.Analyze(gameDir, settings);
    Assert(!reportMissing.Issues.Any(i => i.Title.Contains("BepInExPack")), "BepInEx-BepInExPack_IL2CPP must not be flagged as missing plugin");
    Assert(reportMissing.Issues.Any(i => i.Category == "依赖关系" && i.Title.Contains("LC2_ModSettings")), "Missing Thunderstore dependency should trigger warning");

    // 7. ModCatalogService.GetKnownDependencies enriches BepInEx version and reports missing TS dep
    var depsMissing = ModCatalogService.GetKnownDependencies(null, null, Path.Combine(PluginManagerService.GetPluginsDir(gameDir), "TsHud", "TsHud.dll"), gameDir, settings, Array.Empty<OnlineModInfo>());
    var bepRow = depsMissing.FirstOrDefault(d => d.Name.StartsWith("BepInEx 6", StringComparison.OrdinalIgnoreCase));
    Assert(bepRow != null && bepRow.Detail.Contains("6.0.794"), $"BepInEx dep row should mention 6.0.794, got '{bepRow?.Detail}'");
    var tsDepRow = depsMissing.FirstOrDefault(d => d.Name.Contains("LC2_ModSettings", StringComparison.OrdinalIgnoreCase));
    Assert(tsDepRow != null && !tsDepRow.IsInstalled, "LC2_ModSettings should show as missing before install");

    // Install LC2ModSettings.dll -> both CompatibilityCheckService and ModCatalogService see it as satisfied
    File.WriteAllText(Path.Combine(PluginManagerService.GetPluginsDir(gameDir), "LC2ModSettings.dll"), "FAKE_MS");
    var reportSatisfied = CompatibilityCheckService.Analyze(gameDir, settings);
    Assert(!reportSatisfied.Issues.Any(i => i.Title.Contains("LC2_ModSettings")), "Enabled LC2ModSettings.dll must satisfy Thunderstore dependency");
    var depsSatisfied = ModCatalogService.GetKnownDependencies(null, null, Path.Combine(PluginManagerService.GetPluginsDir(gameDir), "TsHud", "TsHud.dll"), gameDir, settings, Array.Empty<OnlineModInfo>());
    Assert(depsSatisfied.First(d => d.Name.Contains("LC2_ModSettings", StringComparison.OrdinalIgnoreCase)).IsInstalled, "LC2_ModSettings dep row should be marked installed");

    // 8. Validate JSON Schemas and registry/mods.json
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    string? repoRoot = null;
    for (int i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "schemas", "lc2mod.schema.json")))
        {
            repoRoot = dir.FullName;
            break;
        }
    }
    Assert(repoRoot != null, "Could not locate repository schemas folder");
    foreach (var relPath in new[] { "schemas/lc2mod.schema.json", "schemas/registry.schema.json", "registry/mods.json" })
    {
        var abs = Path.Combine(repoRoot!, relPath.Replace('/', Path.DirectorySeparatorChar));
        Assert(File.Exists(abs), $"Missing file: {relPath}");
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(abs));
        Assert(doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object, $"Expected JSON object in {relPath}");
    }
    var regJson = File.ReadAllText(Path.Combine(repoRoot!, "registry", "mods.json"));
    Assert(regJson.Contains("\"$schema\""), "registry/mods.json should declare $schema");
    Assert(RegistryService.ParseRegistryJson(regJson).Count >= 6, "registry/mods.json should still parse >= 6 mods");
}

static void TestReadOnlySettingsService(string tempRoot)
{
    var stateRoot = Path.Combine(tempRoot, "ReadOnlyState");
    var paths = new AppPaths(stateRoot);
    var writable = new SettingsService(paths, readOnly: false);
    var initial = new AppSettings { UiLanguage = "zh-CN", GameDirectory = @"C:\MockGame" };
    writable.Save(initial);
    Assert(File.Exists(paths.SettingsFile), "Writable SettingsService must create state.json");
    var beforeContent = File.ReadAllText(paths.SettingsFile);

    var ro = new SettingsService(paths, readOnly: true);
    var modified = ro.Load();
    modified.UiLanguage = "en-US";
    modified.TranslateDescriptions = false;
    ro.Save(modified);

    var afterContent = File.ReadAllText(paths.SettingsFile);
    Assert(afterContent == beforeContent, "Read-only SettingsService.Save must not modify state.json");

    var emptyRoot = Path.Combine(tempRoot, "ReadOnlyEmptyState");
    var emptyPaths = new AppPaths(emptyRoot);
    var emptyRo = new SettingsService(emptyPaths, readOnly: true);
    emptyRo.Save(new AppSettings { UiLanguage = "en-US" });
    Assert(!File.Exists(emptyPaths.SettingsFile), "Read-only SettingsService.Save must not create state.json");
}
