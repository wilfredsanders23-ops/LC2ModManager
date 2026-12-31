using System.Collections.Concurrent;

namespace LC2ModManager.Services;

public sealed class DownloadWatcherService : IDisposable
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip",
        ".rar",
        ".7z",
        ".dll"
    };

    private readonly ConcurrentDictionary<string, DateTime> _recentlyHandled = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _watcher;

    public event Action<string>? FileCompleted;

    public bool IsWatching => _watcher?.EnableRaisingEvents == true;

    public void Start(string folderPath)
    {
        Stop();
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;

        var watcher = new FileSystemWatcher(folderPath)
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
            IncludeSubdirectories = false,
            Filter = "*.*"
        };

        watcher.Created += OnFileEvent;
        watcher.Renamed += (_, e) => OnCandidateFile(e.FullPath);
        watcher.EnableRaisingEvents = true;
        _watcher = watcher;
    }

    public void Stop()
    {
        if (_watcher == null) return;
        try
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
        }
        catch
        {
            // Ignore disposal errors
        }
        _watcher = null;
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        OnCandidateFile(e.FullPath);
    }

    private void OnCandidateFile(string fullPath)
    {
        var ext = Path.GetExtension(fullPath);
        if (!AllowedExtensions.Contains(ext)) return;

        // Deduplicate rapid events for the same file within 4 seconds
        var now = DateTime.UtcNow;
        if (_recentlyHandled.TryGetValue(fullPath, out var last) && (now - last).TotalSeconds < 4)
        {
            return;
        }
        _recentlyHandled[fullPath] = now;

        _ = Task.Run(async () =>
        {
            if (await WaitUntilReadableAsync(fullPath))
            {
                FileCompleted?.Invoke(fullPath);
            }
        });
    }

    private static async Task<bool> WaitUntilReadableAsync(string fullPath)
    {
        for (int attempt = 0; attempt < 25; attempt++)
        {
            try
            {
                if (!File.Exists(fullPath)) return false;
                var info = new FileInfo(fullPath);
                if (info.Length > 0)
                {
                    using var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (fs.Length > 0)
                    {
                        await Task.Delay(250);
                        return true;
                    }
                }
            }
            catch
            {
                // Still being written/locked by browser
            }
            await Task.Delay(350);
        }
        return false;
    }

    public void Dispose() => Stop();
}
