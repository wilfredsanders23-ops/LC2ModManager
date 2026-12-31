using System.Text;
using System.Text.RegularExpressions;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public static class CfgParser
{
    private static readonly Regex SectionRegex = new(@"^\s*\[(.+?)\]\s*$", RegexOptions.Compiled);
    private static readonly Regex SettingTypeRegex = new(@"^#\s*Setting type:\s*(.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex DefaultValueRegex = new(@"^#\s*Default value:\s*(.*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex AcceptableValuesRegex = new(@"^#\s*Acceptable values:\s*(.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex AcceptableRangeRegex = new(@"^#\s*Acceptable value range:\s*From\s+([^\s]+)\s+to\s+([^\s]+)\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex KeyValueRegex = new(@"^([^=#;]+?)\s*=\s*(.*)$", RegexOptions.Compiled);

    public static CfgDocument Parse(string filePath)
    {
        var rawText = File.ReadAllText(filePath, Encoding.UTF8);
        var lineEnding = rawText.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var hasTrailingNewline = rawText.EndsWith('\n');

        var lines = rawText.Replace("\r\n", "\n").Split('\n').ToList();
        if (hasTrailingNewline && lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        var doc = new CfgDocument
        {
            FilePath = filePath,
            FileName = Path.GetFileName(filePath),
            RawLines = lines,
            LineEnding = lineEnding,
            HasTrailingNewline = hasTrailingNewline,
            LastModified = File.GetLastWriteTime(filePath)
        };

        CfgSection? currentSection = null;
        var descBuffer = new List<string>();
        string pendingType = string.Empty;
        string pendingDefault = string.Empty;
        var pendingAcceptable = new List<string>();
        string? pendingMin = null;
        string? pendingMax = null;

        void ResetPending()
        {
            descBuffer.Clear();
            pendingType = string.Empty;
            pendingDefault = string.Empty;
            pendingAcceptable = new List<string>();
            pendingMin = null;
            pendingMax = null;
        }

        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var trimmed = line.Trim();

            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            var secMatch = SectionRegex.Match(line);
            if (secMatch.Success)
            {
                var secName = secMatch.Groups[1].Value.Trim();
                currentSection = doc.Sections.FirstOrDefault(s => s.Name.Equals(secName, StringComparison.Ordinal));
                if (currentSection == null)
                {
                    currentSection = new CfgSection { Name = secName };
                    doc.Sections.Add(currentSection);
                }
                ResetPending();
                continue;
            }

            if (trimmed.StartsWith("##", StringComparison.Ordinal))
            {
                descBuffer.Add(trimmed[2..].Trim());
                continue;
            }

            if (trimmed.StartsWith('#') || trimmed.StartsWith(';'))
            {
                var typeMatch = SettingTypeRegex.Match(trimmed);
                if (typeMatch.Success)
                {
                    pendingType = typeMatch.Groups[1].Value.Trim();
                    continue;
                }

                var defMatch = DefaultValueRegex.Match(trimmed);
                if (defMatch.Success)
                {
                    pendingDefault = defMatch.Groups[1].Value.Trim();
                    continue;
                }

                var rangeMatch = AcceptableRangeRegex.Match(trimmed);
                if (rangeMatch.Success)
                {
                    pendingMin = rangeMatch.Groups[1].Value.Trim();
                    pendingMax = rangeMatch.Groups[2].Value.Trim();
                    continue;
                }

                var accMatch = AcceptableValuesRegex.Match(trimmed);
                if (accMatch.Success)
                {
                    var rawValues = accMatch.Groups[1].Value;
                    // Skip "Multiple values can be set at the same time..." prefix notes if mixed
                    var valuesPart = rawValues;
                    if (rawValues.Contains(':'))
                    {
                        var idx = rawValues.LastIndexOf(':');
                        valuesPart = rawValues[(idx + 1)..];
                    }
                    pendingAcceptable = valuesPart
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .ToList();
                    continue;
                }

                continue;
            }

            var kvMatch = KeyValueRegex.Match(line);
            if (kvMatch.Success)
            {
                if (currentSection == null)
                {
                    currentSection = new CfgSection { Name = "General" };
                    doc.Sections.Add(currentSection);
                }

                var entry = new CfgEntry
                {
                    Section = currentSection.Name,
                    Key = kvMatch.Groups[1].Value.Trim(),
                    Value = kvMatch.Groups[2].Value.Trim(),
                    DefaultValue = pendingDefault,
                    SettingType = pendingType,
                    Description = string.Join(" ", descBuffer),
                    AcceptableValues = new List<string>(pendingAcceptable),
                    RangeMin = pendingMin,
                    RangeMax = pendingMax,
                    LineIndex = i
                };

                currentSection.Entries.Add(entry);
                ResetPending();
            }
        }

        return doc;
    }

    public static void Save(CfgDocument doc)
    {
        foreach (var section in doc.Sections)
        {
            foreach (var entry in section.Entries)
            {
                if (entry.LineIndex >= 0 && entry.LineIndex < doc.RawLines.Count)
                {
                    doc.RawLines[entry.LineIndex] = $"{entry.Key} = {entry.Value}";
                }
            }
        }

        var output = string.Join(doc.LineEnding, doc.RawLines);
        if (doc.HasTrailingNewline)
        {
            output += doc.LineEnding;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(doc.FilePath)!);
        File.WriteAllText(doc.FilePath, output, new UTF8Encoding(false));
    }
}
