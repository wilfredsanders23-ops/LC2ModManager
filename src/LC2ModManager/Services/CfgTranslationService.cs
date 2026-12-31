using LC2ModManager.Models;

namespace LC2ModManager.Services;

public static class CfgTranslationService
{
    private static readonly Dictionary<string, string> SectionNames = new(StringComparer.OrdinalIgnoreCase)
    {
        // BepInEx.cfg
        ["Caching"] = "缓存",
        ["Detours"] = "底层钩子",
        ["Harmony.Logger"] = "Harmony 日志",
        ["IL2CPP"] = "IL2CPP 运行时",
        ["Logging"] = "日志总控",
        ["Logging.Console"] = "控制台日志",
        ["Logging.Disk"] = "磁盘日志文件",
        ["Preloader"] = "预加载器",
        ["Preloader.Entrypoint"] = "入口点",

        // lc2.local.dps.cfg
        ["Bars"] = "血条与异常状态条",
        ["Effects"] = "暴击特效",
        ["History"] = "战斗记录",
        ["HUD"] = "DPS 面板界面",

        // lc2.local.lootlens.cfg
        ["Display"] = "显示选项",

        // Common mod sections
        ["General"] = "常规设置",
        ["Audio"] = "音频",
        ["Controls"] = "按键控制",
        ["Visual"] = "视觉特效",
        ["SummonHealth"] = "召唤物血条"
    };

