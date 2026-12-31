namespace LC2ModManager.Models;

public sealed class InstalledModRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public int? NexusModId { get; set; }
    public int? NexusFileId { get; set; }
    public string GitHubRepo { get; set; } = string.Empty;
    public string GitHubReleaseUrl { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public string Author { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string PictureUrl { get; set; } = string.Empty;
    public DateTime? NexusUpdatedAt { get; set; }
    public DateTime InstalledAt { get; set; } = DateTime.UtcNow;
    public string SourceFileName { get; set; } = string.Empty;

    /// <summary>Relative paths under BepInEx/plugins without .disabled suffix.</summary>
    public List<string> PluginKeys { get; set; } = new();

    /// <summary>All files relative to BepInEx/ owned by this mod (excludes config/*.cfg).</summary>
    public List<string> ManagedFiles { get; set; } = new();

    /// <summary>Optional declarative manifest parsed from lc2mod.json inside the package.</summary>
    public Lc2ModManifest? Manifest { get; set; }
}
