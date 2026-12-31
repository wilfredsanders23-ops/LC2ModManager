using System.Diagnostics;
using System.Net.Http;
using System.Text.RegularExpressions;
using LC2ModManager.Models;

namespace LC2ModManager.Services;

public static class BepInExDownloaderService
{
    public const string ProjectPageUrl = "https://builds.bepinex.dev/projects/bepinex_be";
    private const string BaseHost = "https://builds.bepinex.dev";

    private static readonly Regex ZipHrefRegex = new(
        @"href=""([^""]*BepInEx-Unity\.IL2CPP-win-x64[^""]*\.zip)""",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex BuildLabelRegex = new(
        @"6\.0\.0-be\.(\d+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMinutes(3)
    };

    static BepInExDownloaderService()
    {
        Http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", AppInfo.UserAgent);
    }

    public static async Task<BepInExReleaseInfo?> FetchLatestReleaseAsync(CancellationToken ct = default)
    {
        var html = await Http.GetStringAsync(ProjectPageUrl, ct);
        return ParseLatestReleaseFromHtml(html);
    }

    public static BepInExReleaseInfo? ParseLatestReleaseFromHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        var match = ZipHrefRegex.Match(html);
        if (!match.Success) return null;

        var href = match.Groups[1].Value;
        var downloadUrl = href.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? href
            : BaseHost + (href.StartsWith('/') ? href : "/" + href);

        var decoded = Uri.UnescapeDataString(href);
        var fileName = Path.GetFileName(decoded.Replace('/', Path.DirectorySeparatorChar));

        var buildMatch = BuildLabelRegex.Match(decoded);
        var buildNum = buildMatch.Success ? buildMatch.Groups[1].Value : string.Empty;
        var versionLabel = buildMatch.Success ? $"6.0.0-be.{buildNum}" : fileName;

        return new BepInExReleaseInfo
        {
            BuildNumber = buildNum,
            VersionLabel = versionLabel,
            FileName = fileName,
            DownloadUrl = downloadUrl
        };
    }

    public static string? ExtractBuildLabel(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var m = BuildLabelRegex.Match(raw);
        return m.Success ? $"6.0.0-be.{m.Groups[1].Value}" : null;
    }

    public static int? ExtractBuildNumber(string? versionLabel)
    {
        if (string.IsNullOrWhiteSpace(versionLabel)) return null;
        var m = BuildLabelRegex.Match(versionLabel);
        if (m.Success && int.TryParse(m.Groups[1].Value, out int n)) return n;
        return null;
    }

    public static string? DetectInstalledBepInExVersion(string? gameDir)
    {
        if (string.IsNullOrWhiteSpace(gameDir)) return null;
        var coreDll = Path.Combine(gameDir, "BepInEx", "core", "BepInEx.Core.dll");
        if (!File.Exists(coreDll)) return null;
        try
        {
            var vi = FileVersionInfo.GetVersionInfo(coreDll);
            return ExtractBuildLabel(vi.ProductVersion) ?? ExtractBuildLabel(vi.FileVersion);
        }
        catch
        {
            return null;
        }
    }

    public static bool IsNewerBuild(string? installedVersion, string? latestVersion)
    {
        var instNum = ExtractBuildNumber(installedVersion);
        var latestNum = ExtractBuildNumber(latestVersion);
        if (!latestNum.HasValue) return false;
        if (!instNum.HasValue) return false;
        return latestNum.Value > instNum.Value;
    }

    public static async Task DownloadAndInstallAsync(
        BepInExReleaseInfo release,
        string gameDir,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (!GameLocator.ValidateGameDirectory(gameDir))
        {
            throw new InvalidOperationException("游戏目录无效，未找到 LostCastle2.exe。");
        }

        if (GameLocator.IsGameRunning())
        {
            throw new InvalidOperationException("检测到 LostCastle2.exe 正在运行，请先关闭游戏再安装或更新 BepInEx 6。");
        }

        var tempZip = Path.Combine(Path.GetTempPath(), $"LC2MM_bep_{Guid.NewGuid():N}.zip");
        try
        {
            await NexusModsService.DownloadFileAsync(release.DownloadUrl, tempZip, progress, ct);
            DoorstopService.ExtractBepInExZipToGameDir(tempZip, gameDir);
        }
        finally
        {
            try
            {
                if (File.Exists(tempZip)) File.Delete(tempZip);
            }
            catch
            {
                // Best-effort cleanup
            }
        }
    }
}