    private static readonly Dictionary<string, (string Label, string Description)> EntryTranslations = new(StringComparer.OrdinalIgnoreCase)
    {
        // ==================== BepInEx.cfg ====================
        ["Caching.EnableAssemblyCache"] = (
            "启用程序集元数据缓存",
            "开启后缓存 BepInEx 发现的类型元数据，可显著加快插件与补丁器的启动发现速度。"),
        ["Detours.DetourProviderType"] = (
            "托管钩子底层驱动",
            "用于托管代码 Hook 拦截的原生底层驱动（通常保持默认 Default）。"),
        ["Harmony.Logger.LogChannels"] = (
            "监听日志通道",
            "指定要监听的 Harmony 日志通道（多个通道用英文逗号分隔）。注意：IL 通道会输出完整补丁方法，仅在排错时开启。"),
        ["IL2CPP.UpdateInteropAssemblies"] = (
            "自动更新互操作程序集",
            "当互操作程序集过期时，是否自动运行 Il2CppInterop 重新生成。关闭后游戏或框架更新时不会自动同步 `BepInEx/interop`。"),
        ["IL2CPP.UnityBaseLibrariesSource"] = (
            "Unity 基础库下载地址",
            "用于生成 Interop 程序集的 Unity 托管基础库 ZIP 下载地址，支持 {VERSION} 占位符；若 unity-libs 目录已有同名文件则优先使用本地副本。"),
        ["IL2CPP.UnhollowerDeobfuscationRegex"] = (
            "反混淆重命名正则",
            "传递给 Il2CppAssemblyUnhollower 用于重命名混淆符号的正则表达式（一般留空）。"),
        ["IL2CPP.ScanMethodRefs"] = (
            "扫描方法引用",
            "开启后 Il2CppInterop 会通过交叉引用分析死方法并生成 CallerCount 特性。"),
        ["IL2CPP.DumpDummyAssemblies"] = (
            "导出虚拟程序集",
            "开启后将 Cpp2IL 生成的虚拟程序集保存到 BepInEx/dummy 目录（仅开发调试需要）。"),
        ["IL2CPP.IL2CPPInteropAssembliesPath"] = (
            "Interop 程序集路径",
            "存放 IL2CPPInterop 程序集的目录路径，支持 {BepInEx} 与 {ProcessName} 占位符。"),
        ["IL2CPP.PreloadIL2CPPInteropAssemblies"] = (
            "启动前预加载全部 Interop",
            "在加载插件前预加载所有 Interop 程序集。部分模组可能依赖此项，但在 Unity 6 下可能引起类型格式错误导致插件加载失败。"),
        ["IL2CPP.GlobalMetadataPath"] = (
            "全局元数据文件路径",
            "IL2CPP global-metadata.dat 文件路径，支持 {BepInEx}、{ProcessName} 与 {GameDataPath} 占位符。"),
        ["Logging.UnityLogListening"] = (
            "监听 Unity 原生日志",
            "开启后将 Unity 引擎自身输出的日志一并接入 BepInEx 日志系统。"),
        ["Logging.Console.Enabled"] = (
            "开启控制台窗口",
            "启动游戏时同时打开 BepInEx 黑色控制台窗口以实时查看日志输出。"),
        ["Logging.Console.PreventClose"] = (
            "禁止关闭控制台",
            "开启后屏蔽控制台窗口的关闭按钮，防止误关导致游戏进程一同退出。"),
        ["Logging.Console.ShiftJisEncoding"] = (
            "使用 Shift-JIS 编码",
            "开启后控制台使用 Shift-JIS 编码，关闭则使用通用 UTF-8 编码（中文环境建议保持关闭）。"),
        ["Logging.Console.StandardOutType"] = (
            "标准输出重定向方式",
            "提示控制台管理器如何分配标准输出句柄（通常保持 Auto 自动）。"),
        ["Logging.Console.LogLevels"] = (
            "控制台输出日志级别",
            "指定在控制台窗口显示的日志级别（多个级别用英文逗号分隔）。"),
        ["Logging.Disk.AppendLog"] = (
            "追加写入日志",
            "开启后每次启动游戏将日志追加到现有文件末尾，而不是覆盖旧日志。"),
        ["Logging.Disk.Enabled"] = (
            "开启写入磁盘日志",
            "将日志保存到 BepInEx\\LogOutput.log，便于崩溃排查与兼容性检测。"),
        ["Logging.Disk.LogLevels"] = (
            "磁盘记录日志级别",
            "指定写入 LogOutput.log 文件的日志级别（多个级别用英文逗号分隔）。"),
        ["Logging.Disk.InstantFlushing"] = (
            "实时刷新写入磁盘",
            "每条日志立即落盘，有助于定位闪退问题，但会对性能产生一定影响。"),
        ["Logging.Disk.ConcurrentFileLimit"] = (
            "最大并发日志文件数",
            "同时多开游戏实例时允许写入的最大日志文件数量。"),
        ["Logging.Disk.WriteUnityLog"] = (
            "将 Unity 日志写入文件",
            "开启后同时把 Unity 原生日志记录进 LogOutput.log 文件。"),
        ["Preloader.HarmonyBackend"] = (
            "Harmony 补丁后端",
            "指定 Harmony 补丁使用的 MonoMod 后端（通常保持 auto 自动选择）。"),
        ["Preloader.DumpAssemblies"] = (
            "导出补丁后程序集",
            "将打过补丁的程序集导出到 BepInEx/DumpedAssemblies 目录（仅供调试）。"),
        ["Preloader.LoadDumpedAssemblies"] = (
            "从磁盘加载导出程序集",
            "从 BepInEx/DumpedAssemblies 加载程序集而非内存（仅供调试）。"),
        ["Preloader.BreakBeforeLoadAssemblies"] = (
            "加载前触发调试断点",
            "加载补丁程序集前触发 Debugger.Break()（仅供开发者调试）。"),
        ["Preloader.Entrypoint.Assembly"] = ("入口程序集", "预加载器挂载的程序集文件名。"),
        ["Preloader.Entrypoint.Type"] = ("入口类型", "预加载器挂载的目标类名。"),
        ["Preloader.Entrypoint.Method"] = ("入口方法", "预加载器挂载的目标方法名。"),

        // ==================== lc2.local.dps.cfg ====================
        ["Bars.Enabled"] = ("显示敌人状态条", "总开关：控制是否显示首领与精英怪的额外状态条。"),
        ["Bars.Boss"] = ("显示首领详情", "显示首领（Boss）的防御力、元素异常抗性与积蓄进度。"),
        ["Bars.Elite"] = ("显示精英怪详情", "显示精英怪的血量与异常积蓄状态条。"),
        ["Bars.Scale"] = ("状态条缩放倍率", "调整敌人状态条的整体显示大小。"),
        ["Bars.BossOffset"] = ("首领血条下方间距", "状态条与首领原生血条之间的像素间距。"),
        ["Bars.Imported"] = ("已导入旧配置标记", "内部标记：是否已迁移旧版状态条配置。"),
        ["Bars.Ice"] = ("显示冰冻异常", "显示冰属性异常抗性与积蓄条。"),
        ["Bars.Electric"] = ("显示感电/雷电异常", "显示雷属性异常抗性与积蓄条。"),
        ["Bars.Fire"] = ("显示灼烧/火焰异常", "显示火属性异常抗性与积蓄条。"),
        ["Bars.Poison"] = ("显示中毒异常", "显示毒属性异常抗性与积蓄条。"),
        ["Effects.CritBloom"] = ("替换本地暴击数字特效", "使用增强的自定义暴击伤害跳字特效替换原版数字。"),
        ["Effects.RuneCrit"] = ("启用三色符文暴击特效", "分别为红、绿、蓝符文启用专属暴击特效。"),
        ["Effects.CritStyle"] = ("暴击特效风格", "可选风格：1 甜心 (Sweetheart) / 2 水墨 (Ink) / 6 绯红 (Crimson)。"),
        ["History.Record"] = ("记录战斗时间轴", "保存每场战斗的伤害时间轴数据用于局内回顾。"),
        ["History.Treasures"] = ("记录宝藏拾取时间点", "在战斗回顾中记录每次获取宝藏的时间节点。"),
        ["HUD.Sources"] = ("显示伤害来源明细", "在 DPS 面板中拆分普攻、重击、符文、召唤等伤害来源。"),
        ["HUD.CritRate"] = ("显示暴击率", "在 DPS 面板中显示实时暴击率。"),
        ["HUD.IceColumn"] = ("显示冰冻占比列", "在 DPS 面板中显示冰冻异常伤害占比。"),
        ["HUD.Grip"] = ("启用拖拽缩放手柄", "允许直接在游戏内拖动 DPS 面板边角调整大小。"),
        ["HUD.Footer"] = ("显示快捷键提示栏", "在面板底部显示 F5 / F8 等操作提示。"),
        ["HUD.Scale"] = ("面板缩放大小", "DPS 面板缩放倍率，范围 0.65 到 1.5。"),
        ["HUD.Top"] = ("顶部边距（1080p）", "以 1080p 为基准的面板顶部距离。"),
        ["HUD.Right"] = ("右侧边距（1080p）", "以 1080p 为基准的面板右侧距离。"),
        ["HUD.Visible"] = ("默认显示 DPS 面板", "进入游戏后是否默认显示 DPS 面板（按 F8 随时切换）。"),
        ["HUD.StartInWholeRun"] = ("默认整局统计视图", "开启后默认显示整局累计数据（按 F5 在房间/整局间切换）。"),

        // ==================== lc2.local.lootlens.cfg ====================
        ["Display.Enabled"] = ("显示宝藏收益估算", "查看宝藏时自动显示预计伤害提升与收益分析。"),
        ["Display.Cooldown"] = ("显示隐藏内置冷却", "展示部分宝藏与符文效果的内置冷却时间。"),
        ["Display.ShowFormula"] = ("顶部显示伤害公式栏", "在屏幕顶部显示当前伤害计算公式；关闭后仍保留宝藏卡片上的估算。"),
        ["Display.Averages"] = ("显示上场战斗均值", "结合上一场战斗的命中记录展示平均收益参考。"),
        ["Display.Potion"] = ("预览未鉴定药水效果", "开启后提前显示未鉴定药水的作用说明。"),
        ["Display.Scale"] = ("预览缩放倍率", "调整 LootLens 提示界面的显示大小，范围 0.75 到 1.35。")
    };

