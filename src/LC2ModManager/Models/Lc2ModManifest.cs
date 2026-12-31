using System.Text.Json.Serialization;

namespace LC2ModManager.Models;

/// <summary>
/// Optional declarative manifest placed by mod authors in a mod archive or GitHub repository root (lc2mod.json).
/// Schema format is free for any mod to use regardless of the mod's own license.
/// </summary>
public sealed class Lc2ModManifest
{
    [JsonPropertyName("schema")]
    public int Schema { get; set; } = 1;

    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("name_zh")]
    public string NameZh { get; set; } = string.Empty;

    [JsonPropertyName("author")]
    public string Author { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("summary")]
    public string Summary { get; set; } = string.Empty;

    [JsonPropertyName("summary_zh")]
    public string SummaryZh { get; set; } = string.Empty;

    [JsonPropertyName("websiteUrl")]
    public string WebsiteUrl { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;

    [JsonPropertyName("categories")]
    public List<string> Categories { get; set; } = new();

    [JsonPropertyName("coopSafe")]
    public bool? CoopSafe { get; set; }

    [JsonPropertyName("cover")]
    public string Cover { get; set; } = string.Empty;

    [JsonPropertyName("configFile")]
    public string ConfigFile { get; set; } = string.Empty;

    [JsonPropertyName("dependencies")]
    public List<string> Dependencies { get; set; } = new();

    [JsonPropertyName("conflicts")]
    public List<string> Conflicts { get; set; } = new();

    [JsonPropertyName("configSections")]
    public Dictionary<string, string> ConfigSections { get; set; } = new();

    [JsonPropertyName("configLabels")]
    public Dictionary<string, Lc2ConfigLabelManifest> ConfigLabels { get; set; } = new();

    public string GetDisplayName(bool useChinese)
    {
        if (useChinese && !string.IsNullOrWhiteSpace(NameZh)) return NameZh.Trim();
        if (!string.IsNullOrWhiteSpace(Name)) return Name.Trim();
        return NameZh.Trim();
    }

    public string GetDisplaySummary(bool useChinese)
    {
        if (useChinese && !string.IsNullOrWhiteSpace(SummaryZh)) return SummaryZh.Trim();
        if (!string.IsNullOrWhiteSpace(Summary)) return Summary.Trim();
        return SummaryZh.Trim();
    }

    public HashSet<string> GetAllCategoryTokens()
    {
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(Category))
        {
            foreach (var part in Category.Split(new[] { ',', ';', '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var trimmed = part.Trim().ToLowerInvariant();
                if (!string.IsNullOrEmpty(trimmed)) tokens.Add(trimmed);
            }
        }
        if (Categories != null)
        {
            foreach (var raw in Categories)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var trimmed = raw.Trim().ToLowerInvariant();
                if (!string.IsNullOrEmpty(trimmed)) tokens.Add(trimmed);
            }
        }
        return tokens;
    }

    public bool HasAnyUsefulMetadata() =>
        !string.IsNullOrWhiteSpace(Id) ||
        !string.IsNullOrWhiteSpace(Name) ||
        !string.IsNullOrWhiteSpace(NameZh) ||
        !string.IsNullOrWhiteSpace(Summary) ||
        !string.IsNullOrWhiteSpace(SummaryZh) ||
        !string.IsNullOrWhiteSpace(Category) ||
        (Categories != null && Categories.Count > 0) ||
        CoopSafe.HasValue ||
        !string.IsNullOrWhiteSpace(Cover) ||
        !string.IsNullOrWhiteSpace(ConfigFile) ||
        (Dependencies != null && Dependencies.Count > 0) ||
        (Conflicts != null && Conflicts.Count > 0) ||
        (ConfigSections != null && ConfigSections.Count > 0) ||
        (ConfigLabels != null && ConfigLabels.Count > 0);
}

public sealed class Lc2ConfigLabelManifest
{
    [JsonPropertyName("zh")]
    public string Zh { get; set; } = string.Empty;

    [JsonPropertyName("en")]
    public string En { get; set; } = string.Empty;

    [JsonPropertyName("desc_zh")]
    public string DescZh { get; set; } = string.Empty;

    [JsonPropertyName("desc_en")]
    public string DescEn { get; set; } = string.Empty;
}
