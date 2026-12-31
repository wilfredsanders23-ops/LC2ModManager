using System.Text;
using System.Text.RegularExpressions;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public static class LogService
{
    private static readonly Regex BepInExLevelRegex = new(
        @"^\s*\[(Debug|Info|Message|Warning|Error|Fatal)\s*:",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string? GetBepInExLogPath(string? gameDir)
    {
        if (string.IsNullOrWhiteSpace(gameDir)) return null;
        var path = Path.Combine(gameDir, "BepInEx", "LogOutput.log");
        return File.Exists(path) ? path : null;
    }

    public static string GetUnityPlayerLogPath()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfile, "AppData", "LocalLow", "HunterStudio", "LostCastle2", "Player.log");
    }

    public static List<LogLine> ReadLog(string? filePath)
    {
        var result = new List<LogLine>();
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return result;
        }

        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        int lineNo = 1;
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            result.Add(new LogLine
            {
                LineNumber = lineNo++,
                Level = ClassifyLine(line),
                Text = line
            });
        }

        return result;
    }

    public static LogLevel ClassifyLine(string line)
    {
        var match = BepInExLevelRegex.Match(line);
        if (match.Success)
        {
            return match.Groups[1].Value.ToLowerInvariant() switch
            {
                "fatal" => LogLevel.Fatal,
                "error" => LogLevel.Error,
                "warning" => LogLevel.Warning,
                "message" => LogLevel.Message,
                "debug" => LogLevel.Debug,
                _ => LogLevel.Info
            };
        }

        if (line.Contains("NullReferenceException", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("Exception:", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("Crash!!!", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("ERROR", StringComparison.Ordinal))
        {
            return LogLevel.Error;
        }

        if (line.Contains("Warning", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("WARN", StringComparison.Ordinal))
        {
            return LogLevel.Warning;
        }

        return LogLevel.Info;
    }
}