    private static readonly object ManifestLock = new();
    private static Dictionary<string, (string Zh, string En)> _manifestConfigTitles = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, string> _manifestSections = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, Lc2ConfigLabelManifest> _manifestEntries = new(StringComparer.OrdinalIgnoreCase);

    public static void LoadManifestOverrides(IEnumerable<Lc2ModManifest>? manifests)
    {
        var titles = new Dictionary<string, (string Zh, string En)>(StringComparer.OrdinalIgnoreCase);
        var sections = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var entries = new Dictionary<string, Lc2ConfigLabelManifest>(StringComparer.OrdinalIgnoreCase);

        if (manifests != null)
        {
            foreach (var m in manifests)
            {
                if (!string.IsNullOrWhiteSpace(m.ConfigFile))
                {
                    var cfgName = Path.GetFileName(m.ConfigFile.Trim());
                    var zh = m.GetDisplayName(useChinese: true);
                    var en = m.GetDisplayName(useChinese: false);
                    if (!string.IsNullOrWhiteSpace(zh) || !string.IsNullOrWhiteSpace(en))
                    {
                        titles[cfgName] = (
                            string.IsNullOrWhiteSpace(zh) ? en : zh,
                            string.IsNullOrWhiteSpace(en) ? zh : en);
                    }
                }

                if (m.ConfigSections != null)
                {
                    foreach (var kv in m.ConfigSections)
                    {
                        if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                        {
                            sections[kv.Key.Trim()] = kv.Value.Trim();
                        }
                    }
                }

                if (m.ConfigLabels != null)
                {
                    foreach (var kv in m.ConfigLabels)
                    {
                        if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value != null)
                        {
                            entries[kv.Key.Trim()] = kv.Value;
                        }
                    }
                }
            }
        }

