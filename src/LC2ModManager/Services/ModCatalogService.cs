using LC2ModManager.Models;

namespace LC2ModManager.Services;

public enum OnlineModCategory
{
    All,
    HudUi,
    Gameplay,
    CoopSafe,
    ToolLib,
    Visual
}

public sealed class ModDependencyItem
{
    public string Name { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public bool IsInstalled { get; set; }
    public bool IsOptionalOrExternal { get; set; }
    public string ActionTargetType { get; set; } = "None"; // None, BepInEx, Nexus, GitHub
    public string ActionTarget { get; set; } = string.Empty;
}

public static class ModCatalogService
{
    private static readonly HashSet<int> ForeignLanguageNexusIds = new()
    {
        1, 3, 4, 6, 9, 20
    };

    private static readonly string[] ForeignLangKeywords =
    {
        "español", "espanol", "castellano", "spanish",
        "português", "portugues", "portuguese", "brazilian", "brasil",
        "italiano", "italian", "thai", "ภาษาไทย", "泰语",
        "русский", "russian", "français", "french", "한국어", "korean", "日本語", "japanese"
    };

    private static readonly HashSet<int> GameplayNexusIds = new()
    {
        2, 5, 7, 10, 13, 23, 27, 28, 30, 31, 32, 33
    };

    private static readonly HashSet<string> GameplayGitHubRepos = new(StringComparer.OrdinalIgnoreCase)
    {
        "2231825198/-",
        "lawrenceujgk80-sketch/CastleSolo",
        "lluu-frost/LC2-FreeRefresh",
        "Kagarinokirie1/LC2AutoWhirlwindMonitor"
    };

    private static readonly string[] GameplayKeywords =
    {
        "blackmarket", "black market", "黑市",
        "hextech", "hexbody", "海克斯",
        "freerefresh", "免费刷新",
        "castlesolo", "whirlwind", "旋风斩",
        "spawner", "cooldown", "infinite", "无限",
        "exp", "rpg", "damage", "cheat", "trainer"
    };

    private static readonly string[] HudUiKeywords =
    {
        "hud", "dps", "armor", "护甲", "lootlens", "宝藏", "ui", "meter", "overlay", "panel", "面板"
    };

    private static readonly string[] ToolLibKeywords =
    {
        "modsettings", "explorer", "universelib", "toolbox", "工具箱", "library", "lib", "fix", "修复", "bepinex", "coop", "multiplayer", "room"
    };

    private static readonly string[] VisualKeywords =
    {
        "kingdom hearts", "texture", "skin", "retexture", "外观", "材质", "sound", "audio", "music", "音效", "语音"
    };

    public static bool IsForeignLanguagePack(OnlineModInfo mod)
    {
        if (!mod.IsGitHub && ForeignLanguageNexusIds.Contains(mod.ModId)) return true;

        var blob = $"{mod.Name} {mod.Summary}".ToLowerInvariant();
        if (ForeignLangKeywords.Any(k => blob.Contains(k, StringComparison.Ordinal)))
        {
            return true;
        }
        return false;
    }

    public static bool IsGameplayMod(OnlineModInfo mod)
    {
        if (!mod.IsGitHub && GameplayNexusIds.Contains(mod.ModId)) return true;
        if (mod.IsGitHub && GameplayGitHubRepos.Contains(mod.GitHubRepo)) return true;

        var blob = $"{mod.Name} {mod.Summary}".ToLowerInvariant();
        return GameplayKeywords.Any(k => blob.Contains(k, StringComparison.Ordinal));
    }

    public static bool IsCoopSafeClientOnly(OnlineModInfo mod)
    {
        if (IsForeignLanguagePack(mod)) return false;
        if (!mod.IsGitHub && mod.ModId == 24) return false; // Special K external pack
        return !IsGameplayMod(mod);
    }

