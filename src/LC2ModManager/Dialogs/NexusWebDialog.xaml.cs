using System.Windows;
using LC2ModManager.Services;
using Microsoft.Web.WebView2.Core;

namespace LC2ModManager.Dialogs;

public partial class NexusWebDialog : Window
{
    private static CoreWebView2Environment? _sharedEnv;
    private static string? _sharedEnvDir;

    private readonly string _initialUrl;
    private readonly string _webView2DataDir;
    private readonly bool _autoCloseOnDownloadComplete;
    private readonly bool _hideOnDownloadStart;
    private string? _currentDownloadDir;
    private CoreWebView2DownloadOperation? _activeDownload;
    private bool _downloadInBackground;
    private bool _downloadCompleted;

    public string? DownloadedFilePath { get; private set; }
    public bool OpenExternalRequested { get; private set; }

    public event Action? DownloadStartedAndHidden;
    public event Action<string, double>? DownloadProgressChanged;
    public event Action<string>? DownloadCompleted;
    public event Action<string>? DownloadFailed;
    public event Action? ExternalFallbackRequested;

    public static void ResetCachedEnvironment()
    {
        _sharedEnv = null;
        _sharedEnvDir = null;
    }

    public NexusWebDialog(
        string initialUrl,
        string headerTitle,
        string hintText,
        string webView2DataDir,
        bool autoCloseOnDownloadComplete,
        bool hideOnDownloadStart = false)
    {
        InitializeComponent();
        DarkTitleBarHelper.EnableDarkTitleBar(this);

        _initialUrl = initialUrl;
        _webView2DataDir = webView2DataDir;
        _autoCloseOnDownloadComplete = autoCloseOnDownloadComplete;
        _hideOnDownloadStart = hideOnDownloadStart;

        Title = headerTitle;
        HeaderTitleText.Text = headerTitle;
        HintTextBlock.Text = hintText;

        Loaded += NexusWebDialog_Loaded;
        Closing += (_, _) =>
        {
            try
            {
                if (!_downloadInBackground &&
                    !_downloadCompleted &&
                    _activeDownload != null &&
                    _activeDownload.State == CoreWebView2DownloadState.InProgress)
                {
                    _activeDownload.Cancel();
                }
            }
            catch { }
        };
        Closed += (_, _) =>
        {
            try
            {
                Browser?.Dispose();
            }
            catch { }
        };
    }