        lock (ManifestLock)
        {
            _manifestConfigTitles = titles;
            _manifestSections = sections;
            _manifestEntries = entries;
        }
    }

    private static bool TryGetManifestEntry(string sectionName, string key, out Lc2ConfigLabelManifest? label)
    {
        lock (ManifestLock)
        {
            if (_manifestEntries.TryGetValue($"{sectionName}.{key}", out label)) return true;
            if (_manifestEntries.TryGetValue(key, out label)) return true;
        }
        label = null;
        return false;
    }

    public static string GetSectionDisplay(string sectionName, bool useChinese)
    {
        if (!useChinese) return $"[{sectionName}]";
        lock (ManifestLock)
        {
            if (_manifestSections.TryGetValue(sectionName, out var mZh) && !string.IsNullOrWhiteSpace(mZh))
            {
                return $"[{sectionName}]  ·  {mZh}";
            }
        }
        if (SectionNames.TryGetValue(sectionName, out var zh))
        {
            return $"[{sectionName}]  ·  {zh}";
        }
        return $"[{sectionName}]";
    }

    public static string GetKeyDisplay(string sectionName, string key, bool useChinese)
    {
        if (TryGetManifestEntry(sectionName, key, out var mEntry) && mEntry != null)
        {
            if (useChinese && !string.IsNullOrWhiteSpace(mEntry.Zh)) return $"{key}  ·  {mEntry.Zh.Trim()}";
            if (!useChinese && !string.IsNullOrWhiteSpace(mEntry.En)) return $"{key}  ·  {mEntry.En.Trim()}";
        }

        if (!useChinese) return key;
        if (EntryTranslations.TryGetValue($"{sectionName}.{key}", out var item) && !string.IsNullOrWhiteSpace(item.Label))
        {
            return $"{key}  ·  {item.Label}";
        }
        return key;
    }

    public static string GetDescriptionDisplay(
        string sectionName,
        string key,
        string originalDesc,
        ModTranslationService? onlineTranslator,
        bool useChinese)
    {
        if (TryGetManifestEntry(sectionName, key, out var mEntry) && mEntry != null)
        {
            if (useChinese && !string.IsNullOrWhiteSpace(mEntry.DescZh)) return mEntry.DescZh.Trim();
            if (!useChinese && !string.IsNullOrWhiteSpace(mEntry.DescEn)) return mEntry.DescEn.Trim();
        }

        if (!useChinese) return originalDesc;

        // Preserve any embedded Chinese note added by mod authors (e.g. Ethereal Toolbox notice in BepInEx.cfg)
        var extraChineseNote = ExtractChineseNoteLines(originalDesc);

        if (EntryTranslations.TryGetValue($"{sectionName}.{key}", out var item) && !string.IsNullOrWhiteSpace(item.Description))
        {
            if (!string.IsNullOrWhiteSpace(extraChineseNote))
            {
                return $"{item.Description}\n{extraChineseNote}";
            }
            return item.Description;
        }

        if (string.IsNullOrWhiteSpace(originalDesc)) return string.Empty;
        if (ModTranslationService.IsMostlyChinese(originalDesc)) return originalDesc;

        if (onlineTranslator != null)
        {
            var cached = onlineTranslator.GetDisplaySummary(null, originalDesc, translateEnabled: true);
            if (!string.IsNullOrWhiteSpace(cached)) return cached;
        }

        return originalDesc;
    }

    public static bool NeedsRemoteTranslation(
        string sectionName,
        string key,
        string originalDesc,
        ModTranslationService onlineTranslator)
    {
        if (string.IsNullOrWhiteSpace(originalDesc)) return false;
        if (TryGetManifestEntry(sectionName, key, out var mEntry) && mEntry != null && !string.IsNullOrWhiteSpace(mEntry.DescZh)) return false;
        if (EntryTranslations.ContainsKey($"{sectionName}.{key}")) return false;
        if (ModTranslationService.IsMostlyChinese(originalDesc)) return false;
        return onlineTranslator.NeedsRemoteTranslation(null, originalDesc);
    }

    private static readonly Dictionary<string, (string Zh, string En)> FriendlyConfigTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["BepInEx.cfg"] = ("BepInEx 框架核心", "BepInEx Core"),
        ["lc2.local.dps.cfg"] = ("DPS 伤害统计", "DPS Meter"),
        ["lc2.local.lootlens.cfg"] = ("LootLens 宝藏透视", "LootLens"),
        ["local.lc2.gacha.npctest.cfg"] = ("黑市 / 扭蛋商店扩展", "Black Market / Gacha"),
        ["com.sinai.unityexplorer.cfg"] = ("UnityExplorer 调试器", "UnityExplorer"),
        ["lc2.armorhud.cfg"] = ("Armor HUD 护甲层数", "Armor HUD"),
        ["CastleSolo.cfg"] = ("CastleSolo 单人辅助", "CastleSolo"),
        ["LC2ModSettings.cfg"] = ("ModSettings 设置菜单", "LC2 ModSettings")
    };

    public static string GetFriendlyConfigTitle(
        string fileName,
        IReadOnlyList<InstalledModRecord>? installedMods,
        bool useChinese)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return string.Empty;

        lock (ManifestLock)
        {
            if (_manifestConfigTitles.TryGetValue(fileName, out var mMapped))
            {
                return useChinese ? mMapped.Zh : mMapped.En;
            }
        }

        if (FriendlyConfigTitles.TryGetValue(fileName, out var mapped))
        {
            return useChinese ? mapped.Zh : mapped.En;
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (installedMods != null && installedMods.Count > 0)
        {
            var tokens = stem.Split(new[] { '.', '_', '-' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(t => t.Length >= 3 &&
                            !t.Equals("lc2", StringComparison.OrdinalIgnoreCase) &&
                            !t.Equals("com", StringComparison.OrdinalIgnoreCase) &&
                            !t.Equals("local", StringComparison.OrdinalIgnoreCase) &&
                            !t.Equals("mod", StringComparison.OrdinalIgnoreCase) &&
                            !t.Equals("config", StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var rec in installedMods)
            {
                if (string.IsNullOrWhiteSpace(rec.Name)) continue;
                if (tokens.Any(tok => rec.Name.Contains(tok, StringComparison.OrdinalIgnoreCase) ||
                                      rec.PluginKeys.Any(k => k.Contains(tok, StringComparison.OrdinalIgnoreCase))))
                {
                    return rec.Name;
                }
            }
        }

        var cleaned = stem;
        foreach (var prefix in new[] { "com.", "local.", "lc2." })
        {
            if (cleaned.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                cleaned = cleaned[prefix.Length..];
            }
        }
        return string.IsNullOrWhiteSpace(cleaned) ? stem : cleaned;
    }

    private static string ExtractChineseNoteLines(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var lines = text
            .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => ModTranslationService.IsMostlyChinese(l) || l.StartsWith("[失落城堡", StringComparison.Ordinal))
            .ToList();
        return lines.Count > 0 ? string.Join("\n", lines) : string.Empty;
    }
}