    public static HashSet<OnlineModCategory> ClassifyCategories(OnlineModInfo mod)
    {
        var cats = new HashSet<OnlineModCategory>();
        var blob = $"{mod.Name} {mod.Summary}".ToLowerInvariant();

        if (IsGameplayMod(mod)) cats.Add(OnlineModCategory.Gameplay);
        if (IsCoopSafeClientOnly(mod)) cats.Add(OnlineModCategory.CoopSafe);

        if (mod.GitHubRepo.Equals("King1309773/LC2ArmorHud", StringComparison.OrdinalIgnoreCase) ||
            HudUiKeywords.Any(k => blob.Contains(k, StringComparison.Ordinal)))
        {
            cats.Add(OnlineModCategory.HudUi);
        }

        if ((!mod.IsGitHub && (mod.ModId == 8 || mod.ModId == 15 || mod.ModId == 23 || mod.ModId == 29)) ||
            ToolLibKeywords.Any(k => blob.Contains(k, StringComparison.Ordinal)))
        {
            cats.Add(OnlineModCategory.ToolLib);
        }

        if ((!mod.IsGitHub && mod.ModId == 24) ||
            VisualKeywords.Any(k => blob.Contains(k, StringComparison.Ordinal)))
        {
            cats.Add(OnlineModCategory.Visual);
        }

        return cats;
    }

    public static bool MatchesCategory(OnlineModInfo mod, OnlineModCategory category)
    {
        if (category == OnlineModCategory.All) return true;
        return ClassifyCategories(mod).Contains(category);
    }

    public static double ComputeTrendingScore(OnlineModInfo mod, DateTime? now = null)
    {
        var refNow = now ?? DateTime.Now;
        double days = mod.UpdatedAt == default ? 180.0 : Math.Max(0, (refNow - mod.UpdatedAt).TotalDays);
        double pop = Math.Log10(Math.Max(0, mod.Downloads) + 1) * 1.4
                   + Math.Log10(Math.Max(0, mod.Endorsements) * 10 + 1);
        return (pop + 0.5) / (1.0 + days / 45.0);
    }

    public static List<string> GetDisplayTags(OnlineModInfo mod)
    {
        var tags = new List<string>();
        var cats = ClassifyCategories(mod);
        if (cats.Contains(OnlineModCategory.CoopSafe))
            tags.Add(LocalizationService.T("联机安全", "Co-op Safe"));
        if (cats.Contains(OnlineModCategory.HudUi))
            tags.Add(LocalizationService.T("界面 / HUD", "HUD / UI"));
        if (cats.Contains(OnlineModCategory.Gameplay))
            tags.Add(LocalizationService.T("玩法 / 数值", "Gameplay"));
        if (cats.Contains(OnlineModCategory.ToolLib))
            tags.Add(LocalizationService.T("工具 / 前置", "Tool / Lib"));
        if (cats.Contains(OnlineModCategory.Visual))
            tags.Add(LocalizationService.T("外观 / 材质", "Visual"));
        if (IsForeignLanguagePack(mod))
            tags.Add(LocalizationService.T("外语包", "Language Pack"));
        return tags;
    }

