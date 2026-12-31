using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public static class CompatibilityCheckService
{
    private static readonly string[] ConflictingRootProxyDlls =
    {
        "winmm.dll",
        "version.dll",
        "dinput8.dll",
        "dxgi.dll",
        "OnlineFix64.dll"
    };

    private static readonly Regex LogTagRegex = new(
        @"^\s*\[\s*\w+\s*:\s*([^\]]+?)\s*\]",
        RegexOptions.Compiled);

    private static readonly string[] RuntimeErrorKeywords =
    {
        "MissingMethodException",
        "TypeLoadException",
        "MissingFieldException",
        "HarmonyException",
        "Could not load",
        "Failed to load"
    };

    private static readonly HashSet<int> GameplayModIds = new()
    {
        2, 5, 7, 10, 13, 23, 27, 28, 30
    };

    private static readonly string[] GameplayNameKeywords =
    {
        "BlackMarket",
        "Hextech",
        "海克斯",
        "LC2Rpg",
        "EtherealToolbox",
        "Spawner",
        "Cooldown",
        "Infinite"
    };

    public static CompatibilityReport Analyze(
        string gameDir,
        AppSettings settings,
        IReadOnlyList<OnlineModInfo>? onlineCatalog = null)
    {
        var report = new CompatibilityReport
        {
            CheckedAt = DateTime.Now
        };

        if (string.IsNullOrWhiteSpace(gameDir) || !GameLocator.ValidateGameDirectory(gameDir))
        {
            return report;
        }

        var catalogList = onlineCatalog?.ToList() ?? new List<OnlineModInfo>();
        var catalogMap = catalogList.ToDictionary(m => m.ModId);

        var allPlugins = PluginManagerService.ScanPlugins(gameDir);
        var enabledPlugins = allPlugins.Where(p => p.Enabled).ToList();
        var disabledPlugins = allPlugins.Where(p => !p.Enabled).ToList();

        report.TotalEnabledPlugins = enabledPlugins.Count;

        // 1. Framework & root environment check
        CheckFrameworkAndRootProxy(gameDir, enabledPlugins, report);

        // 2. Inspect PE / .NET metadata of all plugins
        var inspections = new List<PluginAssemblyInspection>(allPlugins.Count);
        foreach (var plugin in allPlugins)
        {
            var insp = InspectAssembly(plugin.FullPath, plugin.RelativeKey, plugin.Enabled);
            inspections.Add(insp);
            if (insp.Enabled && insp.IsManagedAssembly)
            {
                report.InspectedAssemblies++;
            }
        }

        var enabledInspections = inspections.Where(i => i.Enabled).ToList();
        var disabledInspections = inspections.Where(i => !i.Enabled).ToList();

        CheckBinaryAndDependencies(gameDir, enabledInspections, disabledInspections, allPlugins, report);

        // 3. Duplicate DLL filenames among enabled plugins
        CheckDuplicateFilenames(enabledPlugins, report);

        // 4. Known mod dependencies & conflict rules
        var (enabledModIdToName, disabledModIdToTargetKey) = BuildModIdMaps(
            enabledPlugins, disabledPlugins, settings, catalogList);
        CheckKnownModRules(enabledModIdToName, disabledModIdToTargetKey, report);

        // 4b. Author-declared rules from lc2mod.json manifests
        CheckManifestRules(gameDir, enabledPlugins, disabledPlugins, settings, report);

        // 5. Stale / outdated mod risk check
        CheckStaleMods(gameDir, enabledPlugins, settings, catalogMap, report);

        // 6. Last-run LogOutput.log error attribution
        CheckLastRunLogs(gameDir, enabledPlugins, disabledPlugins, report);

        // 7. Multiplayer safety notice
        CheckMultiplayerSafety(enabledPlugins, enabledModIdToName, settings, report);

        // Sort: Error -> Warning -> Info, then Category
        report.Issues = report.Issues
            .OrderBy(i => i.Severity)
            .ThenBy(i => i.Category, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return report;
    }

    public static PluginAssemblyInspection InspectAssembly(string fullPath, string relativeKey, bool enabled)
    {
        var result = new PluginAssemblyInspection
        {
            FullPath = fullPath,
            RelativeKey = relativeKey,
            Enabled = enabled
        };

        if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath))
        {
            result.IsInvalidPe = true;
            return result;
        }

        try
        {
            var info = new FileInfo(fullPath);
            if (info.Length < 64)
            {
                result.IsInvalidPe = true;
                return result;
            }

            using var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var peReader = new PEReader(fs);

            if (peReader.PEHeaders?.PEHeader == null)
            {
                result.IsInvalidPe = true;
                return result;
            }

            if (!peReader.HasMetadata)
            {
                result.IsNativeDll = peReader.PEHeaders.IsDll;
                return result;
            }

            var reader = peReader.GetMetadataReader();
            result.IsManagedAssembly = true;

            if (reader.IsAssembly)
            {
                var asmDef = reader.GetAssemblyDefinition();
                result.AssemblyName = reader.GetString(asmDef.Name);
            }

            var refNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var refHandle in reader.AssemblyReferences)
            {
                var asmRef = reader.GetAssemblyReference(refHandle);
                var name = reader.GetString(asmRef.Name);
                var ver = asmRef.Version;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    refNames.Add(name);
                    if (name.Equals("BepInEx.Unity.Mono", StringComparison.OrdinalIgnoreCase) ||
                        (name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase) && ver.Major == 5))
                    {
                        result.TargetsMonoBepInEx = true;
                    }

                    if (name.Equals("BepInEx.Unity.IL2CPP", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("Il2CppInterop.Runtime", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("Il2CppInterop.Common", StringComparison.OrdinalIgnoreCase))
                    {
                        result.TargetsIl2CppBepInEx = true;
                    }
                }
            }
            result.ReferencedAssemblyNames = refNames.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

            foreach (var typeHandle in reader.TypeDefinitions)
            {
                TypeDefinition typeDef;
                try
                {
                    typeDef = reader.GetTypeDefinition(typeHandle);
                }
                catch
                {
                    continue;
                }

                foreach (var attrHandle in typeDef.GetCustomAttributes())
                {
                    try
                    {
                        var attr = reader.GetCustomAttribute(attrHandle);
                        var attrTypeName = GetAttributeTypeName(reader, attr.Constructor);
                        if (string.IsNullOrEmpty(attrTypeName)) continue;

                        if (attrTypeName.Equals("BepInPlugin", StringComparison.Ordinal) ||
                            attrTypeName.Equals("BepInPluginAttribute", StringComparison.Ordinal))
                        {
                            var blob = reader.GetBlobReader(attr.Value);
                            if (blob.RemainingBytes >= 2 && blob.ReadUInt16() == 0x0001)
                            {
                                var guid = blob.ReadSerializedString() ?? string.Empty;
                                var name = blob.ReadSerializedString() ?? string.Empty;
                                var version = blob.ReadSerializedString() ?? string.Empty;
                                if (!string.IsNullOrWhiteSpace(guid))
                                {
                                    result.BepInPlugins.Add((guid, name, version));
                                }
                            }
                        }
                        else if (attrTypeName.Equals("BepInDependency", StringComparison.Ordinal) ||
                                 attrTypeName.Equals("BepInDependencyAttribute", StringComparison.Ordinal))
                        {
                            var blob = reader.GetBlobReader(attr.Value);
                            if (blob.RemainingBytes >= 2 && blob.ReadUInt16() == 0x0001)
                            {
                                var guid = blob.ReadSerializedString() ?? string.Empty;
                                if (!string.IsNullOrWhiteSpace(guid))
                                {
                                    bool isHard = DecodeDependencyIsHard(reader, attr.Constructor, ref blob);
                                    result.BepInDependencies.Add((guid, isHard));
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Ignore malformed custom attribute blobs safely
                    }
                }
            }
        }
        catch
        {
            result.IsInvalidPe = true;
        }

        return result;
    }

    private static string GetAttributeTypeName(MetadataReader reader, EntityHandle ctorHandle)
    {
        if (ctorHandle.Kind == HandleKind.MemberReference)
        {
            var memberRef = reader.GetMemberReference((MemberReferenceHandle)ctorHandle);
            if (memberRef.Parent.Kind == HandleKind.TypeReference)
            {
                var tr = reader.GetTypeReference((TypeReferenceHandle)memberRef.Parent);
                return reader.GetString(tr.Name);
            }
            if (memberRef.Parent.Kind == HandleKind.TypeDefinition)
            {
                var td = reader.GetTypeDefinition((TypeDefinitionHandle)memberRef.Parent);
                return reader.GetString(td.Name);
            }
        }
        else if (ctorHandle.Kind == HandleKind.MethodDefinition)
        {
            var methodDef = reader.GetMethodDefinition((MethodDefinitionHandle)ctorHandle);
            var td = reader.GetTypeDefinition(methodDef.GetDeclaringType());
            return reader.GetString(td.Name);
        }
        return string.Empty;
    }

    private static bool DecodeDependencyIsHard(MetadataReader reader, EntityHandle ctorHandle, ref BlobReader valueBlob)
    {
        try
        {
            if (valueBlob.RemainingBytes < 4) return true;

            BlobReader sigReader;
            if (ctorHandle.Kind == HandleKind.MemberReference)
            {
                sigReader = reader.GetBlobReader(reader.GetMemberReference((MemberReferenceHandle)ctorHandle).Signature);
            }
            else if (ctorHandle.Kind == HandleKind.MethodDefinition)
            {
                sigReader = reader.GetBlobReader(reader.GetMethodDefinition((MethodDefinitionHandle)ctorHandle).Signature);
            }
            else
            {
                return true;
            }

            // Skip calling convention
            _ = sigReader.ReadByte();
            int paramCount = sigReader.ReadCompressedInteger();
            if (paramCount < 2) return true;

            // Return type (expect void = 0x01)
            byte retType = sigReader.ReadByte();
            if (retType != 0x01) return true;

            // First param (expect string = 0x0E)
            byte p1 = sigReader.ReadByte();
            if (p1 != 0x0E) return true;

            // Second param: 0x08 = I4, 0x11 = ValueType (enum DependencyFlags), 0x0E = String (minVersion)
            byte p2 = sigReader.ReadByte();
            if (p2 == 0x08 || p2 == 0x11)
            {
                int flags = valueBlob.ReadInt32();
                return flags != 2; // 2 == SoftDependency
            }
        }
        catch
        {
            // Default to hard dependency if uncertain
        }
        return true;
    }

    private static void CheckFrameworkAndRootProxy(
        string gameDir,
        List<PluginModItem> enabledPlugins,
        CompatibilityReport report)
    {
        var status = GameLocator.InspectGameDirectory(gameDir);
        if (enabledPlugins.Count > 0 && !status.IsBepInExInstalled)
        {
            report.Issues.Add(new CompatibilityIssue
            {
                Severity = CompatibilitySeverity.Error,
                Category = "框架与环境",
                Title = "已启用 Mod，但尚未安装 BepInEx 6 (IL2CPP) 框架",
                Detail = $"当前有 {enabledPlugins.Count} 个已启用的插件，但游戏目录缺少完整的 BepInEx 6 运行环境。",
                Suggestion = "前往「在线商店」顶部一键下载并安装 BepInEx 6 (Unity IL2CPP x64)。",
                QuickActionKind = CompatibilityQuickActionKind.OpenOnlineStore,
                QuickActionLabel = "前往在线商店安装",
                QuickActionTarget = string.Empty
            });
        }

        var coreDir = Path.Combine(gameDir, "BepInEx", "core");
        if (File.Exists(Path.Combine(coreDir, "BepInEx.Unity.Mono.dll")) &&
            !File.Exists(Path.Combine(coreDir, "BepInEx.Unity.IL2CPP.dll")))
        {
            report.Issues.Add(new CompatibilityIssue
            {
                Severity = CompatibilitySeverity.Error,
                Category = "框架与环境",
                Title = "检测到 BepInEx Mono 版本，不兼容《失落城堡2》IL2CPP",
                Detail = "游戏基于 Unity IL2CPP 构建，Mono 版 BepInEx 无法加载插件。",
                Suggestion = "请前往「在线商店」下载并覆盖安装 BepInEx 6 (Unity IL2CPP x64)。",
                QuickActionKind = CompatibilityQuickActionKind.OpenOnlineStore,
                QuickActionLabel = "安装 IL2CPP 框架",
                QuickActionTarget = string.Empty
            });
        }

        var foundProxies = ConflictingRootProxyDlls
            .Where(name => File.Exists(Path.Combine(gameDir, name)))
            .ToList();
        if (foundProxies.Count > 0)
        {
            report.Issues.Add(new CompatibilityIssue
            {
                Severity = CompatibilitySeverity.Warning,
                Category = "框架与环境",
                Title = "游戏根目录存在可能冲突的代理 DLL",
                Detail = $"检测到以下文件：{string.Join("、", foundProxies)}。这些文件可能来自其他第三方补丁，会与 BepInEx 的 winhttp.dll 产生劫持冲突或导致崩溃。",
                Suggestion = "如非必要，请手动核实并将不需要的代理 DLL 移入回收站或备份到其他位置。",
                AffectedMods = foundProxies
            });
        }
    }

    private static void CheckBinaryAndDependencies(
        string gameDir,
        List<PluginAssemblyInspection> enabledInspections,
        List<PluginAssemblyInspection> disabledInspections,
        List<PluginModItem> allPlugins,
        CompatibilityReport report)
    {
        var pluginDisplayMap = allPlugins.ToDictionary(p => p.RelativeKey, p => p.DisplayName, StringComparer.OrdinalIgnoreCase);
        var coreDir = Path.Combine(gameDir, "BepInEx", "core");
        var coreAssemblyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(coreDir))
        {
            foreach (var f in Directory.EnumerateFiles(coreDir, "*.dll", SearchOption.AllDirectories))
            {
                coreAssemblyNames.Add(Path.GetFileNameWithoutExtension(f));
            }
        }

        // Enabled Mono/BepInEx5 check
        foreach (var insp in enabledInspections.Where(i => i.IsManagedAssembly && i.TargetsMonoBepInEx && !i.TargetsIl2CppBepInEx))
        {
            var disp = pluginDisplayMap.GetValueOrDefault(insp.RelativeKey, insp.RelativeKey);
            report.Issues.Add(new CompatibilityIssue
            {
                Severity = CompatibilitySeverity.Error,
                Category = "二进制 / IL2CPP",
                Title = $"不兼容的 BepInEx 5 / Mono 插件：{disp}",
                Detail = $"{insp.RelativeKey} 引用了 BepInEx 5 或 Mono 运行库，无法在《失落城堡2》IL2CPP 版 BepInEx 6 中正常加载。",
                Suggestion = "请禁用该插件，或寻找该模组的 IL2CPP 更新版本。",
                AffectedMods = new List<string> { insp.RelativeKey },
                QuickActionKind = CompatibilityQuickActionKind.DisableMod,
                QuickActionLabel = "禁用该插件",
                QuickActionTarget = insp.RelativeKey
            });
        }

        // Duplicate [BepInPlugin] GUID check
        var guidMap = new Dictionary<string, List<PluginAssemblyInspection>>(StringComparer.OrdinalIgnoreCase);
        foreach (var insp in enabledInspections)
        {
            foreach (var (guid, _, _) in insp.BepInPlugins)
            {
                if (!guidMap.TryGetValue(guid, out var list))
                {
                    list = new List<PluginAssemblyInspection>();
                    guidMap[guid] = list;
                }
                if (!list.Contains(insp)) list.Add(insp);
            }
        }

        foreach (var kv in guidMap.Where(kv => kv.Value.Count > 1))
        {
            var paths = kv.Value.Select(v => v.RelativeKey).ToList();
            report.Issues.Add(new CompatibilityIssue
            {
                Severity = CompatibilitySeverity.Error,
                Category = "二进制 / IL2CPP",
                Title = $"检测到重复的插件 GUID：{kv.Key}",
                Detail = $"以下多个启用插件声明了相同的 GUID，BepInEx 只会加载其中之一：{string.Join("、", paths)}。",
                Suggestion = "请禁用或卸载多余的旧版本插件文件。",
                AffectedMods = paths
            });
        }

        // Disabled GUID lookup for quick-enable suggestions
        var disabledGuidMap = new Dictionary<string, PluginAssemblyInspection>(StringComparer.OrdinalIgnoreCase);
        foreach (var insp in disabledInspections)
        {
            foreach (var (guid, _, _) in insp.BepInPlugins)
            {
                disabledGuidMap.TryAdd(guid, insp);
            }
        }

        // Hard [BepInDependency] check
        var reportedMissingGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var insp in enabledInspections)
        {
            var selfGuids = new HashSet<string>(insp.BepInPlugins.Select(p => p.Guid), StringComparer.OrdinalIgnoreCase);
            var disp = pluginDisplayMap.GetValueOrDefault(insp.RelativeKey, insp.RelativeKey);
            foreach (var (depGuid, isHard) in insp.BepInDependencies)
            {
                if (!isHard || string.IsNullOrWhiteSpace(depGuid) || selfGuids.Contains(depGuid)) continue;
                if (guidMap.ContainsKey(depGuid)) continue;

                var dedupKey = $"{insp.RelativeKey}|{depGuid}";
                if (!reportedMissingGuids.Add(dedupKey)) continue;

                if (disabledGuidMap.TryGetValue(depGuid, out var disabledProvider))
                {
                    var provDisp = pluginDisplayMap.GetValueOrDefault(disabledProvider.RelativeKey, disabledProvider.RelativeKey);
                    report.Issues.Add(new CompatibilityIssue
                    {
                        Severity = CompatibilitySeverity.Error,
                        Category = "依赖关系",
                        Title = $"缺少前置依赖插件（已安装但处于禁用状态）：{provDisp}",
                        Detail = $"「{disp}」声明了强依赖 GUID「{depGuid}」，对应的插件「{disabledProvider.RelativeKey}」目前未启用。",
                        Suggestion = $"请启用「{provDisp}」后再启动游戏。",
                        AffectedMods = new List<string> { insp.RelativeKey, disabledProvider.RelativeKey },
                        QuickActionKind = CompatibilityQuickActionKind.EnableMod,
                        QuickActionLabel = $"启用 {provDisp}",
                        QuickActionTarget = disabledProvider.RelativeKey
                    });
                }
                else
                {
                    report.Issues.Add(new CompatibilityIssue
                    {
                        Severity = CompatibilitySeverity.Error,
                        Category = "依赖关系",
                        Title = $"缺少前置依赖插件 GUID：{depGuid}",
                        Detail = $"「{disp}」（{insp.RelativeKey}）需要 GUID 为「{depGuid}」的前置模组，但当前未检测到该插件。",
                        Suggestion = "请确认是否漏装了依赖包，或前往「在线商店」搜索并安装。",
                        AffectedMods = new List<string> { insp.RelativeKey }
                    });
                }
            }
        }

        // Sibling assembly references (e.g. UniverseLib.IL2CPP.Interop.dll)
        var enabledAsmNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var insp in enabledInspections)
        {
            if (!string.IsNullOrWhiteSpace(insp.AssemblyName)) enabledAsmNames.Add(insp.AssemblyName);
            enabledAsmNames.Add(Path.GetFileNameWithoutExtension(insp.RelativeKey));
        }

        var disabledAsmMap = new Dictionary<string, PluginAssemblyInspection>(StringComparer.OrdinalIgnoreCase);
        foreach (var insp in disabledInspections)
        {
            if (!string.IsNullOrWhiteSpace(insp.AssemblyName)) disabledAsmMap.TryAdd(insp.AssemblyName, insp);
            disabledAsmMap.TryAdd(Path.GetFileNameWithoutExtension(insp.RelativeKey), insp);
        }

        var reportedMissingAsm = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var insp in enabledInspections.Where(i => i.IsManagedAssembly))
        {
            var disp = pluginDisplayMap.GetValueOrDefault(insp.RelativeKey, insp.RelativeKey);
            foreach (var refName in insp.ReferencedAssemblyNames)
            {
                if (enabledAsmNames.Contains(refName) || coreAssemblyNames.Contains(refName)) continue;

                var dedupKey = $"{insp.RelativeKey}|{refName}";
                if (disabledAsmMap.TryGetValue(refName, out var disabledLib))
                {
                    if (!reportedMissingAsm.Add(dedupKey)) continue;
                    var libDisp = pluginDisplayMap.GetValueOrDefault(disabledLib.RelativeKey, disabledLib.RelativeKey);
                    report.Issues.Add(new CompatibilityIssue
                    {
                        Severity = CompatibilitySeverity.Error,
                        Category = "依赖关系",
                        Title = $"缺少依赖运行库（当前已禁用）：{refName}",
                        Detail = $"「{disp}」引用了程序集「{refName}」，但对应文件「{disabledLib.RelativeKey}」处于禁用状态。",
                        Suggestion = $"请重新启用「{libDisp}」。",
                        AffectedMods = new List<string> { insp.RelativeKey, disabledLib.RelativeKey },
                        QuickActionKind = CompatibilityQuickActionKind.EnableMod,
                        QuickActionLabel = $"启用 {libDisp}",
                        QuickActionTarget = disabledLib.RelativeKey
                    });
                }
                else if (refName.Equals("UniverseLib.IL2CPP.Interop", StringComparison.OrdinalIgnoreCase))
                {
                    if (!reportedMissingAsm.Add(dedupKey)) continue;
                    report.Issues.Add(new CompatibilityIssue
                    {
                        Severity = CompatibilitySeverity.Error,
                        Category = "依赖关系",
                        Title = "缺少依赖库：UniverseLib.IL2CPP.Interop.dll",
                        Detail = $"「{disp}」依赖 UniverseLib.IL2CPP.Interop，但 BepInEx\\plugins 和 core 中均未找到该文件。",
                        Suggestion = "请重新安装该模组的完整压缩包，确保依赖库一并解压。",
                        AffectedMods = new List<string> { insp.RelativeKey }
                    });
                }
            }
        }
    }

    private static void CheckDuplicateFilenames(List<PluginModItem> enabledPlugins, CompatibilityReport report)
    {
        var groups = enabledPlugins
            .GroupBy(p => Path.GetFileName(p.RelativeKey), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1);

        foreach (var g in groups)
        {
            var paths = g.Select(p => p.RelativeKey).ToList();
            report.Issues.Add(new CompatibilityIssue
            {
                Severity = CompatibilitySeverity.Error,
                Category = "文件重复",
                Title = $"检测到同名重复 DLL：{g.Key}",
                Detail = $"以下路径包含同名的已启用 DLL：{string.Join("、", paths)}。这通常意味着重复安装了不同版本的同一个模组。",
                Suggestion = "请保留最新版本，禁用或卸载其余重复文件。",
                AffectedMods = paths
            });
        }
    }

    private static void CheckManifestRules(
        string gameDir,
        List<PluginModItem> enabledPlugins,
        List<PluginModItem> disabledPlugins,
        AppSettings settings,
        CompatibilityReport report)
    {
        var enabledKeys = new HashSet<string>(enabledPlugins.Select(p => p.RelativeKey), StringComparer.OrdinalIgnoreCase);
        var disabledKeys = new HashSet<string>(disabledPlugins.Select(p => p.RelativeKey), StringComparer.OrdinalIgnoreCase);

        var enabledSources = new List<(string DisplayName, Lc2ModManifest Manifest, string? DisableTarget)>();
        var seenManifestIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rec in settings.InstalledMods)
        {
            if (rec.Manifest == null) continue;
            bool isEnabled = rec.PluginKeys.Count > 0
                ? rec.PluginKeys.Any(k => enabledKeys.Contains(k))
                : true;
            if (!isEnabled) continue;

            var name = !string.IsNullOrWhiteSpace(rec.Name) ? rec.Name : rec.Manifest.GetDisplayName(true);
            if (string.IsNullOrWhiteSpace(name)) name = rec.Manifest.Id;
            enabledSources.Add((name, rec.Manifest, "rec:" + rec.Id));
            if (!string.IsNullOrWhiteSpace(rec.Manifest.Id)) seenManifestIds.Add(rec.Manifest.Id);
        }

        // Also scan loose lc2mod.json files beside enabled plugins
        foreach (var plugin in enabledPlugins)
        {
            var m = ModManifestService.FindAdjacentToPlugin(plugin.FullPath);
            if (m == null) continue;
            if (!string.IsNullOrWhiteSpace(m.Id) && !seenManifestIds.Add(m.Id)) continue;
            var name = m.GetDisplayName(true);
            if (string.IsNullOrWhiteSpace(name)) name = plugin.DisplayName;
            enabledSources.Add((name, m, plugin.RelativeKey));
        }

        bool MatchesRef(string kind, string val, bool enabledOnly, out string matchedName, out string? matchedDisableTarget)
        {
            matchedName = val;
            matchedDisableTarget = null;

            foreach (var rec in settings.InstalledMods)
            {
                bool recEnabled = rec.PluginKeys.Any(k => enabledKeys.Contains(k));
                bool recDisabled = !recEnabled && rec.PluginKeys.Any(k => disabledKeys.Contains(k));
                if (enabledOnly ? !recEnabled : !recDisabled) continue;

                bool hit = false;
                if (kind == "nexus" && int.TryParse(val, out var nxId) && rec.NexusModId == nxId) hit = true;
                else if (kind == "github" && string.Equals(rec.GitHubRepo, val, StringComparison.OrdinalIgnoreCase)) hit = true;
                else if (kind == "thunderstore")
                {
                    var normPkg = ModManifestService.NormalizePackageMatchKey(ExtractThunderstorePackageName(val));
                    if (!string.IsNullOrEmpty(normPkg))
                    {
                        var normRecName = ModManifestService.NormalizePackageMatchKey(rec.Name);
                        var normManifestName = ModManifestService.NormalizePackageMatchKey(rec.Manifest?.Name);
                        var normManifestId = ModManifestService.NormalizePackageMatchKey(rec.Manifest?.Id);
                        var ghRepoPart = !string.IsNullOrWhiteSpace(rec.GitHubRepo)
                            ? ModManifestService.NormalizePackageMatchKey(rec.GitHubRepo.Split('/').LastOrDefault())
                            : string.Empty;

                        if (ContainsNormalizedMatch(normRecName, normPkg) ||
                            ContainsNormalizedMatch(normManifestName, normPkg) ||
                            ContainsNormalizedMatch(normManifestId, normPkg) ||
                            ContainsNormalizedMatch(ghRepoPart, normPkg) ||
                            rec.PluginKeys.Any(k => ContainsNormalizedMatch(
                                ModManifestService.NormalizePackageMatchKey(Path.GetFileNameWithoutExtension(k)), normPkg)))
                        {
                            hit = true;
                        }
                    }
                }
                else if (kind == "guid")
                {
                    if (rec.Manifest != null && string.Equals(rec.Manifest.Id, val, StringComparison.OrdinalIgnoreCase)) hit = true;
                    else if (rec.PluginKeys.Any(k => k.Contains(val, StringComparison.OrdinalIgnoreCase))) hit = true;
                    else if (string.Equals(rec.Name, val, StringComparison.OrdinalIgnoreCase)) hit = true;
                }

                if (hit)
                {
                    matchedName = !string.IsNullOrWhiteSpace(rec.Name) ? rec.Name : val;
                    matchedDisableTarget = "rec:" + rec.Id;
                    return true;
                }
            }

            if (kind == "thunderstore")
            {
                var normPkg = ModManifestService.NormalizePackageMatchKey(ExtractThunderstorePackageName(val));
                if (!string.IsNullOrEmpty(normPkg))
                {
                    var pool = enabledOnly ? enabledPlugins : disabledPlugins;
                    var hitPlugin = pool.FirstOrDefault(p =>
                        ContainsNormalizedMatch(ModManifestService.NormalizePackageMatchKey(p.DisplayName), normPkg) ||
                        ContainsNormalizedMatch(ModManifestService.NormalizePackageMatchKey(Path.GetFileNameWithoutExtension(p.RelativeKey)), normPkg));
                    if (hitPlugin != null)
                    {
                        matchedName = hitPlugin.DisplayName;
                        matchedDisableTarget = hitPlugin.RelativeKey;
                        return true;
                    }
                }
            }

            if (kind == "guid")
            {
                var pool = enabledOnly ? enabledPlugins : disabledPlugins;
                var hitPlugin = pool.FirstOrDefault(p =>
                    p.RelativeKey.Contains(val, StringComparison.OrdinalIgnoreCase) ||
                    p.DisplayName.Equals(val, StringComparison.OrdinalIgnoreCase));
                if (hitPlugin != null)
                {
                    matchedName = hitPlugin.DisplayName;
                    matchedDisableTarget = hitPlugin.RelativeKey;
                    return true;
                }
            }

            return false;
        }

        static string ExtractThunderstorePackageName(string authorDashPkg)
        {
            var idx = authorDashPkg.IndexOf('-');
            return idx >= 0 && idx + 1 < authorDashPkg.Length ? authorDashPkg[(idx + 1)..] : authorDashPkg;
        }

        static bool ContainsNormalizedMatch(string candidate, string normPkg)
        {
            if (string.IsNullOrEmpty(candidate) || string.IsNullOrEmpty(normPkg)) return false;
            if (candidate.Contains(normPkg, StringComparison.Ordinal)) return true;
            return candidate.Length >= 4 && normPkg.Contains(candidate, StringComparison.Ordinal);
        }

        foreach (var (ownerName, manifest, _) in enabledSources)
        {
            // Conflicts declared in lc2mod.json
            if (manifest.Conflicts != null)
            {
                foreach (var raw in manifest.Conflicts)
                {
                    var (kind, val, _) = ModManifestService.ParseReferenceToken(raw);
                    if (string.IsNullOrWhiteSpace(val)) continue;
                    if (kind == "guid" && !string.IsNullOrWhiteSpace(manifest.Id) &&
                        string.Equals(manifest.Id, val, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (MatchesRef(kind, val, enabledOnly: true, out var targetName, out var targetDisable))
                    {
                        report.Issues.Add(new CompatibilityIssue
                        {
                            Severity = CompatibilitySeverity.Warning,
                            Category = "清单冲突",
                            Title = $"「{ownerName}」与「{targetName}」存在作者声明的冲突",
                            Detail = $"「{ownerName}」在清单文件 (lc2mod.json / manifest.json) 中声明与 {raw} 互斥，同时启用可能导致功能异常或崩溃。",
                            Suggestion = $"建议禁用「{targetName}」或「{ownerName}」中的其中一个。",
                            AffectedMods = new List<string> { ownerName, targetName },
                            QuickActionKind = string.IsNullOrEmpty(targetDisable) ? CompatibilityQuickActionKind.None : CompatibilityQuickActionKind.DisableMod,
                            QuickActionLabel = $"禁用 {targetName}",
                            QuickActionTarget = targetDisable ?? string.Empty
                        });
                    }
                }
            }

            // Missing dependencies declared in lc2mod.json
            if (manifest.Dependencies != null)
            {
                foreach (var raw in manifest.Dependencies)
                {
                    var (kind, val, _) = ModManifestService.ParseReferenceToken(raw);
                    if (string.IsNullOrWhiteSpace(val) || kind == "bepinex") continue;

                    if (MatchesRef(kind, val, enabledOnly: true, out _, out _)) continue;

                    if (MatchesRef(kind, val, enabledOnly: false, out var disName, out var disTarget))
                    {
                        report.Issues.Add(new CompatibilityIssue
                        {
                            Severity = CompatibilitySeverity.Warning,
                            Category = "依赖关系",
                            Title = $"「{ownerName}」的依赖「{disName}」当前已禁用",
                            Detail = $"「{ownerName}」在清单文件 (lc2mod.json / manifest.json) 中声明需要 {raw}，检测到已安装但未启用。",
                            Suggestion = $"请重新启用「{disName}」。",
                            AffectedMods = new List<string> { ownerName, disName },
                            QuickActionKind = string.IsNullOrEmpty(disTarget) ? CompatibilityQuickActionKind.None : CompatibilityQuickActionKind.EnableMod,
                            QuickActionLabel = $"启用 {disName}",
                            QuickActionTarget = disTarget ?? string.Empty
                        });
                    }
                    else
                    {
                        report.Issues.Add(new CompatibilityIssue
                        {
                            Severity = CompatibilitySeverity.Warning,
                            Category = "依赖关系",
                            Title = $"「{ownerName}」缺少声明的前置依赖：{val}",
                            Detail = $"「{ownerName}」在清单文件 (lc2mod.json / manifest.json) 中声明需要 {raw}，当前未在游戏目录中检测到。",
                            Suggestion = "请在在线商店查看详情抽屉的「前置依赖」页并安装该依赖。",
                            AffectedMods = new List<string> { ownerName }
                        });
                    }
                }
            }
        }
    }

    private static (Dictionary<int, string> Enabled, Dictionary<int, string> DisabledTarget) BuildModIdMaps(
        List<PluginModItem> enabledPlugins,
        List<PluginModItem> disabledPlugins,
        AppSettings settings,
        List<OnlineModInfo> catalog)
    {
        var enabledMap = new Dictionary<int, string>();
        var disabledTargetMap = new Dictionary<int, string>();

        var enabledKeys = new HashSet<string>(enabledPlugins.Select(p => p.RelativeKey), StringComparer.OrdinalIgnoreCase);
        var disabledKeys = new HashSet<string>(disabledPlugins.Select(p => p.RelativeKey), StringComparer.OrdinalIgnoreCase);

        foreach (var rec in settings.InstalledMods.Where(r => r.NexusModId.HasValue))
        {
            int modId = rec.NexusModId!.Value;
            if (rec.PluginKeys.Any(k => enabledKeys.Contains(k)))
            {
                enabledMap.TryAdd(modId, rec.Name);
            }
            else if (rec.PluginKeys.Any(k => disabledKeys.Contains(k)))
            {
                disabledTargetMap.TryAdd(modId, "rec:" + rec.Id);
            }
        }

        // Fallback identify untracked / offline plugins by known stem or catalog
        foreach (var p in enabledPlugins)
        {
            int? id = ModAutoMatcherService.TryGetKnownModIdByPlugin(p)
                      ?? (catalog.Count > 0 ? ModAutoMatcherService.TryMatchCatalogMod(p, catalog)?.ModId : null);
            if (id.HasValue)
            {
                enabledMap.TryAdd(id.Value, p.DisplayName);
            }
        }

        foreach (var p in disabledPlugins)
        {
            int? id = ModAutoMatcherService.TryGetKnownModIdByPlugin(p)
                      ?? (catalog.Count > 0 ? ModAutoMatcherService.TryMatchCatalogMod(p, catalog)?.ModId : null);
            if (id.HasValue && !enabledMap.ContainsKey(id.Value))
            {
                disabledTargetMap.TryAdd(id.Value, p.RelativeKey);
            }
        }

        return (enabledMap, disabledTargetMap);
    }

    private static void CheckKnownModRules(
        Dictionary<int, string> enabled,
        Dictionary<int, string> disabledTarget,
        CompatibilityReport report)
    {
        // #31 LootLens recommends/requires #32 LC2 ModSettings
        if (enabled.ContainsKey(31) && !enabled.ContainsKey(32))
        {
            if (disabledTarget.TryGetValue(32, out var target32))
            {
                report.Issues.Add(new CompatibilityIssue
                {
                    Severity = CompatibilitySeverity.Warning,
                    Category = "依赖关系",
                    Title = "LootLens 缺少已启用的前置：LC2 ModSettings",
                    Detail = "LootLens 需要 LC2 ModSettings 才能在游戏内设置菜单中正常开关和调整选项，目前 LC2 ModSettings 已安装但处于禁用状态。",
                    Suggestion = "点击右侧按钮一键启用 LC2 ModSettings。",
                    AffectedMods = new List<string> { "LootLens (#31)", "LC2 ModSettings (#32)" },
                    QuickActionKind = CompatibilityQuickActionKind.EnableMod,
                    QuickActionLabel = "一键启用 LC2 ModSettings",
                    QuickActionTarget = target32
                });
            }
            else
            {
                report.Issues.Add(new CompatibilityIssue
                {
                    Severity = CompatibilitySeverity.Warning,
                    Category = "依赖关系",
                    Title = "LootLens 建议搭配前置：LC2 ModSettings",
                    Detail = "LootLens 需要 LC2 ModSettings 才能在游戏内设置菜单中调整选项，当前未检测到安装。",
                    Suggestion = "前往「在线商店」搜索并安装 LC2 ModSettings。",
                    AffectedMods = new List<string> { "LootLens (#31)" },
                    QuickActionKind = CompatibilityQuickActionKind.OpenOnlineStore,
                    QuickActionLabel = "去商店安装",
                    QuickActionTarget = "LC2 ModSettings"
                });
            }
        }

        // #33 LC2-DPS Meter soft integration with #32 LC2 ModSettings
        if (enabled.ContainsKey(33) && !enabled.ContainsKey(32))
        {
            if (disabledTarget.TryGetValue(32, out var target32))
            {
                report.Issues.Add(new CompatibilityIssue
                {
                    Severity = CompatibilitySeverity.Info,
                    Category = "依赖关系",
                    Title = "LC2-DPS Meter 建议启用 LC2 ModSettings",
                    Detail = "LC2-DPS Meter 已集成 LC2 ModSettings 菜单，启用后可在游戏内直接配置面板选项。",
                    Suggestion = "可按需启用 LC2 ModSettings。",
                    AffectedMods = new List<string> { "LC2-DPS Meter (#33)", "LC2 ModSettings (#32)" },
                    QuickActionKind = CompatibilityQuickActionKind.EnableMod,
                    QuickActionLabel = "一键启用 LC2 ModSettings",
                    QuickActionTarget = target32
                });
            }
            else
            {
                report.Issues.Add(new CompatibilityIssue
                {
                    Severity = CompatibilitySeverity.Info,
                    Category = "依赖关系",
                    Title = "LC2-DPS Meter 可选搭配 LC2 ModSettings",
                    Detail = "安装 LC2 ModSettings 后，可在游戏内设置菜单中可视化调整 DPS 面板选项。",
                    Suggestion = "如需要游戏内配置菜单，可前往「在线商店」安装。",
                    AffectedMods = new List<string> { "LC2-DPS Meter (#33)" },
                    QuickActionKind = CompatibilityQuickActionKind.OpenOnlineStore,
                    QuickActionLabel = "去商店安装",
                    QuickActionTarget = "LC2 ModSettings"
                });
            }
        }

        // Pairwise known conflicts
        AddPairConflictIfBothEnabled(
            enabled, report, 28, 27,
            "玩法数值重叠：海克斯锻体 vs Lost Castle 2 EXP",
            "这两个大型模组都大幅修改了角色成长、属性或强化机制，同时开启可能导致数值膨胀失衡或 UI/钩子冲突。",
            "建议通过左侧「方案切换」将它们分到两个不同方案中单独体验。");

        AddPairConflictIfBothEnabled(
            enabled, report, 8, 31,
            "功能重叠：CalcHelper vs LootLens",
            "CalcHelper 与 LootLens 都涉及伤害/收益计算与界面提示 Hook，同时启用可能导致重复叠加或报错。",
            "建议只保留其中一个（推荐功能更完善的 LootLens）。");

        AddPairConflictIfBothEnabled(
            enabled, report, 8, 33,
            "功能重叠：CalcHelper vs LC2-DPS Meter",
            "CalcHelper 与 LC2-DPS Meter 均挂载了伤害统计逻辑，同时启用可能造成 UI 重叠或统计异常。",
            "建议只保留其中一个（推荐 LC2-DPS Meter）。");

        AddPairConflictIfBothEnabled(
            enabled, report, 23, 5,
            "功能重叠：虚灵工具箱 vs Soulstone Spawner",
            "两个模组都包含灵魂石/物品生成功能，同时启用容易造成热键或菜单冲突。",
            "建议只保留其中一个。");

        AddPairConflictIfBothEnabled(
            enabled, report, 23, 10,
            "功能重叠：虚灵工具箱 vs Treasure Generator",
            "两个模组都包含宝藏生成功能，同时启用可能引发重复注入或菜单冲突。",
            "建议只保留其中一个。");

        AddPairConflictIfBothEnabled(
            enabled, report, 23, 13,
            "功能重叠：虚灵工具箱 vs Equipment Generator",
            "两个模组都包含装备生成功能，同时启用可能引发重复注入或菜单冲突。",
            "建议只保留其中一个。");

        // Special single-mod warnings
        if (enabled.ContainsKey(20))
        {
            report.Issues.Add(new CompatibilityIssue
            {
                Severity = CompatibilitySeverity.Warning,
                Category = "已知冲突",
                Title = "注意：Thai Language Pack 包含旧版框架组件",
                Detail = "泰语包自带旧版 BepInEx 与字体注入器，可能覆盖或破坏当前的 BepInEx 6 环境。",
                Suggestion = "如出现启动异常，建议禁用该模组并重新部署 BepInEx 6。",
                AffectedMods = new List<string> { "Thai Language Pack (#20)" }
            });
        }

        if (enabled.ContainsKey(24))
        {
            report.Issues.Add(new CompatibilityIssue
            {
                Severity = CompatibilitySeverity.Info,
                Category = "已知冲突",
                Title = "Kingdom Hearts Mod 非标准 BepInEx 插件",
                Detail = "该模组依赖 Special K 材质注入工具，并非普通 BepInEx DLL 插件。",
                Suggestion = "请按作者说明配置 Special K，无需依赖 BepInEx 加载。",
                AffectedMods = new List<string> { "Kingdom Hearts Mod (#24)" }
            });
        }
    }

    private static void AddPairConflictIfBothEnabled(
        Dictionary<int, string> enabled,
        CompatibilityReport report,
        int idA,
        int idB,
        string title,
        string detail,
        string suggestion)
    {
        if (enabled.TryGetValue(idA, out var nameA) && enabled.TryGetValue(idB, out var nameB))
        {
            report.Issues.Add(new CompatibilityIssue
            {
                Severity = CompatibilitySeverity.Warning,
                Category = "已知冲突",
                Title = title,
                Detail = detail,
                Suggestion = suggestion,
                AffectedMods = new List<string> { $"{nameA} (#{idA})", $"{nameB} (#{idB})" }
            });
        }
    }

    private static void CheckStaleMods(
        string gameDir,
        List<PluginModItem> enabledPlugins,
        AppSettings settings,
        Dictionary<int, OnlineModInfo> catalogMap,
        CompatibilityReport report)
    {
        var gameAssembly = Path.Combine(gameDir, "GameAssembly.dll");
        var gameExe = Path.Combine(gameDir, GameLocator.GameExecutableName);
        DateTime gameBuildTime = File.Exists(gameAssembly)
            ? File.GetLastWriteTime(gameAssembly)
            : (File.Exists(gameExe) ? File.GetLastWriteTime(gameExe) : default);

        if (gameBuildTime == default) return;

        var enabledKeys = new HashSet<string>(enabledPlugins.Select(p => p.RelativeKey), StringComparer.OrdinalIgnoreCase);

        foreach (var rec in settings.InstalledMods)
        {
            if (!rec.PluginKeys.Any(k => enabledKeys.Contains(k))) continue;

            DateTime updatedAt = rec.NexusUpdatedAt ?? default;
            if (rec.NexusModId.HasValue && catalogMap.TryGetValue(rec.NexusModId.Value, out var online) && online.UpdatedAt != default)
            {
                updatedAt = online.UpdatedAt;
            }
            if (updatedAt == default) continue;

            var ageDays = (DateTime.Now - updatedAt).TotalDays;
            if (ageDays > 90 && gameBuildTime > updatedAt.AddDays(30))
            {
                report.Issues.Add(new CompatibilityIssue
                {
                    Severity = CompatibilitySeverity.Warning,
                    Category = "版本时效",
                    Title = $"模组长期未更新：{rec.Name}",
                    Detail = $"最后更新日期为 {updatedAt:yyyy-MM-dd}（距今约 {(int)ageDays} 天），早于当前游戏构建时间（{gameBuildTime:yyyy-MM-dd}），可能存在方法签名变动风险。",
                    Suggestion = "建议先进入单人局实测是否报错，或关注作者是否发布了新版。",
                    AffectedMods = new List<string> { rec.Name }
                });
            }
        }
    }

    private static void CheckLastRunLogs(
        string gameDir,
        List<PluginModItem> enabledPlugins,
        List<PluginModItem> disabledPlugins,
        CompatibilityReport report)
    {
        var logPath = LogService.GetBepInExLogPath(gameDir);
        if (string.IsNullOrEmpty(logPath)) return;

        List<LogLine> lines;
        try
        {
            lines = LogService.ReadLog(logPath);
        }
        catch
        {
            return;
        }

        var errorLines = lines.Where(l =>
            l.Level is LogLevel.Error or LogLevel.Fatal ||
            RuntimeErrorKeywords.Any(k => l.Text.Contains(k, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (errorLines.Count == 0) return;

        var grouped = new Dictionary<string, List<LogLine>>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in errorLines)
        {
            var m = LogTagRegex.Match(line.Text);
            if (!m.Success) continue;
            var source = m.Groups[1].Value.Trim();
            if (string.IsNullOrWhiteSpace(source)) continue;
            if (!grouped.TryGetValue(source, out var list))
            {
                list = new List<LogLine>();
                grouped[source] = list;
            }
            list.Add(line);
        }

        if (grouped.Count == 0)
        {
            // Fallback: untagged error lines
            var sample = errorLines[0].Text.Trim();
            if (sample.Length > 180) sample = sample[..180] + "…";
            report.Issues.Add(new CompatibilityIssue
            {
                Severity = CompatibilitySeverity.Error,
                Category = "运行日志",
                Title = $"上次运行日志发现 {errorLines.Count} 条异常",
                Detail = $"示例：{sample}",
                Suggestion = "点击右侧按钮跳转「日志排查」查看完整堆栈。",
                QuickActionKind = CompatibilityQuickActionKind.OpenLogs,
                QuickActionLabel = "打开日志排查"
            });
            return;
        }

        foreach (var kv in grouped.OrderByDescending(k => k.Value.Count).Take(5))
        {
            var source = kv.Key;
            var normSrc = ModAutoMatcherService.NormalizeToken(source, stripPrefix: false);

            bool matchesDisabled = normSrc.Length >= 3 && disabledPlugins.Any(p =>
            {
                var dispNorm = ModAutoMatcherService.NormalizeToken(p.DisplayName, stripPrefix: false);
                var stemNorm = ModAutoMatcherService.NormalizeToken(Path.GetFileNameWithoutExtension(p.RelativeKey), stripPrefix: false);
                return (dispNorm.Length >= 3 && (dispNorm.Contains(normSrc, StringComparison.OrdinalIgnoreCase) || normSrc.Contains(dispNorm, StringComparison.OrdinalIgnoreCase))) ||
                       (stemNorm.Length >= 3 && (stemNorm.Contains(normSrc, StringComparison.OrdinalIgnoreCase) || normSrc.Contains(stemNorm, StringComparison.OrdinalIgnoreCase)));
            });

            bool matchesEnabled = normSrc.Length >= 3 && enabledPlugins.Any(p =>
            {
                var dispNorm = ModAutoMatcherService.NormalizeToken(p.DisplayName, stripPrefix: false);
                var stemNorm = ModAutoMatcherService.NormalizeToken(Path.GetFileNameWithoutExtension(p.RelativeKey), stripPrefix: false);
                return (dispNorm.Length >= 3 && (dispNorm.Contains(normSrc, StringComparison.OrdinalIgnoreCase) || normSrc.Contains(dispNorm, StringComparison.OrdinalIgnoreCase))) ||
                       (stemNorm.Length >= 3 && (stemNorm.Contains(normSrc, StringComparison.OrdinalIgnoreCase) || normSrc.Contains(stemNorm, StringComparison.OrdinalIgnoreCase)));
            });

            var firstText = kv.Value[0].Text.Trim();
            if (firstText.Length > 180) firstText = firstText[..180] + "…";

            report.Issues.Add(new CompatibilityIssue
            {
                Severity = (matchesDisabled && !matchesEnabled) ? CompatibilitySeverity.Info : CompatibilitySeverity.Error,
                Category = "运行日志",
                Title = (matchesDisabled && !matchesEnabled)
                    ? $"旧日志报错（对应插件当前已禁用）：{source}"
                    : $"上次运行报错：{source}（{kv.Value.Count} 条）",
                Detail = $"首条异常：{firstText}",
                Suggestion = "点击右侧按钮打开「日志排查」（已自动过滤 Error / Fatal）查看上下文。",
                AffectedMods = new List<string> { source },
                QuickActionKind = CompatibilityQuickActionKind.OpenLogs,
                QuickActionLabel = "打开日志排查"
            });
        }
    }

    private static void CheckMultiplayerSafety(
        List<PluginModItem> enabledPlugins,
        Dictionary<int, string> enabledModIdToName,
        AppSettings settings,
        CompatibilityReport report)
    {
        var flagged = new List<string>();
        var coveredPluginKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rec in settings.InstalledMods)
        {
            if (rec.NexusModId.HasValue && enabledModIdToName.ContainsKey(rec.NexusModId.Value))
            {
                foreach (var k in rec.PluginKeys) coveredPluginKeys.Add(k);
            }
        }

        foreach (var kv in enabledModIdToName)
        {
            if (GameplayModIds.Contains(kv.Key) && !flagged.Contains(kv.Value, StringComparer.OrdinalIgnoreCase))
            {
                flagged.Add(kv.Value);
            }
        }

        foreach (var p in enabledPlugins)
        {
            if (coveredPluginKeys.Contains(p.RelativeKey)) continue;
            var knownId = ModAutoMatcherService.TryGetKnownModIdByPlugin(p);
            if (knownId.HasValue && enabledModIdToName.ContainsKey(knownId.Value)) continue;

            var checkText = p.DisplayName + " " + p.RelativeKey;
            if (GameplayNameKeywords.Any(k => checkText.Contains(k, StringComparison.OrdinalIgnoreCase)) &&
                !flagged.Any(f => f.Contains(p.DisplayName, StringComparison.OrdinalIgnoreCase)))
            {
                flagged.Add(p.DisplayName);
            }
        }

        if (flagged.Count > 0)
        {
            report.Issues.Add(new CompatibilityIssue
            {
                Severity = CompatibilitySeverity.Info,
                Category = "联机提醒",
                Title = $"包含 {flagged.Count} 个可能影响玩法/数值的模组",
                Detail = "以下已启用模组会修改局内玩法、商店或数值机制：",
                Suggestion = "与好友联机时请确保双方启用相同模组；匹配路人可直接点击「以纯净原版启动」。",
                AffectedMods = flagged,
                QuickActionKind = CompatibilityQuickActionKind.LaunchVanilla,
                QuickActionLabel = "以纯净原版启动"
            });
        }
    }
}
