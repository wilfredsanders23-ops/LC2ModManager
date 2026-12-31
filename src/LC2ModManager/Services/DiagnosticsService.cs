using System.Text;
using System.Text.RegularExpressions;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public static class DiagnosticsService
{
    public static string RedactPersonalInfo(
        string? text,
        string? userProfileOverride = null,
        string? userNameOverride = null)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var result = text;

        var profile = userProfileOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(profile))
        {
            result = result.Replace(profile, @"C:\Users\<User>", StringComparison.OrdinalIgnoreCase);
            var slashProfile = profile.Replace('\\', '/');
            result = result.Replace(slashProfile, "C:/Users/<User>", StringComparison.OrdinalIgnoreCase);
        }

        var userName = userNameOverride ?? Environment.UserName;
        if (!string.IsNullOrWhiteSpace(userName) && userName.Length >= 2)
        {
            var escaped = Regex.Escape(userName);
            result = Regex.Replace(result, $@"([\\/][Uu]sers[\\/]){escaped}([\\/]|$)", "$1<User>$2");
        }

        return result;
    }

    public static string BuildDiagnosticReport(
        string gameDir,
        AppSettings settings,
        CompatibilityReport? compatReport = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== LC2 Mod Manager {AppInfo.ShortVersion} 诊断报告 ===");
        sb.AppendLine($"生成时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"系统环境: {Environment.OSVersion}");

        var status = GameLocator.InspectGameDirectory(gameDir);
        sb.AppendLine($"游戏目录: {RedactPersonalInfo(gameDir)} ({(status.IsValid ? "有效" : "无效")})");
        sb.AppendLine($"BepInEx 6: {(status.IsBepInExInstalled ? "已安装" : "未安装")} | 版本: {(string.IsNullOrWhiteSpace(settings.InstalledBepInExVersion) ? "未知" : settings.InstalledBepInExVersion)}");
        sb.AppendLine($"启动模式: {(status.IsModModeActive ? "Mod 模式" : "原版模式")} | 启动方式: {(settings.LaunchViaSteam ? "Steam" : "直启 exe")}");
        sb.AppendLine($"当前方案: {settings.Presets.FirstOrDefault(p => p.Id == settings.ActivePresetId)?.Name ?? "默认"}");
        sb.AppendLine();

        var plugins = status.IsValid ? PluginManagerService.ScanPlugins(gameDir) : new List<PluginModItem>();
        var enabled = plugins.Where(p => p.Enabled).ToList();
        var disabled = plugins.Where(p => !p.Enabled).ToList();

        sb.AppendLine($"--- 已启用插件 ({enabled.Count}) / 已禁用 ({disabled.Count}) ---");
        foreach (var p in enabled)
        {
            var tracked = settings.InstalledMods.FirstOrDefault(r =>
                r.PluginKeys.Contains(p.RelativeKey, StringComparer.OrdinalIgnoreCase));
            var src = tracked != null
                ? (tracked.NexusModId.HasValue ? $"Nexus #{tracked.NexusModId}" : (!string.IsNullOrWhiteSpace(tracked.GitHubRepo) ? $"GitHub {tracked.GitHubRepo}" : "本地"))
                : "手动放入";
            sb.AppendLine($"  • {p.DisplayName} v{p.Version} [{src}] ({p.RelativeKey})");
        }

        if (compatReport != null && compatReport.Issues.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"--- 兼容性检测 (错误 {compatReport.ErrorCount} / 警告 {compatReport.WarningCount}) ---");
            foreach (var issue in compatReport.Issues.Take(12))
            {
                sb.AppendLine($"  [{issue.Severity}] {issue.Title}: {RedactPersonalInfo(issue.Detail)}");
            }
        }

        var logPath = LogService.GetBepInExLogPath(gameDir);
        if (!string.IsNullOrEmpty(logPath) && File.Exists(logPath))
        {
            try
            {
                var lines = LogService.ReadLog(logPath);
                var warns = lines
                    .Where(l => l.Level >= LogLevel.Warning)
                    .TakeLast(25)
                    .ToList();

                sb.AppendLine();
                sb.AppendLine($"--- 最近 Warning/Error 日志 ({warns.Count}) ---");
                foreach (var l in warns)
                {
                    sb.AppendLine($"  L{l.LineNumber}: {RedactPersonalInfo(l.Text)}");
                }
            }
            catch { }
        }

        return sb.ToString().TrimEnd();
    }
}
