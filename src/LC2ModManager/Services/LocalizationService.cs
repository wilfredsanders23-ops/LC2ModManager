namespace LC2ModManager.Services;

public static class LocalizationService
{
    public static string CurrentLanguage { get; private set; } = "zh-CN";

    public static bool IsEnglish =>
        CurrentLanguage.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    public static void SetLanguage(string? lang)
    {
        CurrentLanguage = !string.IsNullOrWhiteSpace(lang) &&
                          lang.Trim().StartsWith("en", StringComparison.OrdinalIgnoreCase)
            ? "en-US"
            : "zh-CN";
    }

    public static string T(string zh, string en) => IsEnglish ? en : zh;
}
