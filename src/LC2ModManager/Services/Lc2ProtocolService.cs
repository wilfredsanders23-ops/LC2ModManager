using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LC2ModManager.Services;

public enum Lc2UriActionKind
{
    Open,
    InstallGitHub,
    InstallNexus,
    ImportPreset
}

public sealed class Lc2UriAction
{
    public Lc2UriActionKind Kind { get; init; }
    public string? GitHubRepo { get; init; }
    public int? NexusModId { get; init; }
    public string? ShareCode { get; init; }
}

public static class Lc2ProtocolService
{
    public const string Scheme = "lc2mm";
    private const string RegistryKeyPath = @"Software\Classes\lc2mm";
    private const string ShareCodePrefix = "LC2P:";

    private static readonly Regex Base64UrlRegex = new(
        @"^[A-Za-z0-9_-]+$",
        RegexOptions.Compiled);

    public static bool IsRegistered(string? expectedExePath = null)
    {
        try
        {
            using var cmdKey = Registry.CurrentUser.OpenSubKey($@"{RegistryKeyPath}\shell\open\command");
            var val = cmdKey?.GetValue(null) as string;
            if (string.IsNullOrWhiteSpace(val)) return false;
            if (string.IsNullOrWhiteSpace(expectedExePath)) return val.Contains("LC2ModManager", StringComparison.OrdinalIgnoreCase);
            return val.Contains(expectedExePath, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static void RegisterProtocol(string exePath)
    {
        using var root = Registry.CurrentUser.CreateSubKey(RegistryKeyPath);
        root.SetValue(null, "URL:LC2 Mod Manager Protocol");
        root.SetValue("URL Protocol", string.Empty);

        using var icon = root.CreateSubKey("DefaultIcon");
        icon.SetValue(null, $"\"{exePath}\",0");

        using var cmd = root.CreateSubKey(@"shell\open\command");
        cmd.SetValue(null, $"\"{exePath}\" \"%1\"");
    }

    public static void UnregisterProtocol()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(RegistryKeyPath, throwOnMissingSubKey: false);
        }
        catch
        {
            // Ignore
        }
    }

    public static string BuildGitHubInstallLink(string repoSlug)
    {
        var normalized = GitHubModService.NormalizeRepoSlug(repoSlug);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ArgumentException($"Invalid GitHub repository slug: {repoSlug}", nameof(repoSlug));
        }
        return $"{Scheme}://install/github/{normalized}";
    }

    public static string BuildNexusInstallLink(int modId)
    {
        if (modId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(modId), "Nexus mod ID must be positive.");
        }
        return $"{Scheme}://install/nexus/{modId}";
    }

    public static string BuildPresetLink(string shareCode)
    {
        if (string.IsNullOrWhiteSpace(shareCode))
        {
            throw new ArgumentException("Share code cannot be empty.", nameof(shareCode));
        }

        var trimmed = shareCode.Trim();
        if (trimmed.StartsWith(ShareCodePrefix, StringComparison.Ordinal))
        {
            trimmed = trimmed[ShareCodePrefix.Length..];
        }

        var b64Url = trimmed.Replace('+', '-').Replace('/', '_').TrimEnd('=');
        return $"{Scheme}://preset/{b64Url}";
    }

    public static Lc2UriAction? ParseUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return null;
        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri)) return null;
        if (!uri.Scheme.Equals(Scheme, StringComparison.OrdinalIgnoreCase)) return null;

        var host = uri.Host.ToLowerInvariant();
        var segments = uri.AbsolutePath
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.UnescapeDataString)
            .ToArray();

        switch (host)
        {
            case "open":
                return new Lc2UriAction { Kind = Lc2UriActionKind.Open };

            case "install":
                if (segments.Length >= 3 && segments[0].Equals("github", StringComparison.OrdinalIgnoreCase))
                {
                    var owner = segments[1].Trim();
                    var repo = segments[2].Trim();
                    if (string.IsNullOrEmpty(owner) || string.IsNullOrEmpty(repo) ||
                        owner.Contains("..", StringComparison.Ordinal) ||
                        repo.Contains("..", StringComparison.Ordinal))
                    {
                        return null;
                    }

                    var slug = GitHubModService.NormalizeRepoSlug($"{owner}/{repo}");
                    if (string.IsNullOrEmpty(slug)) return null;

                    return new Lc2UriAction
                    {
                        Kind = Lc2UriActionKind.InstallGitHub,
                        GitHubRepo = slug
                    };
                }

                if (segments.Length >= 2 && segments[0].Equals("nexus", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(segments[1], out int modId) && modId > 0)
                    {
                        return new Lc2UriAction
                        {
                            Kind = Lc2UriActionKind.InstallNexus,
                            NexusModId = modId
                        };
                    }
                }
                return null;

            case "preset":
                string? code = segments.Length >= 1 ? string.Join("/", segments) : null;
                if (string.IsNullOrWhiteSpace(code))
                {
                    var query = uri.Query.TrimStart('?');
                    foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var idx = pair.IndexOf('=');
                        if (idx <= 0) continue;
                        var k = Uri.UnescapeDataString(pair[..idx]);
                        var v = Uri.UnescapeDataString(pair[(idx + 1)..]);
                        if (k.Equals("code", StringComparison.OrdinalIgnoreCase))
                        {
                            code = v;
                            break;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(code)) return null;
                code = code.Trim();

                if (code.StartsWith(ShareCodePrefix, StringComparison.Ordinal))
                {
                    return new Lc2UriAction
                    {
                        Kind = Lc2UriActionKind.ImportPreset,
                        ShareCode = code
                    };
                }

                if (!Base64UrlRegex.IsMatch(code)) return null;

                var b64 = code.Replace('-', '+').Replace('_', '/');
                var mod4 = b64.Length % 4;
                if (mod4 == 2) b64 += "==";
                else if (mod4 == 3) b64 += "=";
                else if (mod4 == 1) return null;

                return new Lc2UriAction
                {
                    Kind = Lc2UriActionKind.ImportPreset,
                    ShareCode = ShareCodePrefix + b64
                };

            default:
                return null;
        }
    }
}
