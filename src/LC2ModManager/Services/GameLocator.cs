using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LC2ModManager.Services;

public sealed class GameDirectoryStatus
{
    public bool IsValid { get; init; }
    public bool HasWinHttp { get; init; }
    public bool HasWinHttpDisabled { get; init; }
    public bool HasDoorstopConfig { get; init; }
    public bool DoorstopEnabled { get; init; }
    public bool HasBepInExCore { get; init; }
    public bool HasPluginsDir { get; init; }
    public bool HasRogueWinmm { get; init; }
    public bool IsGameRunning { get; init; }

    public bool IsBepInExInstalled => (HasWinHttp || HasWinHttpDisabled) && HasDoorstopConfig && HasBepInExCore;
    public bool IsModModeActive => IsBepInExInstalled && HasWinHttp && DoorstopEnabled;
}

public static class GameLocator
{
    public const string GameExecutableName = "LostCastle2.exe";
    public const string SteamAppId = "2445690";
    public const string AppManifestName = "appmanifest_2445690.acf";
    private const string GameFolderName = "Lost Castle 2";

    private static readonly Regex VdfModernPathRegex = new(
        "\"path\"\\s+\"([^\"]+)\"",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex VdfLegacyPathRegex = new(
        "^\\s*\"\\d+\"\\s+\"([A-Za-z]:[^\"]+)\"",
        RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex AcfInstallDirRegex = new(
        "\"installdir\"\\s+\"([^\"]+)\"",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly string[] CommonSteamSubDirs =
    {
        @"Program Files (x86)\Steam",
        @"Program Files\Steam",
        "Steam",
        "SteamLibrary",
        @"Games\Steam",
        @"Games\SteamLibrary"
    };

    public static bool ValidateGameDirectory(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return false;
        try
        {
            return Directory.Exists(dir) && File.Exists(Path.Combine(dir, GameExecutableName));
        }
        catch
        {
            return false;
        }
    }

    public static List<string> ParseVdfLibraryPaths(string? vdfText)
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(vdfText)) return results;

        void AddPath(string raw)
        {
            var normalized = raw.Replace(@"\\", @"\").Replace('/', Path.DirectorySeparatorChar).Trim();
            if (string.IsNullOrWhiteSpace(normalized)) return;
            if (seen.Add(normalized)) results.Add(normalized);
        }

        foreach (Match m in VdfModernPathRegex.Matches(vdfText))
        {
            AddPath(m.Groups[1].Value);
        }
        foreach (Match m in VdfLegacyPathRegex.Matches(vdfText))
        {
            AddPath(m.Groups[1].Value);
        }

        return results;
    }

    public static string? ParseInstallDirFromAppManifest(string? acfText)
    {
        if (string.IsNullOrWhiteSpace(acfText)) return null;
        var match = AcfInstallDirRegex.Match(acfText);
        if (!match.Success) return null;
        var dirName = match.Groups[1].Value.Trim();
        return string.IsNullOrWhiteSpace(dirName) ? null : dirName;
    }

    public static string? FindGameInSteamLibrary(string? libraryRoot)
    {
        if (string.IsNullOrWhiteSpace(libraryRoot)) return null;
        try
        {
            var normalized = libraryRoot.Replace('/', Path.DirectorySeparatorChar).Trim();
            var steamApps = Path.Combine(normalized, "steamapps");
            if (!Directory.Exists(steamApps)) return null;

            // 1. Prefer Steam's appmanifest_2445690.acf for exact installdir name
            var manifestPath = Path.Combine(steamApps, AppManifestName);
            if (File.Exists(manifestPath))
            {
                var acf = File.ReadAllText(manifestPath);
                var installDirName = ParseInstallDirFromAppManifest(acf);
                if (!string.IsNullOrWhiteSpace(installDirName))
                {
                    var fromManifest = Path.Combine(steamApps, "common", installDirName);
                    if (ValidateGameDirectory(fromManifest))
                    {
                        return fromManifest;
                    }
                }
            }

            // 2. Fallback to standard folder name
            var standardCandidate = Path.Combine(steamApps, "common", GameFolderName);
            if (ValidateGameDirectory(standardCandidate))
            {
                return standardCandidate;
            }
        }
        catch
        {
            // Non-fatal
        }

        return null;
    }

    public static string? FindGameInSteamRoot(string? steamRoot)
    {
        if (string.IsNullOrWhiteSpace(steamRoot)) return null;
        try
        {
            var normalized = steamRoot.Replace('/', Path.DirectorySeparatorChar).Trim();

            var direct = FindGameInSteamLibrary(normalized);
            if (!string.IsNullOrEmpty(direct)) return direct;

            var vdfCandidates = new[]
            {
                Path.Combine(normalized, "steamapps", "libraryfolders.vdf"),
                Path.Combine(normalized, "config", "libraryfolders.vdf")
            };

            foreach (var vdfPath in vdfCandidates)
            {
                if (!File.Exists(vdfPath)) continue;
                var text = File.ReadAllText(vdfPath);
                foreach (var libPath in ParseVdfLibraryPaths(text))
                {
                    var found = FindGameInSteamLibrary(libPath);
                    if (!string.IsNullOrEmpty(found)) return found;
                }
            }
        }
        catch
        {
            // Non-fatal
        }

        return null;
    }

    public static List<string> DiscoverSteamRoots(string? gameDir = null)
    {
        var steamRoots = new List<string>();
        void AddSteamRoot(string? p)
        {
            if (string.IsNullOrWhiteSpace(p)) return;
            var norm = p.Replace('/', Path.DirectorySeparatorChar).Trim().TrimEnd(Path.DirectorySeparatorChar);
            if (string.IsNullOrWhiteSpace(norm)) return;
            if (!steamRoots.Contains(norm, StringComparer.OrdinalIgnoreCase))
            {
                steamRoots.Add(norm);
            }
        }

        // 1. Walk up from gameDir looking for a steamapps/.. root that contains userdata
        if (!string.IsNullOrWhiteSpace(gameDir))
        {
            try
            {
                var current = new DirectoryInfo(gameDir);
                for (int i = 0; i < 4 && current != null; i++)
                {
                    if (current.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase) && current.Parent != null)
                    {
                        var candidate = current.Parent.FullName;
                        if (Directory.Exists(Path.Combine(candidate, "userdata")))
                        {
                            AddSteamRoot(candidate);
                        }
                        break;
                    }
                    current = current.Parent;
                }
            }
            catch { }
        }

        // 2. HKCU SteamPath / SteamExe
        try
        {
            using var hkcu = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            AddSteamRoot(hkcu?.GetValue("SteamPath") as string);
            var steamExe = hkcu?.GetValue("SteamExe") as string;
            if (!string.IsNullOrWhiteSpace(steamExe))
            {
                AddSteamRoot(Path.GetDirectoryName(steamExe.Replace('/', Path.DirectorySeparatorChar)));
            }
        }
        catch { }

        // 3. HKLM 32/64 InstallPath
        foreach (var sub in new[] { @"SOFTWARE\WOW6432Node\Valve\Steam", @"SOFTWARE\Valve\Steam" })
        {
            try
            {
                using var hklm = Registry.LocalMachine.OpenSubKey(sub);
                AddSteamRoot(hklm?.GetValue("InstallPath") as string);
            }
            catch { }
        }

        return steamRoots.Where(Directory.Exists).ToList();
    }

    public static string DetectGameDirectory()
    {
        // Stage 1: Ancestor scan (when placed inside or next to the game folder)
        try
        {
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 6 && current != null; i++)
            {
                if (ValidateGameDirectory(current.FullName))
                {
                    return current.FullName;
                }
                current = current.Parent;
            }
        }
        catch
        {
            // Non-fatal
        }

        // Stage 2: Windows Uninstall Registry keys for Steam App 2445690
        var uninstallKeys = new[]
        {
            (Registry.LocalMachine, $@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App {SteamAppId}"),
            (Registry.LocalMachine, $@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Steam App {SteamAppId}")
        };
        foreach (var (hive, subKeyPath) in uninstallKeys)
        {
            try
            {
                using var key = hive.OpenSubKey(subKeyPath);
                var loc = key?.GetValue("InstallLocation") as string;
                if (ValidateGameDirectory(loc))
                {
                    return loc!;
                }
            }
            catch
            {
                // Non-fatal
            }
        }

        // Stage 3: Steam installation roots from Windows Registry (HKCU + HKLM 32/64)
        var steamRoots = DiscoverSteamRoots();
        foreach (var root in steamRoots)
        {
            var found = FindGameInSteamRoot(root);
            if (!string.IsNullOrEmpty(found))
            {
                return found;
            }
        }

        // Stage 4: Fallback scan across ready fixed drives for common Steam/SteamLibrary locations
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                foreach (var rel in CommonSteamSubDirs)
                {
                    var candidateRoot = Path.Combine(drive.RootDirectory.FullName, rel);
                    if (!Directory.Exists(candidateRoot)) continue;
                    var found = FindGameInSteamRoot(candidateRoot) ?? FindGameInSteamLibrary(candidateRoot);
                    if (!string.IsNullOrEmpty(found))
                    {
                        return found;
                    }
                }
            }
        }
        catch
        {
            // Non-fatal
        }

        return string.Empty;
    }