    private async void NexusWebDialog_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_webView2DataDir);
            if (_sharedEnv == null || !string.Equals(_sharedEnvDir, _webView2DataDir, StringComparison.OrdinalIgnoreCase))
            {
                _sharedEnv = await CoreWebView2Environment.CreateAsync(userDataFolder: _webView2DataDir);
                _sharedEnvDir = _webView2DataDir;
            }
            await Browser.EnsureCoreWebView2Async(_sharedEnv);

            var core = Browser.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.AreDevToolsEnabled = false;

            core.NavigationCompleted += (_, _) =>
            {
                LoadingOverlay.Visibility = Visibility.Collapsed;
                BackBtn.IsEnabled = core.CanGoBack;
            };

            core.NewWindowRequested += (_, args) =>
            {
                if (!string.IsNullOrWhiteSpace(args.Uri))
                {
                    args.Handled = true;
                    core.Navigate(args.Uri);
                }
            };

            core.DownloadStarting += Core_DownloadStarting;
            core.Navigate(_initialUrl);
        }
        catch (Exception ex)
        {
            LoadingText.Text = $"内置浏览器初始化失败：{ex.Message}";
            var res = ThemedMessageDialog.Show(
                $"内置浏览器 (WebView2) 初始化失败：\n{ex.Message}\n\n是否改为在外部浏览器打开？",
                "内置浏览器不可用",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                this);
            if (res == MessageBoxResult.Yes)
            {
                OpenExternalRequested = true;
                ExternalFallbackRequested?.Invoke();
                CloseSafely();
            }
        }
    }

    private void Core_DownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        // Hide Edge's default popup and redirect straight into our temp folder
        e.Handled = true;

        var rawFileName = Path.GetFileName(e.ResultFilePath);
        if (string.IsNullOrWhiteSpace(rawFileName))
        {
            rawFileName = "nexus_mod.zip";
        }
        var safeFileName = string.Join("_", rawFileName.Split(Path.GetInvalidFileNameChars()));

        _currentDownloadDir = Path.Combine(Path.GetTempPath(), "LC2MM_wv2_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_currentDownloadDir);
        var targetPath = Path.Combine(_currentDownloadDir, safeFileName);
        e.ResultFilePath = targetPath;

        var op = e.DownloadOperation;
        _activeDownload = op;

        Dispatcher.Invoke(() =>
        {
            var initialStatus = $"正在后台下载：{safeFileName} …";
            DownloadProgressChanged?.Invoke(initialStatus, 0);

            if (_hideOnDownloadStart)
            {
                _downloadInBackground = true;
                Hide();
                DownloadStartedAndHidden?.Invoke();
            }
            else
            {
                DownloadStrip.Visibility = Visibility.Visible;
                DownloadStatusText.Text = $"正在接管下载：{safeFileName} …";
                DownloadProgressBar.Value = 0;
            }
        });

        op.BytesReceivedChanged += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                var recvMb = op.BytesReceived / (1024.0 * 1024.0);
                double pct = 0;
                string statusText;
                if (op.TotalBytesToReceive.HasValue && op.TotalBytesToReceive.Value > 0)
                {
                    var totalMb = op.TotalBytesToReceive.Value / (1024.0 * 1024.0);
                    pct = Math.Clamp(op.BytesReceived * 100.0 / op.TotalBytesToReceive.Value, 0, 100);
                    statusText = $"正在后台下载 {safeFileName}：{recvMb:F2} / {totalMb:F2} MB ({pct:F0}%)";
                }
                else
                {
                    statusText = $"正在后台下载 {safeFileName}：{recvMb:F2} MB …";
                }

                DownloadProgressChanged?.Invoke(statusText, pct);
                if (IsVisible)
                {
                    DownloadProgressBar.Value = pct;
                    DownloadStatusText.Text = statusText;
                }
            });
        };

        op.StateChanged += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                if (op.State == CoreWebView2DownloadState.Completed)
                {
                    _downloadCompleted = true;
                    DownloadedFilePath = targetPath;
                    DownloadProgressChanged?.Invoke($"下载完成：{safeFileName}", 100);
                    DownloadCompleted?.Invoke(targetPath);

                    if (_hideOnDownloadStart || _autoCloseOnDownloadComplete)
                    {
                        CloseSafely(dialogSuccess: true);
                    }
                    else if (IsVisible)
                    {
                        DownloadProgressBar.Value = 100;
                        DownloadStatusText.Text = $"下载完成：{safeFileName}";
                    }
                }
                else if (op.State == CoreWebView2DownloadState.Interrupted)
                {
                    var err = $"下载中断（{op.InterruptReason}）";
                    DownloadFailed?.Invoke(err);
                    if (_downloadInBackground)
                    {
                        CloseSafely();
                    }
                    else if (IsVisible)
                    {
                        DownloadStatusText.Text = $"{err}，请重试点击页面上的下载按钮。";
                    }
                }
            });
        };
    }

    private void CloseSafely(bool? dialogSuccess = null)
    {
        try
        {
            if (dialogSuccess.HasValue && System.Windows.Interop.ComponentDispatcher.IsThreadModal)
            {
                DialogResult = dialogSuccess;
                return;
            }
        }
        catch
        {
            // Modeless window; fall through to Close()
        }
        Close();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CoreWebView2?.CanGoBack == true) Browser.CoreWebView2.GoBack();
    }

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        Browser.CoreWebView2?.Reload();
    }

    private void OpenExternal_Click(object sender, RoutedEventArgs e)
    {
        OpenExternalRequested = true;
        ExternalFallbackRequested?.Invoke();
        CloseSafely();
    }
}
