namespace LC2ModManager.Models;

public sealed class ModPreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "默认方案";
    public List<string> EnabledPluginKeys { get; set; } = new();
}
