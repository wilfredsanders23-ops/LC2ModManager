namespace LC2ModManager.Models;

public enum CompatibilitySeverity
{
    Error,
    Warning,
    Info
}

public enum CompatibilityQuickActionKind
{
    None,
    EnableMod,
    DisableMod,
    OpenLogs,
    OpenOnlineStore,
    LaunchVanilla
}

public sealed class CompatibilityIssue
{
    public CompatibilitySeverity Severity { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public string Suggestion { get; set; } = string.Empty;
    public List<string> AffectedMods { get; set; } = new();
    public CompatibilityQuickActionKind QuickActionKind { get; set; } = CompatibilityQuickActionKind.None;
    public string QuickActionLabel { get; set; } = string.Empty;
    public string QuickActionTarget { get; set; } = string.Empty;
}

public sealed class PluginAssemblyInspection
{
    public string RelativeKey { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    public bool IsManagedAssembly { get; set; }
    public bool IsNativeDll { get; set; }
    public bool IsInvalidPe { get; set; }
    public string AssemblyName { get; set; } = string.Empty;
    public List<string> ReferencedAssemblyNames { get; set; } = new();
    public bool TargetsMonoBepInEx { get; set; }
    public bool TargetsIl2CppBepInEx { get; set; }
    public List<(string Guid, string Name, string Version)> BepInPlugins { get; set; } = new();
    public List<(string Guid, bool IsHard)> BepInDependencies { get; set; } = new();
}

public sealed class CompatibilityReport
{
    public DateTime CheckedAt { get; set; } = DateTime.Now;
    public int TotalEnabledPlugins { get; set; }
    public int InspectedAssemblies { get; set; }
    public List<CompatibilityIssue> Issues { get; set; } = new();

    public int ErrorCount => Issues.Count(i => i.Severity == CompatibilitySeverity.Error);
    public int WarningCount => Issues.Count(i => i.Severity == CompatibilitySeverity.Warning);
    public int InfoCount => Issues.Count(i => i.Severity == CompatibilitySeverity.Info);
    public bool IsClean => ErrorCount == 0 && WarningCount == 0;
}
