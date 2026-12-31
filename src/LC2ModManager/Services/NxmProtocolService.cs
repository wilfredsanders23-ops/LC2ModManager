using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;
using LC2ModManager.Models;
using Microsoft.Win32;

namespace LC2ModManager.Services;

public static class NxmProtocolService
{
    public const string PipeName = "LC2ModManager_NXM_Pipe_v2";
    private const string RegistryKeyPath = @"Software\Classes\nxm";

    private static readonly Regex NxmPathRegex = new(
        @"^/?mods/(\d+)/files/(\d+)/?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static NxmLinkInfo? ParseNxmUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return null;
        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri)) return null;
        if (!uri.Scheme.Equals("nxm", StringComparison.OrdinalIgnoreCase)) return null;

        var match = NxmPathRegex.Match(uri.AbsolutePath);
        if (!match.Success) return null;

        if (!int.TryParse(match.Groups[1].Value, out int modId) ||
            !int.TryParse(match.Groups[2].Value, out int fileId))
        {
            return null;
        }

        string? key = null;
        long? expires = null;
        string? userId = null;

        var query = uri.Query.TrimStart('?');
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            if (idx <= 0) continue;
            var k = Uri.UnescapeDataString(pair[..idx]);
            var v = Uri.UnescapeDataString(pair[(idx + 1)..]);
            if (k.Equals("key", StringComparison.OrdinalIgnoreCase)) key = v;
            else if (k.Equals("expires", StringComparison.OrdinalIgnoreCase) && long.TryParse(v, out long exp)) expires = exp;
            else if (k.Equals("user_id", StringComparison.OrdinalIgnoreCase)) userId = v;
        }

        return new NxmLinkInfo
        {
            GameDomain = uri.Host,
            ModId = modId,
            FileId = fileId,
            Key = key,
            Expires = expires,
            UserId = userId
        };
    }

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
        root.SetValue(null, "URL:Nexus Mod Manager Protocol");
        root.SetValue("URL Protocol", string.Empty);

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

    public static bool TryForwardNxmToRunningInstance(string nxmUrl)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(timeout: 600);
            var bytes = Encoding.UTF8.GetBytes(nxmUrl);
            client.Write(bytes, 0, bytes.Length);
            client.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void StartPipeListener(Action<string> onNxmReceived, CancellationToken ct)
    {
        Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);

                    await server.WaitForConnectionAsync(ct);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var message = await reader.ReadToEndAsync(ct);
                    if (!string.IsNullOrWhiteSpace(message))
                    {
                        onNxmReceived(message.Trim());
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    await Task.Delay(300, ct).ConfigureAwait(false);
                }
            }
        }, ct);
    }
}
