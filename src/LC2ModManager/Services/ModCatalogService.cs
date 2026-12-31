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
        2, 5, 7, 10, 13, 23, 27, 28, 30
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
        if (mod.Manifest != null)
        {
            var tokens = mod.Manifest.GetAllCategoryTokens();
            if (tokens.Count > 0)
            {
                return tokens.Contains("gameplay") || tokens.Contains("balance") || tokens.Contains("cheat");
            }
        }

        if (!mod.IsGitHub && mod.ModId is 31 or 32 or 33) return false;
        if (!mod.IsGitHub && GameplayNexusIds.Contains(mod.ModId)) return true;
        if (mod.IsGitHub && GameplayGitHubRepos.Contains(mod.GitHubRepo)) return true;

        var blob = $"{mod.Name} {mod.Summary}".ToLowerInvariant();
        return GameplayKeywords.Any(k => blob.Contains(k, StringComparison.Ordinal));
    }

    public static bool IsCoopSafeClientOnly(OnlineModInfo mod)
    {
        if (mod.Manifest?.CoopSafe is bool declaredSafe) return declaredSafe;
        if (mod.Manifest != null)
        {
            var tokens = mod.Manifest.GetAllCategoryTokens();
            if (tokens.Contains("coop-safe") || tokens.Contains("coop") || tokens.Contains("multiplayer"))
                return true;
        }

        if (IsForeignLanguagePack(mod)) return false;
        if (!mod.IsGitHub && mod.ModId == 24) return false; // Special K external pack
        return !IsGameplayMod(mod);
    }

    public static HashSet<OnlineModCategory> ClassifyCategories(OnlineModInfo mod)
    {
        var cats = new HashSet<OnlineModCategory>();

        if (mod.Manifest != null)
        {
            var tokens = mod.Manifest.GetAllCategoryTokens();
            foreach (var tok in tokens)
            {
                switch (tok)
                {
                    case "hud":
                    case "ui":
                        cats.Add(OnlineModCategory.HudUi);
                        break;
                    case "gameplay":
                    case "balance":
                    case "cheat":
                        cats.Add(OnlineModCategory.Gameplay);
                        break;
                    case "coop":
                    case "coop-safe":
                    case "multiplayer":
                        cats.Add(OnlineModCategory.CoopSafe);
                        break;
                    case "tool":
                    case "lib":
                    case "library":
                    case "framework":
                        cats.Add(OnlineModCategory.ToolLib);
                        break;
                    case "visual":
                    case "skin":
                    case "font":
                    case "audio":
                    case "texture":
                        cats.Add(OnlineModCategory.Visual);
                        break;
                }
            }

            if (mod.Manifest.CoopSafe == true) cats.Add(OnlineModCategory.CoopSafe);
            else if (mod.Manifest.CoopSafe == false) cats.Remove(OnlineModCategory.CoopSafe);

            if (cats.Count > 0) return cats;
        }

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
        if (nexusModId is 31 or 33)
        {
            bool hasModSettings = isModInstalled(32, "baixiaoxiao831/LC2-ModSettings", "LC2ModSettings");
            bool hasCatalog32 = catalog.Any(m => !m.IsGitHub && m.ModId == 32);
            string missingDetail = nexusModId == 31
                ? LocalizationService.T("可选搭配：安装后可在游戏内设置菜单调整显示与过滤选项", "Optional: install to adjust display/filter options in-game")
                : LocalizationService.T("可选搭配：安装后可在游戏内设置菜单可视化调整 DPS 面板", "Optional: install to configure the DPS panel in-game");

            items.Add(new ModDependencyItem
            {
                Name = LocalizationService.T("LC2 ModSettings（可选）", "LC2 ModSettings (Optional)"),
                Detail = hasModSettings
                    ? LocalizationService.T("已安装，可在游戏内设置菜单中调整选项", "Installed — configurable via in-game Mod Settings menu")
                    : missingDetail,
                IsInstalled = hasModSettings,
                IsOptionalOrExternal = true,
                ActionTargetType = hasModSettings ? "None" : (hasCatalog32 ? "Nexus" : "None"),
                ActionTarget = hasCatalog32 ? "32" : string.Empty
            });
        }

        var pluginFileName = string.IsNullOrWhiteSpace(pluginFilePath) ? string.Empty : Path.GetFileName(pluginFilePath);
        bool isHexAddon = pluginFileName.Contains("海克斯锻体附属", StringComparison.OrdinalIgnoreCase)
                       || pluginFileName.Contains("海克斯科技附属", StringComparison.OrdinalIgnoreCase);
        if (isHexAddon)
        {
            bool hasCore = settings.InstalledMods.Any(r =>
                    r.NexusModId == 28 ||
                    string.Equals(r.GitHubRepo, "2231825198/-", StringComparison.OrdinalIgnoreCase))
                || plugins.Any(p =>
                    Path.GetFileName(p.RelativeKey).Equals("海克斯锻体.dll", StringComparison.OrdinalIgnoreCase));

            bool hasCatalog28 = catalog.Any(m => !m.IsGitHub && m.ModId == 28);
            items.Add(new ModDependencyItem
            {
                Name = LocalizationService.T("海克斯锻体（核心本体）", "Hextech Body Tempering (Core)"),
                Detail = hasCore
                    ? LocalizationService.T("已安装核心本体", "Core mod installed")
                    : LocalizationService.T("此扩展模块需要核心本体支持", "Required core mod for this add-on"),
                IsInstalled = hasCore,
                ActionTargetType = hasCore ? "None" : (hasCatalog28 ? "Nexus" : "GitHub"),
                ActionTarget = hasCatalog28 ? "28" : "2231825198/-"
            });
        }

        var catalogModName = nexusModId.HasValue
            ? catalog.FirstOrDefault(m => !m.IsGitHub && m.ModId == nexusModId.Value)?.Name ?? string.Empty
            : string.Empty;
        bool isUnityExplorer = pluginFileName.Contains("UnityExplorer", StringComparison.OrdinalIgnoreCase)
                            || catalogModName.Contains("UnityExplorer", StringComparison.OrdinalIgnoreCase);
        if (isUnityExplorer)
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

        // 3. Manifest-declared dependencies (from lc2mod.json in catalog, tracked record, or adjacent plugin folder)
        Lc2ModManifest? manifest = null;
        if (!string.IsNullOrWhiteSpace(gitHubRepo))
        {
            manifest = catalog.FirstOrDefault(m =>
                string.Equals(m.GitHubRepo, gitHubRepo, StringComparison.OrdinalIgnoreCase))?.Manifest
                ?? settings.InstalledMods.FirstOrDefault(r =>
                string.Equals(r.GitHubRepo, gitHubRepo, StringComparison.OrdinalIgnoreCase))?.Manifest;
        }
        if (manifest == null && nexusModId.HasValue)
        {
            manifest = catalog.FirstOrDefault(m => !m.IsGitHub && m.ModId == nexusModId.Value)?.Manifest
                ?? settings.InstalledMods.FirstOrDefault(r => r.NexusModId == nexusModId.Value)?.Manifest;
        }
        if (manifest == null && !string.IsNullOrWhiteSpace(pluginFilePath))
        {
            if (!string.IsNullOrWhiteSpace(gameDir))
            {
                try
                {
                    var pluginsDir = PluginManagerService.GetPluginsDir(gameDir);
                    var rel = Path.GetRelativePath(pluginsDir, pluginFilePath).Replace('\\', '/');
                    if (rel.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
                        rel = rel[..^".disabled".Length];
                    if (!rel.StartsWith("..", StringComparison.Ordinal))
                    {
                        manifest = settings.InstalledMods.FirstOrDefault(r =>
                            r.Manifest != null &&
                            r.PluginKeys.Contains(rel, StringComparer.OrdinalIgnoreCase))?.Manifest;
                    }
                }
                catch { }
            }

            manifest ??= ModManifestService.FindAdjacentToPlugin(pluginFilePath);
        }

        if (manifest?.Dependencies != null && manifest.Dependencies.Count > 0)
        {
            foreach (var rawDep in manifest.Dependencies)
            {
                var (kind, val, minVer) = ModManifestService.ParseReferenceToken(rawDep);
                if (string.IsNullOrWhiteSpace(val)) continue;

                if (kind == "bepinex")
                {
                    var bepItem = items.FirstOrDefault(i => i.ActionTarget == "BepInEx" || i.Name.StartsWith("BepInEx", StringComparison.OrdinalIgnoreCase));
                    if (bepItem != null && !string.IsNullOrWhiteSpace(minVer) && !bepItem.Detail.Contains(minVer, StringComparison.OrdinalIgnoreCase))
                    {
                        bepItem.Detail += LocalizationService.T($"（建议 ≥ {minVer}）", $" (recommended >= {minVer})");
                    }
                    continue;
                }

                if (kind == "github")
                {
                    if (items.Any(i => i.ActionTarget.Equals(val, StringComparison.OrdinalIgnoreCase) || i.Name.Equals(val, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    bool installed = settings.InstalledMods.Any(r =>
                        string.Equals(r.GitHubRepo, val, StringComparison.OrdinalIgnoreCase))
                        || plugins.Any(p => p.RelativeKey.Contains(val.Split('/').Last(), StringComparison.OrdinalIgnoreCase));

                    items.Add(new ModDependencyItem
                    {
                        Name = val,
                        Detail = installed
                            ? LocalizationService.T("已安装该 GitHub 依赖模组（来自 lc2mod.json）", "GitHub dependency installed (from lc2mod.json)")
                            : LocalizationService.T("作者声明的前置依赖（GitHub 源，可一键直装）", "Declared dependency (GitHub release)"),
                        IsInstalled = installed,
                        ActionTargetType = installed ? "None" : "GitHub",
                        ActionTarget = val
                    });
                    continue;
                }

                if (kind == "nexus" && int.TryParse(val, out var nxId))
                {
                    if (items.Any(i => i.ActionTarget == val)) continue;
                    bool installed = isModInstalled(nxId);
                    var catMod = catalog.FirstOrDefault(m => !m.IsGitHub && m.ModId == nxId);
                    items.Add(new ModDependencyItem
                    {
                        Name = catMod?.Name ?? $"Nexus #{nxId}",
                        Detail = installed
                            ? LocalizationService.T("已安装该 Nexus 依赖模组（来自 lc2mod.json）", "Nexus dependency installed (from lc2mod.json)")
                            : LocalizationService.T("作者声明的前置依赖（Nexus 源）", "Declared dependency (Nexus Mods)"),
                        IsInstalled = installed,
                        ActionTargetType = installed ? "None" : "Nexus",
                        ActionTarget = val
                    });
                    continue;
                }

                if (kind == "thunderstore")
                {
                    var idx = val.IndexOf('-');
                    var pkgName = idx >= 0 && idx + 1 < val.Length ? val[(idx + 1)..] : val;
                    var normPkg = ModManifestService.NormalizePackageMatchKey(pkgName);
                    if (string.IsNullOrEmpty(normPkg)) continue;

                    static bool NormMatch(string candidate, string target)
                    {
                        if (string.IsNullOrEmpty(candidate) || string.IsNullOrEmpty(target)) return false;
                        if (candidate.Contains(target, StringComparison.Ordinal)) return true;
                        return candidate.Length >= 4 && target.Contains(candidate, StringComparison.Ordinal);
                    }

                    bool installed = settings.InstalledMods.Any(r =>
                        NormMatch(ModManifestService.NormalizePackageMatchKey(r.Name), normPkg) ||
                        NormMatch(ModManifestService.NormalizePackageMatchKey(r.Manifest?.Name), normPkg) ||
                        NormMatch(ModManifestService.NormalizePackageMatchKey(r.Manifest?.Id), normPkg) ||
                        (!string.IsNullOrWhiteSpace(r.GitHubRepo) &&
                         NormMatch(ModManifestService.NormalizePackageMatchKey(r.GitHubRepo.Split('/').LastOrDefault()), normPkg)) ||
                        r.PluginKeys.Any(k => NormMatch(
                            ModManifestService.NormalizePackageMatchKey(Path.GetFileNameWithoutExtension(k)), normPkg)))
                        || plugins.Any(p =>
                            NormMatch(ModManifestService.NormalizePackageMatchKey(p.DisplayName), normPkg) ||
                            NormMatch(ModManifestService.NormalizePackageMatchKey(Path.GetFileNameWithoutExtension(p.RelativeKey)), normPkg));

                    var catMod = catalog.FirstOrDefault(m =>
                        NormMatch(ModManifestService.NormalizePackageMatchKey(m.Name), normPkg) ||
                        (m.IsGitHub && NormMatch(
                            ModManifestService.NormalizePackageMatchKey(m.GitHubRepo.Split('/').LastOrDefault()), normPkg)));

                    string displayName = catMod?.Name ?? val;
                    if (items.Any(i => i.Name.Equals(displayName, StringComparison.OrdinalIgnoreCase) ||
                                       i.Name.Equals(val, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    string actionType = "None";
                    string actionTarget = string.Empty;
                    if (!installed && catMod != null)
                    {
                        actionType = catMod.IsGitHub ? "GitHub" : "Nexus";
                        actionTarget = catMod.IsGitHub ? catMod.GitHubRepo : catMod.ModId.ToString();
                    }

                    string verSuffix = !string.IsNullOrWhiteSpace(minVer)
                        ? LocalizationService.T($"（建议 ≥ {minVer}）", $" (>= {minVer})")
                        : string.Empty;

                    items.Add(new ModDependencyItem
                    {
                        Name = displayName,
                        Detail = installed
                            ? LocalizationService.T($"已安装该依赖模组{verSuffix}", $"Dependency installed{verSuffix}")
                            : LocalizationService.T($"清单声明的前置依赖{verSuffix}", $"Declared manifest dependency{verSuffix}"),
                        IsInstalled = installed,
                        ActionTargetType = actionType,
                        ActionTarget = actionTarget
                    });
                    continue;
                }

                if (!items.Any(i => i.Name.Equals(val, StringComparison.OrdinalIgnoreCase)))
                {
                    bool found = plugins.Any(p =>
                        p.Enabled &&
                        (p.RelativeKey.Contains(val, StringComparison.OrdinalIgnoreCase) ||
                         CompatibilityCheckService.InspectAssembly(p.FullPath, p.RelativeKey, p.Enabled)
                             .BepInPlugins.Any(pl => pl.Guid.Equals(val, StringComparison.OrdinalIgnoreCase))));

                    items.Add(new ModDependencyItem
                    {
                        Name = val,
                        Detail = found
                            ? LocalizationService.T("已检测到匹配的依赖插件（来自 lc2mod.json）", "Matching dependency enabled (from lc2mod.json)")
                            : LocalizationService.T("作者在 lc2mod.json 声明的前置依赖", "Dependency declared in lc2mod.json"),
                        IsInstalled = found,
                        ActionTargetType = "None"
                    });
                }
            }
        }

        // 4. PE [BepInDependency] inspection for installed plugins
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