    public static bool IsGameRunning()
    {
        try
        {
            return Process.GetProcessesByName("LostCastle2").Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public static GameDirectoryStatus InspectGameDirectory(string? dir)
    {
        var valid = ValidateGameDirectory(dir);
        if (!valid || string.IsNullOrWhiteSpace(dir))
        {
            return new GameDirectoryStatus
            {
                IsValid = false,
                IsGameRunning = IsGameRunning()
            };
        }

        var doorstopPath = Path.Combine(dir, "doorstop_config.ini");
        var hasDoorstop = File.Exists(doorstopPath);

        return new GameDirectoryStatus
        {
            IsValid = true,
            HasWinHttp = File.Exists(Path.Combine(dir, "winhttp.dll")),
            HasWinHttpDisabled = File.Exists(Path.Combine(dir, "winhttp.dll.disabled")),
            HasDoorstopConfig = hasDoorstop,
            DoorstopEnabled = hasDoorstop && DoorstopService.ReadDoorstopEnabled(doorstopPath),
            HasBepInExCore = Directory.Exists(Path.Combine(dir, "BepInEx", "core")),
            HasPluginsDir = Directory.Exists(Path.Combine(dir, "BepInEx", "plugins")),
            HasRogueWinmm = File.Exists(Path.Combine(dir, "winmm.dll")),
            IsGameRunning = IsGameRunning()
        };
    }
}
