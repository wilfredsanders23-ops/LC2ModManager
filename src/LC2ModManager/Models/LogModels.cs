namespace LC2ModManager.Models;

public enum LogLevel
{
    Debug,
    Info,
    Message,
    Warning,
    Error,
    Fatal
}

public sealed class LogLine
{
    public int LineNumber { get; init; }
    public LogLevel Level { get; init; }
    public string Text { get; init; } = string.Empty;
}
