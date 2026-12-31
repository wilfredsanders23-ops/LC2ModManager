namespace LC2ModManager.Models;

public sealed class PluginModItem
{
    public string RelativeKey { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public string Author { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string FolderGroup { get; set; } = string.Empty;
    public bool Enabled { get; set; }
}