    public static List<ModDependencyItem> GetKnownDependencies(
        int? nexusModId,
        string? gitHubRepo,
        string? pluginFilePath,
        string gameDir,
        AppSettings settings,
        IReadOnlyList<OnlineModInfo> catalog)
    {
        var items = new List<ModDependencyItem>();
        var gameStatus = GameLocator.InspectGameDirectory(gameDir);
        var plugins = GameLocator.ValidateGameDirectory(gameDir)
            ? PluginManagerService.ScanPlugins(gameDir)
            : new List<PluginModItem>();

        bool isModInstalled(int targetModId, string? targetRepo = null, params string[] dllKeywords)
        {
            if (settings.InstalledMods.Any(r => r.NexusModId == targetModId ||
                (!string.IsNullOrWhiteSpace(targetRepo) && string.Equals(r.GitHubRepo, targetRepo, StringComparison.OrdinalIgnoreCase))))
            {
                return true;
            }
            return plugins.Any(p => dllKeywords.Any(k => p.RelativeKey.Contains(k, StringComparison.OrdinalIgnoreCase)));
        }

        // 1. BepInEx 6 (always required unless it's a pure Special K pack)
        if (nexusModId != 24)
        {
            items.Add(new ModDependencyItem
            {
                Name = "BepInEx 6 (Unity IL2CPP x64)",
                Detail = gameStatus.IsBepInExInstalled
                    ? LocalizationService.T("已部署在游戏目录", "Installed in game directory")
                    : LocalizationService.T("所有 BepInEx 插件的必需前置框架", "Required framework for all BepInEx plugins"),
                IsInstalled = gameStatus.IsBepInExInstalled,
                ActionTargetType = gameStatus.IsBepInExInstalled ? "None" : "BepInEx",
                ActionTarget = "BepInEx"
            });
        }

        // 2. Known LC2 mod rules
        if (nexusModId is 31 or 32 or 33)
        {
            bool hasCore = isModInstalled(28, "2231825198/-", "Hextech", "HexBody");
            items.Add(new ModDependencyItem
            {
                Name = LocalizationService.T("海克斯锻体（核心本体）", "Hextech Body Tempering (Core)"),
                Detail = hasCore
                    ? LocalizationService.T("已安装核心本体", "Core mod installed")
                    : LocalizationService.T("此扩展模块需要核心本体支持", "Required core mod for this add-on"),
                IsInstalled = hasCore,
                ActionTargetType = hasCore ? "None" : (catalog.Any(m => m.ModId == 28) ? "Nexus" : "GitHub"),
                ActionTarget = catalog.Any(m => m.ModId == 28) ? "28" : "2231825198/-"
            });
        }

        if (nexusModId == 8)
        {
            bool hasLib = plugins.Any(p => p.RelativeKey.Contains("UniverseLib", StringComparison.OrdinalIgnoreCase));
            items.Add(new ModDependencyItem
            {
                Name = "UniverseLib.IL2CPP.Interop",
                Detail = hasLib
                    ? LocalizationService.T("已检测到 UniverseLib 依赖库", "UniverseLib assembly detected")
                    : LocalizationService.T("UnityExplorer 所需的 UI 反射依赖库", "Required UI library for UnityExplorer"),
                IsInstalled = hasLib,
                ActionTargetType = "None"
            });
        }

        if (nexusModId == 24)
        {
            items.Add(new ModDependencyItem
            {
                Name = "Special K",
                Detail = LocalizationService.T("外部材质注入工具（需自行在官网/GitHub 安装）", "External texture injection tool (install manually)"),
                IsInstalled = false,
                IsOptionalOrExternal = true,
                ActionTargetType = "None"
            });
        }

        // 3. PE [BepInDependency] inspection for installed plugins
        if (!string.IsNullOrWhiteSpace(pluginFilePath) && File.Exists(pluginFilePath))
        {
            var insp = CompatibilityCheckService.InspectAssembly(pluginFilePath, Path.GetFileName(pluginFilePath), true);
            foreach (var dep in insp.BepInDependencies.Where(d => d.IsHard))
            {
                if (items.Any(i => i.Name.Equals(dep.Guid, StringComparison.OrdinalIgnoreCase)))
                    continue;

                bool found = plugins.Any(p =>
                    p.Enabled &&
                    (p.RelativeKey.Contains(dep.Guid, StringComparison.OrdinalIgnoreCase) ||
                     CompatibilityCheckService.InspectAssembly(p.FullPath, p.RelativeKey, p.Enabled)
                         .BepInPlugins.Any(pl => pl.Guid.Equals(dep.Guid, StringComparison.OrdinalIgnoreCase))));

                items.Add(new ModDependencyItem
                {
                    Name = dep.Guid,
                    Detail = found
                        ? LocalizationService.T("已检测到匹配的依赖插件", "Matching dependency plugin enabled")
                        : LocalizationService.T("硬依赖插件（未检测到启用中的对应 GUID）", "Hard dependency (GUID not found enabled)"),
                    IsInstalled = found,
                    ActionTargetType = "None"
                });
            }
        }

        return items;
    }
}
