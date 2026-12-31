namespace LC2ModManager.Models;

public sealed class CfgDocument
{
    public string FilePath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public List<string> RawLines { get; set; } = new();
    public List<CfgSection> Sections { get; set; } = new();
    public string LineEnding { get; set; } = "\r\n";
    public bool HasTrailingNewline { get; set; } = true;
    public DateTime LastModified { get; set; }
}

public sealed class CfgSection
{
    public string Name { get; set; } = string.Empty;
    public List<CfgEntry> Entries { get; set; } = new();
}

public sealed class CfgEntry
{
    public string Section { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string DefaultValue { get; set; } = string.Empty;
    public string SettingType { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> AcceptableValues { get; set; } = new();
    public string? RangeMin { get; set; }
    public string? RangeMax { get; set; }
    public int LineIndex { get; set; }

    public bool IsBoolean =>
        SettingType.Equals("Boolean", StringComparison.OrdinalIgnoreCase) ||
        SettingType.Equals("bool", StringComparison.OrdinalIgnoreCase) ||
        (string.IsNullOrEmpty(SettingType) &&
         (Value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
          Value.Equals("false", StringComparison.OrdinalIgnoreCase)));

    public bool HasAcceptableValues => AcceptableValues.Count > 0;

    public bool HasRange => !string.IsNullOrEmpty(RangeMin) && !string.IsNullOrEmpty(RangeMax);
}
