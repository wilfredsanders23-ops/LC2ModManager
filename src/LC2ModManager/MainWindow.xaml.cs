using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LC2ModManager.Dialogs;
using LC2ModManager.Models;
using LC2ModManager.Services;
using Microsoft.Win32;

namespace LC2ModManager;

internal static class CardMetricsHelper
{
    public static readonly Brush FreshDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99)));
    public static readonly Brush FreshBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x13, 0x28, 0x21)));
    public static readonly Brush FreshBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x22, 0x4D, 0x3E)));
    public static readonly Brush FreshFgBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x8B, 0xEA, 0xC4)));

    public static readonly Brush NormalDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)));
    public static readonly Brush NormalBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x16, 0x1C, 0x28)));
    public static readonly Brush NormalBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x28, 0x33, 0x47)));
    public static readonly Brush NormalFgBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x9A, 0xA6, 0xBA)));

    public static readonly Brush StaleDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE5, 0xA9, 0x3B)));
    public static readonly Brush StaleBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x2D, 0x23, 0x12)));
    public static readonly Brush StaleBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x5C, 0x45, 0x1C)));
    public static readonly Brush StaleFgBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xD4, 0x80)));

    private static Brush Freeze(SolidColorBrush b)
    {
        b.Freeze();
        return b;
    }

    public static string FormatCount(int n) =>
        n >= 10000 ? $"{n / 1000.0:0.#}k" : (n >= 1000 ? $"{n:N0}" : n.ToString());

    public static double ComputeHeatWidth(int downloads, int maxDownloads, double maxBarWidth = 38.0)
    {
        if (downloads <= 0 || maxDownloads <= 0) return 0;
        double denom = Math.Log10(Math.Max(1, maxDownloads) + 1);
        if (denom <= 0) return 0;
        return Math.Clamp(Math.Log10(downloads + 1) / denom * maxBarWidth, 5.0, maxBarWidth);
    }

    public static (string Text, Brush Bg, Brush Border, Brush Fg, Brush Dot, string ToolTip) GetFreshness(DateTime updatedAt)
    {
        if (updatedAt == default)
        {
            return (string.Empty, NormalBgBrush, NormalBorderBrush, NormalFgBrush, NormalDotBrush, string.Empty);
        }

        double days = Math.Max(0, (DateTime.Now - updatedAt).TotalDays);
        string dateStr = updatedAt.ToString("yyyy-MM-dd");
        string tip = $"最后更新：{dateStr}（距今 {(int)days} 天）";

        if (days <= 30)
            return (dateStr, FreshBgBrush, FreshBorderBrush, FreshFgBrush, FreshDotBrush, tip + " · 近期更新");
        if (days > 90)
            return (dateStr, StaleBgBrush, StaleBorderBrush, StaleFgBrush, StaleDotBrush, tip + " · 长时间未更新");

        return (dateStr, NormalBgBrush, NormalBorderBrush, NormalFgBrush, NormalDotBrush, tip);
    }
}

public sealed class InstalledCardItem : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private ImageSource? _thumbnailSource;

    public string KeyId { get; init; } = string.Empty;
    public int? NexusModId { get; init; }
    public string GitHubRepo { get; init; } = string.Empty;
    public InstalledModRecord? TrackedRecord { get; init; }
    public PluginModItem? ManualPlugin { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Version { get; init; } = "1.0.0";
    public string VersionLabel => Version.StartsWith('v') ? Version : $"v{Version}";
    public string Author { get; init; } = string.Empty;
    public DateTime UpdatedAt { get; init; }
    public DateTime InstalledAt { get; init; }
    public int Downloads { get; init; }
    public int Endorsements { get; init; }
    public int MaxCatalogDownloads { get; init; } = 1;
    public bool IsManual { get; init; }

    public Visibility AuthorVisibility => string.IsNullOrWhiteSpace(Author) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility DownloadsVisibility => Downloads > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string DownloadsText => CardMetricsHelper.FormatCount(Downloads);
    public string DownloadsToolTip => $"下载量：{Downloads:N0} 次";
    public double DownloadHeatWidth => CardMetricsHelper.ComputeHeatWidth(Downloads, MaxCatalogDownloads);
    public Visibility EndorsementsVisibility => NexusModId.HasValue && (Endorsements > 0 || Downloads > 0) ? Visibility.Visible : Visibility.Collapsed;
    public string EndorsementsText => CardMetricsHelper.FormatCount(Endorsements);
    public string EndorsementsToolTip => $"点赞 / 推荐：{Endorsements:N0}";
    public Visibility PopularityGroupVisibility => (DownloadsVisibility == Visibility.Visible || EndorsementsVisibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PopularityInnerSepVisibility => (DownloadsVisibility == Visibility.Visible && EndorsementsVisibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PopularityOuterDividerVisibility => ((AuthorVisibility == Visibility.Visible || ManualBadgeVisibility == Visibility.Visible) && PopularityGroupVisibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ManualBadgeVisibility => IsManual ? Visibility.Visible : Visibility.Collapsed;
    public string ManualBadgeText => LocalizationService.T("手动放入", "Manual");

    public Visibility DateVisibility => UpdatedAt != default ? Visibility.Visible : Visibility.Collapsed;
    public string DateChipText => CardMetricsHelper.GetFreshness(UpdatedAt).Text;
    public Brush DateChipBg => CardMetricsHelper.GetFreshness(UpdatedAt).Bg;
    public Brush DateChipBorder => CardMetricsHelper.GetFreshness(UpdatedAt).Border;
    public Brush DateChipFg => CardMetricsHelper.GetFreshness(UpdatedAt).Fg;
    public Brush DateDotBrush => CardMetricsHelper.GetFreshness(UpdatedAt).Dot;
    public string DateToolTip => CardMetricsHelper.GetFreshness(UpdatedAt).ToolTip;

    public string TimeDetailLine
    {
        get
        {
            var upd = UpdatedAt == default ? "未知" : UpdatedAt.ToString("yyyy-MM-dd");
            var inst = InstalledAt == default ? "未知" : InstalledAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            return $"模组更新日期：{upd}    ·    本机安装时间：{inst}";
        }
    }
    public string InitialLetter => string.IsNullOrWhiteSpace(Name) ? "M" : Name.Trim()[0].ToString().ToUpperInvariant();
    public string Subtitle { get; init; } = string.Empty;
    public string DetailSummary { get; init; } = string.Empty;
    public string OriginalSummaryLine { get; init; } = string.Empty;
    public Visibility OriginalSummaryVisibility => string.IsNullOrWhiteSpace(OriginalSummaryLine) ? Visibility.Collapsed : Visibility.Visible;
    public string FilesSummary { get; init; } = string.Empty;
    public bool Enabled { get; set; }
    public bool HasUpdate { get; init; }
    public string? LatestVersion { get; init; }
    public string UpdateLabel => HasUpdate ? $"→ v{LatestVersion}" : string.Empty;
    public Visibility UpdateVisibility => HasUpdate ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NexusButtonVisibility => NexusModId.HasValue ? Visibility.Visible : Visibility.Collapsed;
    public Visibility GitHubBadgeVisibility => !string.IsNullOrWhiteSpace(GitHubRepo) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility GitHubButtonVisibility => !string.IsNullOrWhiteSpace(GitHubRepo) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ManualLinkButtonVisibility => !NexusModId.HasValue && string.IsNullOrWhiteSpace(GitHubRepo) && ManualPlugin != null ? Visibility.Visible : Visibility.Collapsed;
    public bool IsExpanded { get; set; }
    public string ExpandChevron => IsExpanded ? "▴" : "▾";
    public Visibility ExpandedVisibility => IsExpanded ? Visibility.Visible : Visibility.Collapsed;
    public ImageSource? ThumbnailSource
    {
        get => _thumbnailSource;
        set
        {
            if (ReferenceEquals(_thumbnailSource, value)) return;
            _thumbnailSource = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ThumbnailSource)));
        }
    }
}

public sealed class OnlineCardItem : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private ImageSource? _thumbnailSource;

    public string CardId { get; init; } = string.Empty;
    public int ModId { get; init; }
    public OnlineModInfo Info { get; init; } = new();
    public int MaxCatalogDownloads { get; init; } = 1;
    public string Name => Info.Name;
    public string DisplaySummary { get; init; } = string.Empty;
    public string Summary => string.IsNullOrWhiteSpace(DisplaySummary) ? "（暂无简介）" : DisplaySummary;
    public string VersionLabel => string.IsNullOrWhiteSpace(Info.Version) ? "" : (Info.Version.StartsWith('v') ? Info.Version : $"v{Info.Version}");
    public Visibility VersionBadgeVisibility => string.IsNullOrWhiteSpace(VersionLabel) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility GitHubBadgeVisibility => Info.IsGitHub ? Visibility.Visible : Visibility.Collapsed;
    public string GitHubBadgeToolTip => LocalizationService.T("来自 GitHub Release（免登录直下）", "From GitHub Releases (no login required)");
    public string InitialLetter => string.IsNullOrWhiteSpace(Info.Name) ? "M" : Info.Name.Trim()[0].ToString().ToUpperInvariant();

    public string AuthorName => Info.Author;
    public Visibility AuthorVisibility => string.IsNullOrWhiteSpace(Info.Author) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility DownloadsVisibility => Info.Downloads > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string DownloadsText => CardMetricsHelper.FormatCount(Info.Downloads);
    public string DownloadsToolTip => $"下载量：{Info.Downloads:N0} 次（蓝条为对数热度比例）";
    public double DownloadHeatWidth => CardMetricsHelper.ComputeHeatWidth(Info.Downloads, MaxCatalogDownloads);
    public Visibility EndorsementsVisibility => !Info.IsGitHub ? Visibility.Visible : Visibility.Collapsed;
    public string EndorsementsText => CardMetricsHelper.FormatCount(Info.Endorsements);
    public string EndorsementsToolTip => $"点赞 / 推荐：{Info.Endorsements:N0}";
    public string WebButtonText => LocalizationService.T("网页", "Web");
    public Visibility PopularityGroupVisibility => (DownloadsVisibility == Visibility.Visible || EndorsementsVisibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PopularityInnerSepVisibility => (DownloadsVisibility == Visibility.Visible && EndorsementsVisibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PopularityOuterDividerVisibility => (AuthorVisibility == Visibility.Visible && PopularityGroupVisibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility DateVisibility => Info.UpdatedAt != default ? Visibility.Visible : Visibility.Collapsed;
    public string DateChipText => CardMetricsHelper.GetFreshness(Info.UpdatedAt).Text;
    public Brush DateChipBg => CardMetricsHelper.GetFreshness(Info.UpdatedAt).Bg;
    public Brush DateChipBorder => CardMetricsHelper.GetFreshness(Info.UpdatedAt).Border;
    public Brush DateChipFg => CardMetricsHelper.GetFreshness(Info.UpdatedAt).Fg;
    public Brush DateDotBrush => CardMetricsHelper.GetFreshness(Info.UpdatedAt).Dot;
    public string DateToolTip => CardMetricsHelper.GetFreshness(Info.UpdatedAt).ToolTip;

    public string ActionText { get; init; } = "安装";
    public bool ActionEnabled { get; init; } = true;
    public ImageSource? ThumbnailSource
    {
        get => _thumbnailSource;
        set
        {
            if (ReferenceEquals(_thumbnailSource, value)) return;
            _thumbnailSource = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ThumbnailSource)));
        }
    }
}

public sealed class CfgFileListItem
{
    public CfgDocument Document { get; init; } = new();
    public string FriendlyTitle { get; init; } = string.Empty;
    public string FileName => Document.FileName;
    public DateTime LastModified => Document.LastModified;
    public string ModifiedShortText => Document.LastModified == default ? "" : Document.LastModified.ToString("MM-dd");
}

public sealed class LogViewItem
{
    public int LineNumber { get; init; }
    public string Text { get; init; } = string.Empty;
    public Brush ColorBrush { get; init; } = Brushes.LightGray;
}

public partial class MainWindow : Window
{
    private readonly AppPaths _paths;
    private readonly SettingsService _settingsService;
    private readonly ModTranslationService _translationService;
    private readonly DownloadWatcherService _downloadWatcher = new();
    private readonly CancellationTokenSource _ipcCts = new();
    private readonly HashSet<string> _expandedKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageSource> _thumbMemoryCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Text, double Percent)> _activeBgDownloads = new();
    private readonly DispatcherTimer _toastTimer = new();
    private readonly DispatcherTimer _autoCheckTimer = new();
    private NexusWebDialog? _visibleWebDialog;
    private CancellationTokenSource? _onlineThumbCts;
    private CancellationTokenSource? _installedThumbCts;
    private bool _isOpeningInstallDialog;
    private OnlineModCategory _activeOnlineCategory = OnlineModCategory.All;
    private bool _onlineSortAscending;
    private bool _installedSortAscending;
    private bool _isActiveCfgDirty;
    private bool _suppressCfgEvents;
    private bool _suppressCfgSelectionGuard;
    private readonly HashSet<string> _collapsedCfgSections = new(StringComparer.OrdinalIgnoreCase);
    private OnlineModInfo? _detailOnlineMod;
    private InstalledCardItem? _detailInstalledMod;
    private ModDetailData? _detailData;
    private CancellationTokenSource? _detailCts;
    private List<CfgFileListItem> _cfgFileItems = new();
    private CfgFileListItem? _lastSelectedCfgItem;

    private AppSettings _settings = new();
    private ModPreset? _activePreset;
    private bool _suppressPresetSelection;
    private bool _suppressSettingsEvents;
    private bool _updateBannerDismissed;
    private bool _bepUpdateBannerDismissed;
    private bool _compatBannerDismissed;
    private string _lastCompatSignature = string.Empty;
    private CompatibilityReport? _lastCompatReport;

    private static readonly Brush CompatErrBg = new SolidColorBrush(Color.FromRgb(0x38, 0x1E, 0x22));
    private static readonly Brush CompatErrBorder = new SolidColorBrush(Color.FromRgb(0xE5, 0x53, 0x53));
    private static readonly Brush CompatErrFg = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0xB8));
    private static readonly Brush CompatWarnBg = new SolidColorBrush(Color.FromRgb(0x3A, 0x2F, 0x15));
    private static readonly Brush CompatWarnBorder = new SolidColorBrush(Color.FromRgb(0xE5, 0xA9, 0x3B));
    private static readonly Brush CompatWarnFg = new SolidColorBrush(Color.FromRgb(0xFF, 0xE2, 0x9A));

    private List<OnlineModInfo> _onlineCatalog = new();
    private List<OnlineModInfo> _gitHubCatalog = new();
    private DateTime _lastGitHubCatalogFetchUtc = DateTime.MinValue;
    private List<OnlineCardItem> _renderedOnlineCards = new();
    private readonly Dictionary<string, GitHubReleaseInfo> _gitHubLatestCache = new(StringComparer.OrdinalIgnoreCase);
    private BepInExReleaseInfo? _latestBepInEx;
    private PendingNexusInstall? _pendingInstall;
    private List<InstalledCardItem> _installedCards = new();
    private List<CfgDocument> _cfgDocuments = new();
    private CfgDocument? _activeCfg;
    private List<LogLine> _allLogLines = new();

    private static readonly Brush LogFatalBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));
    private static readonly Brush LogErrorBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0x71, 0x78));
    private static readonly Brush LogWarnBrush = new SolidColorBrush(Color.FromRgb(0xF2, 0xB8, 0x4B));
    private static readonly Brush LogMessageBrush = new SolidColorBrush(Color.FromRgb(0x7D, 0xC4, 0xFF));
    private static readonly Brush LogInfoBrush = new SolidColorBrush(Color.FromRgb(0xD8, 0xE0, 0xEC));
    private static readonly Brush LogDebugBrush = new SolidColorBrush(Color.FromRgb(0x7B, 0x87, 0x9C));

    public MainWindow() : this(null) { }

    public MainWindow(string? initialUri)
    {
        InitializeComponent();
        DarkTitleBarHelper.EnableDarkTitleBar(this);

        _paths = new AppPaths();
        _paths.EnsureBaseDirectories();
        _settingsService = new SettingsService(_paths);
        _translationService = new ModTranslationService(_paths.TranslationsCacheFile);

        _downloadWatcher.FileCompleted += OnDownloadedFileCompleted;
        _toastTimer.Interval = TimeSpan.FromSeconds(3.5);
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastBorder.Visibility = Visibility.Collapsed;
        };
        _autoCheckTimer.Tick += async (_, _) =>
        {
            await RunFullUpdateCheckAsync(isScheduled: true, silent: true);
        };
        Closing += (_, _) =>
        {
            _toastTimer.Stop();
            _autoCheckTimer.Stop();
            _downloadWatcher.Dispose();
            _ipcCts.Cancel();
            _onlineThumbCts?.Cancel();
            _installedThumbCts?.Cancel();
            _detailCts?.Cancel();
        };

        LoadInitialState();
        NxmProtocolService.StartPipeListener(url => Dispatcher.Invoke(() => _ = HandleIncomingUriAsync(url)), _ipcCts.Token);

        Loaded += async (_, _) =>
        {
            await RunFullUpdateCheckAsync(isScheduled: false, silent: true);
            if (!string.IsNullOrWhiteSpace(initialUri))
            {
                await HandleIncomingUriAsync(initialUri);
            }
        };
    }

    private void LoadInitialState()
    {
        _settings = _settingsService.Load();

        if (!GameLocator.ValidateGameDirectory(_settings.GameDirectory))
        {
            var detected = GameLocator.DetectGameDirectory();
            if (!string.IsNullOrEmpty(detected))
            {
                _settings.GameDirectory = detected;
                _settingsService.Save(_settings);
            }
        }

        _activePreset = _settings.Presets.FirstOrDefault(p => p.Id == _settings.ActivePresetId) ?? _settings.Presets[0];
        StateFileTextBox.Text = _paths.SettingsFile;
        GameDirTextBox.Text = _settings.GameDirectory;
        DownloadsDirTextBox.Text = _settings.DownloadsFolderPath;
        NexusApiKeyTextBox.Text = _settings.NexusApiKey;

        _suppressSettingsEvents = true;
        LocalizationService.SetLanguage(_settings.UiLanguage);
        _settings.TranslateDescriptions = !LocalizationService.IsEnglish;
        SelectUiLanguageCombo(_settings.UiLanguage);
        LaunchSteamRadio.IsChecked = _settings.LaunchViaSteam;
        LaunchDirectRadio.IsChecked = !_settings.LaunchViaSteam;
        DisableWinHttpCheckBox.IsChecked = _settings.DisableWinHttpOnVanilla;
        UseBuiltInBrowserCheckBox.IsChecked = _settings.UseBuiltInBrowser;
        WatchDownloadsCheckBox.IsChecked = _settings.WatchDownloadsFolder;
        EnableModCacheToggle.IsChecked = _settings.EnableModCache;
        AutoLinkManualCheckBox.IsChecked = _settings.AutoLinkManualPlugins;
        SelectAutoCheckIntervalCombo(_settings.AutoCheckIntervalMinutes);
        _suppressSettingsEvents = false;

        ApplyUiLanguage();
        DetectAndRecordLocalBepInExVersion();
        ConfigureAutoCheckTimer();
        RestartDownloadWatcher();
        RefreshModCacheStats();
        RefreshSaveBackupStatus();
        RefreshPresetCombo();
        RefreshStatusBadges();
        RefreshAccountAndNxmBadges();
        RefreshInstalledView();
        SetStatus(LocalizationService.T("就绪", "Ready"));
    }

    private void SelectUiLanguageCombo(string? lang)
    {
        var target = (lang ?? "zh-CN").StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en-US" : "zh-CN";
        foreach (ComboBoxItem item in UiLanguageCombo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), target, StringComparison.OrdinalIgnoreCase))
            {
                UiLanguageCombo.SelectedItem = item;
                return;
            }
        }
        UiLanguageCombo.SelectedIndex = 0;
    }

    private void QuickLangBtn_Click(object sender, RoutedEventArgs e)
    {
        var next = LocalizationService.IsEnglish ? "zh-CN" : "en-US";
        _suppressSettingsEvents = true;
        SelectUiLanguageCombo(next);
        _suppressSettingsEvents = false;
        ApplySelectedLanguage(next);
    }

    private void UiLanguageCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSettingsEvents || FooterVersionText == null || UiLanguageCombo?.SelectedItem is not ComboBoxItem item) return;
        ApplySelectedLanguage(item.Tag?.ToString() ?? "zh-CN");
    }

    private void ApplySelectedLanguage(string tag)
    {
        _settings.UiLanguage = tag;
        LocalizationService.SetLanguage(tag);
        _settings.TranslateDescriptions = !LocalizationService.IsEnglish;
        _settingsService.Save(_settings);

        ApplyUiLanguage();
        RefreshStatusBadges();
        RefreshAccountAndNxmBadges();
        RefreshModCacheStats();
        RefreshInstalledView();
        RenderOnlineList();
        ApplyCfgFileFilter();
        RenderActiveCfg();
        if (ModDetailDrawer.Visibility == Visibility.Visible)
        {
            PopulateDetailDrawerHeader();
            RenderDetailTabContent();
        }

        if (!LocalizationService.IsEnglish)
        {
            if (_onlineCatalog.Count > 0) _ = TranslateMissingCatalogSummariesAsync(_onlineCatalog);
            if (_activeCfg != null) _ = TranslateMissingCfgDescriptionsAsync(_activeCfg);
        }

        SetStatus(LocalizationService.T("已切换为简体中文（全界面 + 模组/配置汉化）", "Switched to English (Full UI + original descriptions)"));
    }

    private void ApplyUiLanguage()
    {
        Title = LocalizationService.T($"LC2 Mod Manager {AppInfo.ShortVersion} — 失落城堡2 Mod 管理器", $"LC2 Mod Manager {AppInfo.ShortVersion} — Lost Castle 2 Mod Manager");
        BrandSubtitleText.Text = LocalizationService.T($"失落城堡2 模组管理器  {AppInfo.ShortVersion}", $"Lost Castle 2 Mod Manager  {AppInfo.ShortVersion}");
        PresetHeaderText.Text = LocalizationService.T("方案切换 (只保存勾选清单)", "Profiles (enabled list only)");
        PresetNewBtn.Content = LocalizationService.T("新建", "New");
        PresetSaveBtn.Content = LocalizationService.T("保存", "Save");
        PresetRenameBtn.Content = LocalizationService.T("改名", "Rename");
        PresetDeleteBtn.Content = LocalizationService.T("删除", "Delete");
        LaunchModdedBtn.Content = LocalizationService.T("▶  Mod 启动", "▶  Launch Modded");
        LaunchVanillaLabel.Text = LocalizationService.T("▶  纯净原版启动", "▶  Launch Vanilla");
        LaunchVanillaHint.Text = LocalizationService.T("停用模组加载，适合匹配路人联机", "Disable mods for public matchmaking");
        QuickSaveBackupLabel.Text = LocalizationService.T("💾  一键备份当前存档", "💾  Backup Saves Now");
        QuickSaveBackupHint.Text = LocalizationService.T("压缩备份本地与 Steam 云存档，防止 Mod 损坏进度", "Archive LocalLow & Steam Cloud saves before modding");
        RogueWarningText.Text = LocalizationService.T(
            "⚠ 检测到根目录存在 winmm.dll，可能来自其他第三方补丁并导致冲突。",
            "⚠ Detected winmm.dll in game root — may conflict with BepInEx.");
        ExportPresetBtn.Content = LocalizationService.T("导出方案", "Export");
        ImportPresetBtn.Content = LocalizationService.T("导入方案", "Import");

        NavInstalledLabel.Text = LocalizationService.T("📦  已安装", "📦  Installed");
        NavOnlineLabel.Text = LocalizationService.T("🌐  在线商店", "🌐  Online");
        NavConfig.Content = LocalizationService.T("⚙️  Config 编辑器", "⚙️  Config Editor");
        NavLogs.Content = LocalizationService.T("📄  日志排查", "📄  Log Viewer");
        NavSettings.Content = LocalizationService.T("🛠️  设置", "🛠️  Settings");

        // Installed view
        InstalledHeaderTitle.Text = LocalizationService.T("已安装 Mod", "Installed Mods");
        CompatCheckBtn.Content = LocalizationService.T("兼容性检测", "Compatibility");
        CheckUpdatesBtn.Content = LocalizationService.T("检查更新", "Check Updates");
        ImportModBtn.Content = LocalizationService.T("导入本地", "Import File");
        OpenPluginsBtn.Content = LocalizationService.T("打开 plugins", "Open plugins");
        RefreshInstalledBtn.Content = LocalizationService.T("刷新", "Refresh");
        InstalledSearchBox.Tag = LocalizationService.T("搜索已安装 Mod 名称、作者或路径...", "Search installed mods...");
        SetComboItemText(InstalledSortCombo, 0, LocalizationService.T("有更新优先", "Updates First"));
        SetComboItemText(InstalledSortCombo, 1, LocalizationService.T("按更新时间", "Updated Date"));
        SetComboItemText(InstalledSortCombo, 2, LocalizationService.T("按安装时间", "Install Date"));
        SetComboItemText(InstalledSortCombo, 3, LocalizationService.T("按名称", "Name"));
        SetComboItemText(InstalledDisabledModeCombo, 0, LocalizationService.T("已禁用沉底", "Disabled Last"));
        SetComboItemText(InstalledDisabledModeCombo, 1, LocalizationService.T("已禁用置顶", "Disabled First"));
        SetComboItemText(InstalledDisabledModeCombo, 2, LocalizationService.T("隐藏已禁用", "Hide Disabled"));
        SetComboItemText(InstalledDisabledModeCombo, 3, LocalizationService.T("仅已禁用", "Disabled Only"));
        SetComboItemText(InstalledDisabledModeCombo, 4, LocalizationService.T("仅可更新", "Updatable"));
        SetComboItemText(InstalledDisabledModeCombo, 5, LocalizationService.T("混合显示", "Mix All"));
        EnableAllModsBtn.Content = LocalizationService.T("全部启用", "Enable All");
        DisableAllModsBtn.Content = LocalizationService.T("全部禁用", "Disable All");
        BatchUpdateAllBtn.Content = LocalizationService.T("全部更新", "Update All");
        InstalledBatchHintText.Text = LocalizationService.T("点击卡片可展开右侧详情", "Click a card to open details");
        UpdateAllBtn.Content = LocalizationService.T("全部更新", "Update All");
        DropZoneText.Text = LocalizationService.T(
            "⬇  拖入 .zip / .rar / .7z / .dll 自动安装或更新；也可去左侧「在线商店」一键装 BepInEx 6 和 Mod",
            "⬇  Drop .zip / .rar / .7z / .dll to install or update; or browse Online store");

        // Online view
        OnlineHeaderTitle.Text = LocalizationService.T("在线商店 (Nexus + GitHub)", "Online Store (Nexus + GitHub)");
        AddGitHubBtn.Content = LocalizationService.T("+ 添加 GitHub", "+ Add GitHub");
        LoginNexusBtn.Content = LocalizationService.T("登录 Nexus", "Login Nexus");
        RefreshOnlineBtn.Content = LocalizationService.T("刷新商店", "Refresh");
        OnlineSearchBox.Tag = LocalizationService.T("搜索在线 Mod 名称、作者、简介或粘贴 owner/repo...", "Search Nexus/GitHub mods...");
        SetComboItemText(OnlineSourceCombo, 0, LocalizationService.T("全部来源", "All Sources"));
        SetComboItemText(OnlineSourceCombo, 1, LocalizationService.T("仅 Nexus", "Nexus Only"));
        SetComboItemText(OnlineSourceCombo, 2, LocalizationService.T("仅 GitHub", "GitHub Only"));
        SetComboItemText(OnlineSortCombo, 0, LocalizationService.T("近期热门", "Trending"));
        SetComboItemText(OnlineSortCombo, 1, LocalizationService.T("最近更新", "Updated"));
        SetComboItemText(OnlineSortCombo, 2, LocalizationService.T("下载最多", "Downloads"));
        SetComboItemText(OnlineSortCombo, 3, LocalizationService.T("点赞最多", "Endorsements"));
        SetComboItemText(OnlineSortCombo, 4, LocalizationService.T("按名称", "Name"));
        CatAllBtn.Content = LocalizationService.T("全部", "All");
        CatHudBtn.Content = LocalizationService.T("界面/HUD", "HUD/UI");
        CatGameplayBtn.Content = LocalizationService.T("玩法/数值", "Gameplay");
        CatCoopSafeBtn.Content = LocalizationService.T("联机安全", "Co-op Safe");
        CatToolBtn.Content = LocalizationService.T("工具/前置", "Tool/Lib");
        CatVisualBtn.Content = LocalizationService.T("外观/材质", "Visual");
        HideForeignLangCheck.Content = LocalizationService.T("隐藏外语包", "Hide Lang Packs");
        HideStaleModsCheck.Content = LocalizationService.T("隐藏较旧", "Hide >90d");

        // Detail drawer
        DetailTabReadme.Content = LocalizationService.T("简介 / README", "README");
        DetailTabChangelog.Content = LocalizationService.T("更新日志", "Changelog");
        DetailTabDeps.Content = LocalizationService.T("前置依赖", "Dependencies");
        DetailWebBtnText.Text = LocalizationService.T("打开网页", "Web Page");
        DetailCopyLinkBtn.Content = LocalizationService.T("复制链接", "Copy Link");
        DetailCopyLinkBtn.ToolTip = LocalizationService.T("复制 lc2mm:// 一键安装链接", "Copy lc2mm:// one-click install link");

        // Config view
        ConfigHeaderTitle.Text = LocalizationService.T("Config 编辑器", "Config Editor");
        ConfigHeaderSubtitle.Text = LocalizationService.T(
            "直接读写游戏目录 BepInEx\\config\\*.cfg，保存即生效，无需额外同步。",
            "Edit BepInEx\\config\\*.cfg directly in your game folder.");
        CfgSearchBox.Tag = LocalizationService.T("搜索配置项 / 分类...", "Search keys / sections...");
        CfgRefreshBtn.Content = LocalizationService.T("刷新", "Refresh");
        CfgResetAllBtn.Content = LocalizationService.T("全部恢复默认", "Reset All");
        CfgDeleteBtn.Content = LocalizationService.T("删除配置", "Delete");
        CfgNotepadBtn.Content = LocalizationService.T("记事本", "Notepad");
        UpdateSaveButtonDirtyStyle();
        CfgHintBannerText.Text = LocalizationService.T(
            "提示：配置文件会在安装 Mod 并至少启动一次游戏后自动生成（中文模式下已内置常见配置项汉化，悬停说明可看英文原文）。",
            "Tip: Config files are generated after launching the modded game at least once.");
        CfgOpenDirBtn.Content = LocalizationService.T("打开配置目录", "Open Config Folder");
        CfgFileFilterBox.Tag = LocalizationService.T("筛选配置...", "Filter .cfg...");
        SetComboItemText(CfgFileSortCombo, 0, LocalizationService.T("最近修改", "Modified"));
        SetComboItemText(CfgFileSortCombo, 1, LocalizationService.T("按名称", "Name"));

        // Logs view
        LogsHeaderTitle.Text = LocalizationService.T("日志排查", "Log Viewer");
        CopyDiagnosticsLogBtn.Content = LocalizationService.T("复制诊断信息", "Copy Diagnostics");
        LogsRefreshBtn.Content = LocalizationService.T("刷新", "Refresh");
        LogsOpenDirBtn.Content = LocalizationService.T("打开日志目录", "Open Logs");
        SetComboItemText(LogLevelCombo, 0, LocalizationService.T("全部级别", "All Levels"));
        SetComboItemText(LogLevelCombo, 1, LocalizationService.T("Warning 及以上", "Warning+"));
        SetComboItemText(LogLevelCombo, 2, LocalizationService.T("仅 Error / Fatal", "Error / Fatal"));
        LogKeywordBox.Tag = LocalizationService.T("关键词过滤日志...", "Filter logs...");

        // Settings view
        SettingsHeaderTitle.Text = LocalizationService.T("设置", "Settings");
        SettingsTabGeneral.Content = LocalizationService.T("常规与启动", "General");
        SettingsTabGame.Content = LocalizationService.T("游戏与框架", "Game & BepInEx");
        SettingsTabDownloads.Content = LocalizationService.T("下载与协议", "Downloads");
        SettingsTabData.Content = LocalizationService.T("存档与数据", "Saves & Data");
        SettingsTabAbout.Content = LocalizationService.T("关于", "About");
        SettingsLanguageTitle.Text = LocalizationService.T("界面与内容语言 / Language", "Language / 界面与内容语言");
        SettingsLanguageDesc.Text = LocalizationService.T(
            "切换整个软件界面语言，并自动同步控制模组简介与 Config 配置说明的中文汉化。",
            "Switch the entire app UI language and toggle automatic Chinese descriptions for mods & configs.");
        SettingsLaunchModeTitle.Text = LocalizationService.T("启动方式", "Launch Method");
        SettingsVanillaTitle.Text = LocalizationService.T("原版启动选项", "Vanilla Launch Options");
        SettingsProtocolTitle.Text = LocalizationService.T("协议关联（nxm:// & lc2mm://）", "Protocol Links (nxm:// & lc2mm://)");
        SettingsProtocolDesc.Text = LocalizationService.T(
            "均为纯本机当前用户注册表项（HKCU），无需管理员权限，也不依赖任何第三方服务器。",
            "Pure local current-user (HKCU) protocol handlers — no admin rights or external server required.");
        SettingsOpenGitHubRepoBtn.Content = LocalizationService.T("打开 GitHub 仓库", "Open GitHub Repo");
        SettingsOpenAuthorGuideBtn.Content = LocalizationService.T("Mod 作者接入指南", "Mod Author Guide");
        SettingsGameDirTitle.Text = LocalizationService.T("游戏安装目录", "Game Directory");
        SettingsGameDirDesc.Text = LocalizationService.T(
            "必须包含 LostCastle2.exe。管理器直接读写该目录下的 doorstop_config.ini 与 BepInEx 文件夹。",
            "Must contain LostCastle2.exe. Reads/writes doorstop_config.ini and BepInEx directly.");
        SettingsAutoDetectBtn.Content = LocalizationService.T("自动检测", "Auto-Detect");
        SettingsBrowseBtn.Content = LocalizationService.T("浏览选择", "Browse");
        SettingsOpenGameBtn.Content = LocalizationService.T("打开目录", "Open Folder");
        SettingsBepTitle.Text = LocalizationService.T("BepInEx 6 (IL2CPP) 框架", "BepInEx 6 (IL2CPP) Framework");
        SettingsBepModeTitle.Text = LocalizationService.T("Mod 加载总开关", "Mod Loader Switch");
        SettingsDownloadBepBtn.Content = LocalizationService.T("一键在线下载最新版 BepInEx 6", "Download Latest BepInEx 6");
        SettingsImportBepBtn.Content = LocalizationService.T("手动导入 (.zip)", "Import (.zip)");
        SettingsOpenBepPageBtn.Content = LocalizationService.T("打开官方构建页", "Builds Page");
        SettingsVanillaNoteText.Text = LocalizationService.T(
            "下次点击“Mod 启动”时会自动恢复模组加载环境。",
            "Clicking 'Launch Modded' will automatically restore the mod loader.");

        SettingsAutoUpdateTitle.Text = LocalizationService.T("自动检查更新与手动插件关联", "Auto-Update & Manual Plugin Linking");
        SettingsIntervalLabel.Text = LocalizationService.T("定时后台巡检间隔：", "Check Interval:");
        SetComboItemText(AutoCheckIntervalCombo, 0, LocalizationService.T("关闭自动巡检", "Disabled"));
        SetComboItemText(AutoCheckIntervalCombo, 1, LocalizationService.T("每 15 分钟", "Every 15 min"));
        SetComboItemText(AutoCheckIntervalCombo, 2, LocalizationService.T("每 30 分钟（推荐）", "Every 30 min (Recommended)"));
        SetComboItemText(AutoCheckIntervalCombo, 3, LocalizationService.T("每 60 分钟", "Every 60 min"));
        SettingsCheckNowBtn.Content = LocalizationService.T("立即检查全部更新", "Check Updates Now");
        AutoLinkManualCheckBox.Content = LocalizationService.T(
            "自动识别并关联手动放入 BepInEx\\plugins 的 .dll 到 Nexus Mods（支持自动查更新、封面与汉化）",
            "Auto-link manually placed .dll plugins to Nexus Mods for update checks & covers");

        SettingsNexusTitle.Text = LocalizationService.T("在线下载与 Nexus Mods 账号", "Online Downloads & Nexus Account");
        UseBuiltInBrowserCheckBox.Content = LocalizationService.T(
            "优先使用软件内置窗口登录和下载 Mod（推荐，免切外部浏览器、免输 API Key）",
            "Use built-in WebView2 window for Nexus login & downloads (Recommended)");
        SettingsOpenLoginBtn.Content = LocalizationService.T("打开内置登录窗口", "Open Login Window");
        SettingsClearCacheBtn.Content = LocalizationService.T("清除内置登录缓存", "Clear Login Cache");
        WatchDownloadsCheckBox.Content = LocalizationService.T(
            "自动监听浏览器“下载”文件夹，下载完 Mod 后自动安装/更新（免费账号推荐开启）",
            "Watch Downloads folder to auto-install/update downloaded mod archives");

        SettingsCacheTitle.Text = LocalizationService.T("本地下载缓存与诊断工具", "Local Mod Cache & Diagnostics");
        SettingsSaveBackupTitle.Text = LocalizationService.T("游戏存档备份与还原", "Game Save Backup & Restore");
        BackupSavesBtn.Content = LocalizationService.T("一键备份存档", "Backup Saves");
        RestoreSavesBtn.Content = LocalizationService.T("还原存档备份", "Restore Backup");
        OpenSaveBackupsBtn.Content = LocalizationService.T("打开备份目录", "Open Backups");
        RegisterLc2ProtoBtn.Content = LocalizationService.T("注册 lc2mm:// 协议", "Register lc2mm://");
        UnregisterLc2ProtoBtn.Content = LocalizationService.T("取消注册", "Unregister");
        RefreshSaveBackupStatus();
        RefreshAccountAndNxmBadges();
        SettingsCacheSwitchTitle.Text = LocalizationService.T("保留已安装 Mod 本地压缩包缓存", "Keep downloaded mod package cache");
        OpenModCacheBtn.Content = LocalizationService.T("打开缓存目录", "Open Cache");
        CleanModCacheBtn.Content = LocalizationService.T("清理缓存（移入回收站）", "Clear Cache (Recycle Bin)");
        CopyDiagnosticsBtn.Content = LocalizationService.T("一键复制诊断信息", "Copy Diagnostics");
        SettingsStateDirTitle.Text = LocalizationService.T("方案与偏好设置存储", "Profiles & Settings Storage");
        SettingsStateDirDesc.Text = LocalizationService.T("保存你的方案勾选清单、已追踪 Mod 版本记录与缩略图缓存。", "Stores profiles, tracked mod records and thumbnail cache.");
        SettingsAboutTitle.Text = LocalizationService.T("关于与许可合规", "About & License Compliance");
        SettingsAboutBody.Text = LocalizationService.T(
            $"LC2 Mod Manager {AppInfo.ShortVersion} · 非商用源码公开协议（禁止商用 · 禁止 Anthropic 使用）\n• 源码公开仅限个人与非商业用途，严禁商用，且明确禁止 Anthropic 及其关联方以任何形式使用。\n• 非官方社区工具，与 Hunter Studio（《失落城堡 2》）、Nexus Mods、BepInEx 官方无隶属关系。\n• 严格遵守 Nexus Mods 与 GitHub 服务条款：不绕过免费账号下载限制、人机验证或 API 权限；不修改游戏 DRM，不解锁未购买的 DLC。\n• 所有配置、登录 Cookie 与下载缓存仅保存在本机 %APPDATA%\\LC2ModManager，无任何遥测或数据上传。",
            $"LC2 Mod Manager {AppInfo.ShortVersion} · Non-Commercial Source-Available License (No Commercial Use · No Anthropic)\n• Source-available for personal/non-commercial use only. Commercial use and any use by Anthropic, PBC or its affiliates are strictly prohibited.\n• Unofficial community tool; not affiliated with Hunter Studio (Lost Castle 2), Nexus Mods, or BepInEx.\n• Strictly respects Nexus Mods and GitHub ToS: never bypasses free-account download limits, CAPTCHAs, or API gates; never modifies game DRM or unlocks unpaid DLC.\n• All settings, login cookies, and cache stay local in %APPDATA%\\LC2ModManager with zero telemetry.");

        QuickLangBtn.Content = LocalizationService.IsEnglish ? "🌐 EN / 中" : "🌐 中 / EN";
        FooterVersionText.Text = LocalizationService.T(
            $"{AppInfo.ShortVersion}  ·  Steam 自动检测 · 非商用源码公开",
            $"{AppInfo.ShortVersion}  ·  Steam Auto-Detect · Non-Commercial");

        // Refresh localized GitHub summaries
        foreach (var gh in _gitHubCatalog)
        {
            var curated = GitHubModService.CurrentCuratedRepos.FirstOrDefault(b =>
                string.Equals(b.RepoSlug, gh.GitHubRepo, StringComparison.OrdinalIgnoreCase));
            if (gh.Manifest != null)
            {
                var mName = gh.Manifest.GetDisplayName(!LocalizationService.IsEnglish);
                var mSum = gh.Manifest.GetDisplaySummary(!LocalizationService.IsEnglish);
                if (!string.IsNullOrWhiteSpace(mName)) gh.Name = mName;
                if (!string.IsNullOrWhiteSpace(mSum)) gh.Summary = mSum;
            }
            if (curated != null)
            {
                if (gh.Manifest == null || string.IsNullOrWhiteSpace(gh.Manifest.GetDisplaySummary(!LocalizationService.IsEnglish)))
                {
                    gh.Summary = LocalizationService.IsEnglish && !string.IsNullOrWhiteSpace(curated.EnglishSummary)
                        ? curated.EnglishSummary
                        : curated.ChineseSummary;
                }
                if (gh.Manifest == null || string.IsNullOrWhiteSpace(gh.Manifest.GetDisplayName(!LocalizationService.IsEnglish)))
                {
                    gh.Name = LocalizationService.IsEnglish && !string.IsNullOrWhiteSpace(curated.EnglishName)
                        ? curated.EnglishName!
                        : curated.DisplayName;
                }
            }
        }
    }

    private static void SetComboItemText(ComboBox combo, int index, string text)
    {
        if (combo != null && index >= 0 && index < combo.Items.Count && combo.Items[index] is ComboBoxItem item)
        {
            item.Content = text;
        }
    }

    private void SetStatus(string message) =>
        StatusBarText.Text = $"[{DateTime.Now:HH:mm:ss}]  {message}";

    private static readonly Brush ToastSuccessBg = new SolidColorBrush(Color.FromRgb(0x18, 0x2C, 0x25));
    private static readonly Brush ToastSuccessBorder = new SolidColorBrush(Color.FromRgb(0x2E, 0xC2, 0x7E));
    private static readonly Brush ToastSuccessFg = new SolidColorBrush(Color.FromRgb(0xE6, 0xFB, 0xF0));
    private static readonly Brush ToastWarnBg = new SolidColorBrush(Color.FromRgb(0x2F, 0x25, 0x14));
    private static readonly Brush ToastWarnBorder = new SolidColorBrush(Color.FromRgb(0xE5, 0xA9, 0x3B));
    private static readonly Brush ToastWarnFg = new SolidColorBrush(Color.FromRgb(0xFF, 0xEB, 0xBD));

    private void ShowToast(string message, bool isWarning = false)
    {
        ToastBorder.Background = isWarning ? ToastWarnBg : ToastSuccessBg;
        ToastBorder.BorderBrush = isWarning ? ToastWarnBorder : ToastSuccessBorder;
        ToastText.Foreground = isWarning ? ToastWarnFg : ToastSuccessFg;
        ToastText.Text = (isWarning ? "⚠  " : "✅  ") + message;
        ToastBorder.Visibility = Visibility.Visible;

        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void RestartDownloadWatcher()
    {
        _downloadWatcher.Stop();
        if (_settings.WatchDownloadsFolder && Directory.Exists(_settings.DownloadsFolderPath))
        {
            _downloadWatcher.Start(_settings.DownloadsFolderPath);
        }
    }

    private void RefreshPresetCombo()
    {
        _suppressPresetSelection = true;
        PresetComboBox.ItemsSource = null;
        PresetComboBox.ItemsSource = _settings.Presets;
        PresetComboBox.SelectedItem = _activePreset;
        _suppressPresetSelection = false;
    }

    private static readonly Brush DotModBrush = new SolidColorBrush(Color.FromRgb(0x4F, 0x8C, 0xFF));
    private static readonly Brush DotVanillaBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0xC2, 0x7E));
    private static readonly Brush DotWarnBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0xA9, 0x3B));
    private static readonly Brush DotErrBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0x53, 0x53));
    private static readonly Brush SwitchOnTextBrush = new SolidColorBrush(Color.FromRgb(0x6E, 0xE7, 0xA8));
    private static readonly Brush SwitchOffTextBrush = new SolidColorBrush(Color.FromRgb(0x7A, 0x86, 0x9B));

    private void RefreshStatusBadges()
    {
        var status = GameLocator.InspectGameDirectory(_settings.GameDirectory);
        _suppressSettingsEvents = true;

        if (!status.IsValid)
        {
            SidebarModeDot.Fill = DotErrBrush;
            SettingsBepStatusDot.Fill = DotErrBrush;
            SettingsBepModeToggle.IsEnabled = false;
            SettingsBepModeToggle.IsChecked = false;
            ModeStatusText.Text = LocalizationService.T("未找到 LostCastle2.exe", "LostCastle2.exe not found");
            ModeStatusText.Foreground = LogErrorBrush;
            SettingsRuntimeDesc.Text = LocalizationService.T("请先在上方指定正确的游戏安装目录。", "Select a valid game directory above first.");
        }
        else if (!status.IsBepInExInstalled)
        {
            SidebarModeDot.Fill = DotWarnBrush;
            SettingsBepStatusDot.Fill = DotWarnBrush;
            SettingsBepModeToggle.IsEnabled = false;
            SettingsBepModeToggle.IsChecked = false;
            ModeStatusText.Text = LocalizationService.T("尚未安装 BepInEx 6", "BepInEx 6 not installed");
            ModeStatusText.Foreground = (Brush)FindResource("WarningBrush");
            SettingsRuntimeDesc.Text = LocalizationService.T("当前游戏目录尚未安装 BepInEx 6 (IL2CPP)，点击下方按钮一键安装。", "BepInEx 6 (IL2CPP) is not installed yet. Click below to install.");
        }
        else if (status.IsModModeActive)
        {
            SidebarModeDot.Fill = DotModBrush;
            SettingsBepStatusDot.Fill = DotModBrush;
            SettingsBepModeToggle.IsEnabled = true;
            SettingsBepModeToggle.IsChecked = true;
            ModeStatusText.Text = LocalizationService.T("Mod 模式已开启\n启动时加载已启用模组", "Modded Mode Active\nEnabled mods will load");
            ModeStatusText.Foreground = (Brush)FindResource("AccentBlueBrush");
            SettingsRuntimeDesc.Text = LocalizationService.T("已安装 BepInEx 6 · 当前处于 Mod 模式（关闭开关即可切回纯净原版）", "BepInEx 6 installed · Modded mode active (toggle off for Vanilla)");
        }
        else
        {
            var note = status.HasWinHttpDisabled ? LocalizationService.T("（已临时屏蔽代理）", " (proxy paused)") : "";
            SidebarModeDot.Fill = DotVanillaBrush;
            SettingsBepStatusDot.Fill = DotVanillaBrush;
            SettingsBepModeToggle.IsEnabled = true;
            SettingsBepModeToggle.IsChecked = false;
            ModeStatusText.Text = LocalizationService.T("纯净原版模式\n启动时不加载任何模组", "Vanilla Mode Active\nNo mods will load");
            ModeStatusText.Foreground = (Brush)FindResource("AccentGreenBrush");
            SettingsRuntimeDesc.Text = LocalizationService.T($"已安装 BepInEx 6 · 当前处于纯净原版模式{note}", $"BepInEx 6 installed · Vanilla mode active{note}");
        }

        _suppressSettingsEvents = false;
        RogueWarningBadge.Visibility = status.HasRogueWinmm ? Visibility.Visible : Visibility.Collapsed;
        UpdateBepInExOnlineCard();
    }

    private void RefreshAccountAndNxmBadges()
    {
        if (string.IsNullOrWhiteSpace(_settings.NexusApiKey))
        {
            NexusAccountStatusText.Text = "账号状态：未设置 API Key（仍可免费浏览商店、检测更新与监听下载）";
            NexusAccountStatusText.Foreground = (Brush)FindResource("TextMutedBrush");
        }
        else if (_settings.NexusAccountIsPremium)
        {
            NexusAccountStatusText.Text = $"✅ 已验证：{_settings.NexusUserName}（Premium 会员 — 支持软件内直链一键下载/更新）";
            NexusAccountStatusText.Foreground = (Brush)FindResource("AccentGreenBrush");
        }
        else
        {
            NexusAccountStatusText.Text = $"✅ 已验证：{_settings.NexusUserName}（免费账号 — 支持 nxm:// 与下载监听自动安装）";
            NexusAccountStatusText.Foreground = (Brush)FindResource("AccentBlueBrush");
        }

        var exePath = Environment.ProcessPath ?? string.Empty;
        bool registered = NxmProtocolService.IsRegistered(exePath);
        NxmStatusText.Text = registered ? "nxm:// 协议：✅ 已注册至本软件" : "nxm:// 协议：未注册";
        NxmStatusText.Foreground = registered
            ? (Brush)FindResource("AccentGreenBrush")
            : (Brush)FindResource("TextMutedBrush");

        if (Lc2ProtoStatusText != null)
        {
            bool lc2Reg = Lc2ProtocolService.IsRegistered(exePath);
            Lc2ProtoStatusText.Text = lc2Reg
                ? LocalizationService.T("lc2mm:// 一键协议：✅ 已注册至本软件", "lc2mm:// protocol: ✅ Registered")
                : LocalizationService.T("lc2mm:// 一键协议：未注册", "lc2mm:// protocol: Not registered");
            Lc2ProtoStatusText.Foreground = lc2Reg
                ? (Brush)FindResource("AccentGreenBrush")
                : (Brush)FindResource("TextMutedBrush");
        }
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PanelInstalled == null) return;

        if (PanelConfig.Visibility == Visibility.Visible && NavConfig.IsChecked != true && _isActiveCfgDirty)
        {
            if (!ConfirmDiscardOrSaveDirtyCfg())
            {
                NavConfig.IsChecked = true;
                return;
            }
        }

        PanelInstalled.Visibility = NavInstalled.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelOnline.Visibility = NavOnline.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelConfig.Visibility = NavConfig.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelLogs.Visibility = NavLogs.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelSettings.Visibility = NavSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (NavInstalled.IsChecked != true && NavOnline.IsChecked != true)
        {
            CloseDetailDrawer();
        }

        if (NavInstalled.IsChecked == true) RefreshInstalledView();
        else if (NavOnline.IsChecked == true) RenderOnlineList();
        else if (NavConfig.IsChecked == true) RefreshConfigFiles();
        else if (NavLogs.IsChecked == true) RefreshLogs();
        else if (NavSettings.IsChecked == true)
        {
            RefreshStatusBadges();
            RefreshAccountAndNxmBadges();
            RefreshModCacheStats();
        }
    }

    private void GoToOnlineStore_Click(object sender, RoutedEventArgs e) => NavOnline.IsChecked = true;

    // ==================== PRESET MANAGEMENT & EXPORT/IMPORT ====================

    private void PresetComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressPresetSelection || PresetComboBox.SelectedItem is not ModPreset selected) return;
        _activePreset = selected;
        _settings.ActivePresetId = selected.Id;
        _settingsService.Save(_settings);

        if (GameLocator.ValidateGameDirectory(_settings.GameDirectory))
        {
            try
            {
                var (en, dis) = PluginManagerService.ApplyPreset(_settings.GameDirectory, selected);
                RefreshInstalledView();
                SetStatus($"已切换方案「{selected.Name}」：启用 {en} 个，禁用 {dis} 个");
            }
            catch (Exception ex)
            {
                ShowError("应用方案失败", ex);
            }
        }
    }

    private void NewPreset_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new InputDialog("新建方案", "请输入新方案名称（会记录当前启用状态）：", $"方案 {_settings.Presets.Count + 1}") { Owner = this };
        if (dlg.ShowDialog() != true) return;

        var preset = new ModPreset { Name = dlg.ResultText };
        if (GameLocator.ValidateGameDirectory(_settings.GameDirectory))
            PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, preset);

        _settings.Presets.Add(preset);
        _activePreset = preset;
        _settings.ActivePresetId = preset.Id;
        _settingsService.Save(_settings);

        RefreshPresetCombo();
        SetStatus($"已创建方案：{preset.Name}");
    }

    private void SavePreset_Click(object sender, RoutedEventArgs e)
    {
        if (_activePreset == null || !GameLocator.ValidateGameDirectory(_settings.GameDirectory)) return;
        PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, _activePreset);
        _settingsService.Save(_settings);
        SetStatus($"已保存方案「{_activePreset.Name}」（共 {_activePreset.EnabledPluginKeys.Count} 个启用）");
    }

    private void RenamePreset_Click(object sender, RoutedEventArgs e)
    {
        if (_activePreset == null) return;
        var dlg = new InputDialog("重命名方案", "请输入新名称：", _activePreset.Name) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        _activePreset.Name = dlg.ResultText;
        _settingsService.Save(_settings);
        RefreshPresetCombo();
        SetStatus($"方案已重命名为：{dlg.ResultText}");
    }

    private void DeletePreset_Click(object sender, RoutedEventArgs e)
    {
        if (_activePreset == null || _settings.Presets.Count <= 1)
        {
            MessageBox.Show("至少需要保留一个方案。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (MessageBox.Show($"确定删除方案「{_activePreset.Name}」吗？（不会删除 plugins 文件）", "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _settings.Presets.Remove(_activePreset);
        _activePreset = _settings.Presets[0];
        _settings.ActivePresetId = _activePreset.Id;
        _settingsService.Save(_settings);
        RefreshPresetCombo();
        SetStatus("方案已删除");
    }

    private void ExportPreset_Click(object sender, RoutedEventArgs e)
    {
        if (_activePreset == null) return;
        try
        {
            PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, _activePreset);
            var shareCode = PresetShareService.ExportToShareCode(_activePreset, _settings, _settings.GameDirectory);
            var json = PresetShareService.ExportToJson(_activePreset, _settings, _settings.GameDirectory);
            var dlg = new ShareCodeDialog(
                "导出方案分享码",
                $"当前方案「{_activePreset.Name}」已生成分享码（可复制发给好友，或保存为 JSON 文件）：",
                isExport: true,
                initialText: shareCode,
                jsonContent: json) { Owner = this };
            dlg.ShowDialog();
        }
        catch (Exception ex)
        {
            ShowError("导出方案失败", ex);
        }
    }

    private async void ImportPreset_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ShareCodeDialog(
            LocalizationService.T("导入方案", "Import Profile"),
            LocalizationService.T(
                "请粘贴好友分享的 LC2P:... 分享码、lc2mm://preset/... 一键链接，或点击「从 JSON 读取」：",
                "Paste a friend's LC2P:... share code, lc2mm://preset/... link, or load a JSON file:"),
            isExport: false) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        try
        {
            var rawInput = dlg.ResultText;
            if (rawInput.StartsWith("lc2mm://", StringComparison.OrdinalIgnoreCase))
            {
                var uriAction = Lc2ProtocolService.ParseUrl(rawInput);
                if (uriAction?.Kind != Lc2UriActionKind.ImportPreset || string.IsNullOrWhiteSpace(uriAction.ShareCode))
                {
                    throw new InvalidOperationException(LocalizationService.T("无法识别此 lc2mm:// 方案链接。", "Invalid lc2mm:// preset link."));
                }
                rawInput = uriAction.ShareCode;
            }

            var payload = PresetShareService.ParseExportOrShareCode(rawInput);
            await ApplyImportedPresetPayloadAsync(payload);
        }
        catch (Exception ex)
        {
            ShowError(LocalizationService.T("导入方案失败", "Failed to import profile"), ex);
        }
    }

    private async Task ApplyImportedPresetPayloadAsync(PresetExportPayload payload)
    {
        var (preset, missing) = PresetShareService.ImportPayload(payload, _settings, _settings.GameDirectory);
        _activePreset = preset;
        _settingsService.Save(_settings);

        if (GameLocator.ValidateGameDirectory(_settings.GameDirectory))
            PluginManagerService.ApplyPreset(_settings.GameDirectory, preset);

        RefreshPresetCombo();
        RefreshInstalledView();

        var missingGitHub = missing.Where(m => !string.IsNullOrWhiteSpace(m.GitHubRepo)).ToList();
        if (missingGitHub.Count > 0)
        {
            var ghNames = string.Join("\n• ", missingGitHub.Select(m => $"{m.Name} ({m.GitHubRepo})"));
            if (MessageBox.Show(
                    LocalizationService.T(
                        $"已导入方案「{preset.Name}」。\n以下 {missingGitHub.Count} 个 GitHub Mod 尚未安装，是否现在免登录自动一键补装并启用？\n\n• {ghNames}",
                        $"Imported profile '{preset.Name}'.\nInstall {missingGitHub.Count} missing GitHub mod(s) automatically now?\n\n• {ghNames}"),
                    LocalizationService.T("自动补装 GitHub Mod", "Install Missing GitHub Mods"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                var remainingMissing = missing.Where(m => string.IsNullOrWhiteSpace(m.GitHubRepo)).ToList();
                foreach (var ghItem in missingGitHub)
                {
                    await InstallOrUpdateGitHubModAsync(ghItem.GitHubRepo!);
                    var rec = _settings.InstalledMods.FirstOrDefault(r =>
                        !string.IsNullOrWhiteSpace(r.GitHubRepo) &&
                        string.Equals(r.GitHubRepo, ghItem.GitHubRepo, StringComparison.OrdinalIgnoreCase));
                    if (rec != null)
                    {
                        foreach (var k in rec.PluginKeys)
                        {
                            if (!preset.EnabledPluginKeys.Contains(k, StringComparer.OrdinalIgnoreCase))
                                preset.EnabledPluginKeys.Add(k);
                        }
                    }
                    else
                    {
                        remainingMissing.Add(ghItem);
                    }
                }
                _settingsService.Save(_settings);
                if (GameLocator.ValidateGameDirectory(_settings.GameDirectory))
                    PluginManagerService.ApplyPreset(_settings.GameDirectory, preset);
                RefreshInstalledView();
                missing = remainingMissing;
            }
        }

        if (missing.Count > 0)
        {
            var names = string.Join("\n• ", missing.Select(m =>
                m.NexusModId.HasValue ? $"{m.Name} (Nexus #{m.NexusModId})" :
                !string.IsNullOrWhiteSpace(m.GitHubRepo) ? $"{m.Name} ({m.GitHubRepo})" :
                m.Name));
            MessageBox.Show(
                LocalizationService.T(
                    $"已导入方案「{preset.Name}」。\n以下 Mod 本机尚未安装，可去「在线商店」补装：\n\n• {names}",
                    $"Imported profile '{preset.Name}'.\nMissing mods (install them from Online Store):\n\n• {names}"),
                LocalizationService.T("导入完成（有缺失项）", "Import Complete (Missing Mods)"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(
                LocalizationService.T(
                    $"已成功导入并切换至方案「{preset.Name}」，全部 Mod 均已就绪！",
                    $"Imported and switched to profile '{preset.Name}'. All mods are ready!"),
                LocalizationService.T("导入完成", "Import Complete"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        SetStatus(LocalizationService.T($"已导入方案：{preset.Name}", $"Imported profile: {preset.Name}"));
    }

    // ==================== LAUNCH ====================

    private void LaunchDropdown_Click(object sender, RoutedEventArgs e)
    {
        LaunchModePopup.IsOpen = !LaunchModePopup.IsOpen;
    }

    private void LaunchModded_Click(object sender, RoutedEventArgs e)
    {
        LaunchModePopup.IsOpen = false;
        try
        {
            DoorstopService.SetModMode(_settings.GameDirectory, enableMods: true, toggleWinHttpRename: true);
            RefreshStatusBadges();
            DoorstopService.LaunchGame(_settings.GameDirectory, _settings);
            SetStatus(LocalizationService.T("已切换至 Mod 模式并启动游戏", "Switched to Modded mode and launched game"));
        }
        catch (Exception ex)
        {
            ShowError(LocalizationService.T("Mod 启动失败", "Failed to launch modded"), ex);
        }
    }

    private void LaunchVanilla_Click(object sender, RoutedEventArgs e)
    {
        LaunchModePopup.IsOpen = false;
        try
        {
            DoorstopService.SetModMode(_settings.GameDirectory, enableMods: false, toggleWinHttpRename: _settings.DisableWinHttpOnVanilla);
            RefreshStatusBadges();
            DoorstopService.LaunchGame(_settings.GameDirectory, _settings);
            SetStatus(LocalizationService.T("已切换至纯净原版并启动游戏", "Switched to Vanilla mode and launched game"));
        }
        catch (Exception ex)
        {
            ShowError(LocalizationService.T("纯净原版启动失败", "Failed to launch vanilla"), ex);
        }
    }

    // ==================== INSTALLED VIEW (UNIFIED TRACKED + MANUAL) ====================

    private void RefreshInstalled_Click(object sender, RoutedEventArgs e)
    {
        RefreshStatusBadges();
        RefreshInstalledView();
        SetStatus("已刷新已安装 Mod 列表");
    }

    private void RefreshInstalledView()
    {
        var plugins = PluginManagerService.ScanPlugins(_settings.GameDirectory);
        var coveredPluginKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cards = new List<InstalledCardItem>();
        var catalogMap = _onlineCatalog.ToDictionary(m => m.ModId);
        int maxCatalogDownloads = _onlineCatalog.Count > 0
            ? Math.Max(1, _onlineCatalog.Max(m => m.Downloads))
            : 1;

        // Clean stale tracked records whose files were manually deleted
        var validRecords = new List<InstalledModRecord>();
        bool cleanedAny = false;
        foreach (var rec in _settings.InstalledMods)
        {
            var matched = plugins.Where(p => rec.PluginKeys.Contains(p.RelativeKey, StringComparer.OrdinalIgnoreCase)).ToList();
            if (matched.Count == 0 && rec.PluginKeys.Count > 0)
            {
                cleanedAny = true;
                continue;
            }
            validRecords.Add(rec);
            foreach (var p in matched) coveredPluginKeys.Add(p.RelativeKey);

            bool isEnabled = matched.Count == 0 || matched.Any(p => p.Enabled);
            string? latestVer = null;
            bool hasUpdate = false;
            int downloads = 0;
            int endorsements = 0;
            DateTime updatedAt = rec.NexusUpdatedAt ?? default;
            if (rec.NexusModId.HasValue && catalogMap.TryGetValue(rec.NexusModId.Value, out var online))
            {
                latestVer = online.Version;
                hasUpdate = NexusModsService.IsNewerVersion(rec.Version, online.Version);
                downloads = online.Downloads;
                endorsements = online.Endorsements;
                if (online.UpdatedAt != default) updatedAt = online.UpdatedAt;
            }
            else if (!string.IsNullOrWhiteSpace(rec.GitHubRepo) && _gitHubLatestCache.TryGetValue(rec.GitHubRepo, out var ghRel))
            {
                latestVer = ghRel.TagName;
                hasUpdate = NexusModsService.IsNewerVersion(rec.Version, ghRel.TagName);
                downloads = ghRel.TotalDownloads;
                if (ghRel.PublishedAt != default) updatedAt = ghRel.PublishedAt;
            }
            if (updatedAt == default && matched.Count > 0)
            {
                try { updatedAt = File.GetLastWriteTime(matched[0].FullPath); } catch { }
            }
            if (updatedAt == default) updatedAt = rec.InstalledAt.ToLocalTime();

            var keyId = "rec:" + rec.Id;
            var displayedSummary = _translationService.GetDisplaySummary(rec.NexusModId, rec.Summary, _settings.TranslateDescriptions);
            var origLine = (!string.IsNullOrWhiteSpace(rec.Summary) &&
                            !string.Equals(displayedSummary, rec.Summary, StringComparison.Ordinal))
                ? $"原文：{rec.Summary}"
                : string.Empty;

            cards.Add(new InstalledCardItem
            {
                KeyId = keyId,
                NexusModId = rec.NexusModId,
                GitHubRepo = rec.GitHubRepo,
                TrackedRecord = rec,
                Name = rec.Name,
                Version = rec.Version,
                Author = rec.Author,
                UpdatedAt = updatedAt,
                InstalledAt = rec.InstalledAt,
                Downloads = downloads,
                Endorsements = endorsements,
                MaxCatalogDownloads = maxCatalogDownloads,
                Enabled = isEnabled,
                HasUpdate = hasUpdate,
                LatestVersion = latestVer,
                Subtitle = string.IsNullOrWhiteSpace(displayedSummary) ? $"来源：{rec.SourceFileName}" : displayedSummary,
                DetailSummary = string.IsNullOrWhiteSpace(displayedSummary) ? $"来源文件：{rec.SourceFileName}" : displayedSummary,
                OriginalSummaryLine = origLine,
                FilesSummary = $"包含文件 ({rec.ManagedFiles.Count})：\n" + string.Join("\n", rec.ManagedFiles.Take(12)),
                IsExpanded = _expandedKeys.Contains(keyId),
                ThumbnailSource = TryGetCachedThumb(rec.NexusModId.HasValue
                    ? $"nx:{rec.NexusModId.Value}"
                    : (!string.IsNullOrWhiteSpace(rec.GitHubRepo) ? $"gh:{rec.GitHubRepo}" : string.Empty))
            });
        }

        if (cleanedAny)
        {
            _settings.InstalledMods = validRecords;
            _settingsService.Save(_settings);
        }

        // Add any manually placed DLLs not covered by tracked records
        foreach (var p in plugins)
        {
            if (coveredPluginKeys.Contains(p.RelativeKey)) continue;
            var keyId = "man:" + p.RelativeKey;
            DateTime fileDate = default;
            try { fileDate = File.GetLastWriteTime(p.FullPath); } catch { }
            cards.Add(new InstalledCardItem
            {
                KeyId = keyId,
                ManualPlugin = p,
                Name = p.DisplayName,
                Version = p.Version,
                Author = p.Author,
                UpdatedAt = fileDate,
                InstalledAt = fileDate,
                IsManual = true,
                MaxCatalogDownloads = maxCatalogDownloads,
                Enabled = p.Enabled,
                Subtitle = $"{p.RelativeKey}",
                DetailSummary = string.IsNullOrWhiteSpace(p.Description) ? "手动放入 BepInEx\\plugins 的插件文件（未关联 Nexus ID，无法自动检测更新）。" : p.Description,
                FilesSummary = $"文件：{p.FullPath}",
                IsExpanded = _expandedKeys.Contains(keyId)
            });
        }

        _installedCards = cards;
        InstalledBadgeText.Text = cards.Count.ToString();

        var updatableCount = cards.Count(c => c.HasUpdate);
        if (updatableCount > 0 && !_updateBannerDismissed)
        {
            UpdateBannerText.Text = $"发现 {updatableCount} 个 Mod 有新版本可用！";
            UpdateBanner.Visibility = Visibility.Visible;
        }
        else
        {
            UpdateBanner.Visibility = Visibility.Collapsed;
        }

        ApplyInstalledFilter();
        RefreshCompatibilitySummary();
        _ = LoadThumbnailsForInstalledAsync(cards);
    }

    private void ApplyInstalledFilter()
    {
        var keyword = InstalledSearchBox.Text.Trim();
        var sortIdx = InstalledSortCombo.SelectedIndex;
        var modeIdx = InstalledDisabledModeCombo?.SelectedIndex ?? 0;

        IEnumerable<InstalledCardItem> query = _installedCards;

        if (!string.IsNullOrEmpty(keyword))
        {
            query = query.Where(c =>
                c.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                c.Author.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                c.Subtitle.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        }

        query = modeIdx switch
        {
            2 => query.Where(c => c.Enabled),        // 隐藏已禁用
            3 => query.Where(c => !c.Enabled),       // 仅已禁用
            4 => query.Where(c => c.HasUpdate),      // 仅可更新
            _ => query
        };

        IOrderedEnumerable<InstalledCardItem> ordered;
        if (modeIdx == 0) // 已禁用沉底
        {
            ordered = query.OrderByDescending(c => c.Enabled);
            ordered = sortIdx switch
            {
                0 => ordered.ThenByDescending(c => c.HasUpdate).ThenBy(c => c.UpdatedAt, _installedSortAscending ? Comparer<DateTime>.Default : Comparer<DateTime>.Create((a, b) => b.CompareTo(a))),
                1 => _installedSortAscending ? ordered.ThenBy(c => c.UpdatedAt) : ordered.ThenByDescending(c => c.UpdatedAt),
                2 => _installedSortAscending ? ordered.ThenBy(c => c.InstalledAt) : ordered.ThenByDescending(c => c.InstalledAt),
                _ => _installedSortAscending ? ordered.ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase) : ordered.ThenByDescending(c => c.Name, StringComparer.OrdinalIgnoreCase)
            };
        }
        else if (modeIdx == 1) // 已禁用置顶
        {
            ordered = query.OrderBy(c => c.Enabled);
            ordered = sortIdx switch
            {
                0 => ordered.ThenByDescending(c => c.HasUpdate).ThenByDescending(c => c.UpdatedAt),
                1 => _installedSortAscending ? ordered.ThenBy(c => c.UpdatedAt) : ordered.ThenByDescending(c => c.UpdatedAt),
                2 => _installedSortAscending ? ordered.ThenBy(c => c.InstalledAt) : ordered.ThenByDescending(c => c.InstalledAt),
                _ => _installedSortAscending ? ordered.ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase) : ordered.ThenByDescending(c => c.Name, StringComparer.OrdinalIgnoreCase)
            };
        }
        else
        {
            ordered = sortIdx switch
            {
                0 => query.OrderByDescending(c => c.HasUpdate).ThenByDescending(c => c.UpdatedAt),
                1 => _installedSortAscending ? query.OrderBy(c => c.UpdatedAt) : query.OrderByDescending(c => c.UpdatedAt),
                2 => _installedSortAscending ? query.OrderBy(c => c.InstalledAt) : query.OrderByDescending(c => c.InstalledAt),
                _ => _installedSortAscending ? query.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase) : query.OrderByDescending(c => c.Name, StringComparer.OrdinalIgnoreCase)
            };
        }

        var result = ordered.ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
        InstalledListControl.ItemsSource = result;

        var enabledCount = _installedCards.Count(c => c.Enabled);
        InstalledCountText.Text = string.IsNullOrEmpty(keyword)
            ? LocalizationService.T($"共 {_installedCards.Count} 个 Mod，已启用 {enabledCount} 个", $"{_installedCards.Count} mods ({enabledCount} enabled)")
            : LocalizationService.T($"搜索「{keyword}」：找到 {result.Count} / {_installedCards.Count} 个（已启用 {enabledCount} 个）", $"Search \"{keyword}\": {result.Count} / {_installedCards.Count}");

        if (_installedCards.Count == 0)
        {
            var gameStatus = GameLocator.InspectGameDirectory(_settings.GameDirectory);
            if (!gameStatus.IsValid)
            {
                EmptyBannerTitle.Text = LocalizationService.T("未自动检测到《失落城堡 2》目录", "Lost Castle 2 folder not detected");
                EmptyBannerDesc.Text = LocalizationService.T(
                    "请点击「自动检测 Steam 目录」，或手动浏览选择包含 LostCastle2.exe 的游戏安装目录。",
                    "Click 'Auto-Detect Steam' or browse to the folder containing LostCastle2.exe.");
                EmptyPrimaryBtn.Content = LocalizationService.T("自动检测 Steam 目录", "Auto-Detect Steam");
                EmptyPrimaryBtn.Tag = "detect";
                EmptySecondaryBtn.Content = LocalizationService.T("手动浏览目录", "Browse Folder");
                EmptySecondaryBtn.Tag = "browse";
            }
            else
            {
                EmptyBannerTitle.Text = gameStatus.IsBepInExInstalled
                    ? LocalizationService.T("还没有安装任何 Mod", "No mods installed yet")
                    : LocalizationService.T("尚未安装 BepInEx 6 (IL2CPP) 框架", "BepInEx 6 (IL2CPP) not installed");
                EmptyBannerDesc.Text = gameStatus.IsBepInExInstalled
                    ? LocalizationService.T("可以直接前往「在线商店」浏览并安装，或将 .zip / .dll 拖入此窗口。", "Go to Online Store to install mods, or drop .zip / .dll files here.")
                    : LocalizationService.T("请点击「前往在线商店」，顶部已置顶 BepInEx 6，支持一键下载并安装。", "Open Online Store and install the pinned BepInEx 6 framework first.");
                EmptyPrimaryBtn.Content = LocalizationService.T("前往在线商店", "Open Online Store");
                EmptyPrimaryBtn.Tag = "store";
                EmptySecondaryBtn.Content = LocalizationService.T("本地导入 (.zip/.dll)", "Import (.zip/.dll)");
                EmptySecondaryBtn.Tag = "import";
            }
            EmptyInstalledBanner.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyInstalledBanner.Visibility = Visibility.Collapsed;
        }
    }

    private void EmptyPrimaryBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.Equals(EmptyPrimaryBtn.Tag?.ToString(), "detect", StringComparison.Ordinal))
            AutoDetectGameDir_Click(sender, e);
        else
            GoToOnlineStore_Click(sender, e);
    }

    private void EmptySecondaryBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.Equals(EmptySecondaryBtn.Tag?.ToString(), "browse", StringComparison.Ordinal))
            BrowseGameDir_Click(sender, e);
        else
            ImportMod_Click(sender, e);
    }

    private void InstalledSortDir_Click(object sender, RoutedEventArgs e)
    {
        _installedSortAscending = !_installedSortAscending;
        InstalledSortDirBtn.Content = _installedSortAscending ? "↑" : "↓";
        ApplyInstalledFilter();
    }

    private void EnableAllMods_Click(object sender, RoutedEventArgs e) => SetAllModsEnabled(true);
    private void DisableAllMods_Click(object sender, RoutedEventArgs e) => SetAllModsEnabled(false);

    private void SetAllModsEnabled(bool enable)
    {
        if (!GameLocator.ValidateGameDirectory(_settings.GameDirectory)) return;
        try
        {
            int count = 0;
            foreach (var card in _installedCards)
            {
                if (card.Enabled == enable) continue;
                if (card.TrackedRecord != null)
                {
                    PluginManagerService.SetTrackedModEnabled(card.TrackedRecord, _settings.GameDirectory, enable);
                    count++;
                }
                else if (card.ManualPlugin != null)
                {
                    PluginManagerService.SetPluginEnabled(card.ManualPlugin, enable);
                    count++;
                }
            }
            if (_activePreset != null)
            {
                PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, _activePreset);
                _settingsService.Save(_settings);
            }
            RefreshInstalledView();
            var msg = enable
                ? LocalizationService.T($"已全部启用（变更 {count} 项）", $"Enabled all ({count} changed)")
                : LocalizationService.T($"已全部禁用（变更 {count} 项）", $"Disabled all ({count} changed)");
            SetStatus(msg);
            ShowToast(msg);
        }
        catch (Exception ex)
        {
            ShowError(LocalizationService.T("批量切换失败", "Batch toggle failed"), ex);
        }
    }

    private void InstalledFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (InstalledListControl == null) return;
        ApplyInstalledFilter();
    }

    private void InstalledToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox cb || cb.Tag is not string keyId) return;
        var card = _installedCards.FirstOrDefault(c => c.KeyId == keyId);
        if (card == null) return;

        bool enable = cb.IsChecked == true;
        try
        {
            if (card.TrackedRecord != null)
                PluginManagerService.SetTrackedModEnabled(card.TrackedRecord, _settings.GameDirectory, enable);
            else if (card.ManualPlugin != null)
                PluginManagerService.SetPluginEnabled(card.ManualPlugin, enable);

            card.Enabled = enable;
            if (_activePreset != null)
            {
                PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, _activePreset);
                _settingsService.Save(_settings);
            }

            var enabledCount = _installedCards.Count(c => c.Enabled);
            InstalledCountText.Text = $"共 {_installedCards.Count} 个 Mod，已启用 {enabledCount} 个";
            RefreshCompatibilitySummary();
            SetStatus($"{(enable ? "已启用" : "已禁用")}：{card.Name}");
        }
        catch (Exception ex)
        {
            cb.IsChecked = !enable;
            ShowError("切换状态失败", ex);
        }
    }

    private void InstalledExpand_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string keyId) return;
        if (!_expandedKeys.Remove(keyId)) _expandedKeys.Add(keyId);
        RefreshInstalledView();
    }

    private void InstalledOpenNexus_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string keyId) return;
        var card = _installedCards.FirstOrDefault(c => c.KeyId == keyId);
        if (card?.NexusModId is int modId) OpenUrl(NexusModsService.GetModPageUrl(modId));
    }

    private void InstalledOpenGitHub_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string keyId) return;
        var card = _installedCards.FirstOrDefault(c => c.KeyId == keyId);
        if (card != null && !string.IsNullOrWhiteSpace(card.GitHubRepo))
            OpenUrl(GitHubModService.GetRepoUrl(card.GitHubRepo));
    }

    private void ManualLinkNexus_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string keyId) return;
        var card = _installedCards.FirstOrDefault(c => c.KeyId == keyId);
        if (card?.ManualPlugin == null) return;

        var dlg = new InputDialog(
            "手动关联 Nexus Mods",
            $"请输入「{card.Name}」对应的 Nexus Mod ID（例如 31）或完整网址：",
            "") { Owner = this };
        if (dlg.ShowDialog() != true) return;

        var modId = ModAutoMatcherService.ParseNexusModIdInput(dlg.ResultText);
        if (!modId.HasValue)
        {
            ShowToast("未能识别有效的 Nexus Mod ID", isWarning: true);
            return;
        }

        var cat = _onlineCatalog.FirstOrDefault(m => m.ModId == modId.Value);
        var rec = new InstalledModRecord
        {
            NexusModId = modId.Value,
            Name = cat?.Name ?? card.Name,
            Version = card.Version,
            Author = cat?.Author ?? card.Author,
            Summary = cat?.Summary ?? card.DetailSummary,
            PictureUrl = cat?.PictureUrl ?? string.Empty,
            NexusUpdatedAt = cat?.UpdatedAt == default ? null : cat?.UpdatedAt,
            InstalledAt = File.Exists(card.ManualPlugin.FullPath) ? File.GetLastWriteTimeUtc(card.ManualPlugin.FullPath) : DateTime.UtcNow,
            SourceFileName = Path.GetFileName(card.ManualPlugin.FullPath),
            PluginKeys = new List<string> { card.ManualPlugin.RelativeKey },
            ManagedFiles = new List<string> { $"plugins/{card.ManualPlugin.RelativeKey}" }
        };

        _settings.InstalledMods.Add(rec);
        _settingsService.Save(_settings);
        RefreshInstalledView();
        RenderOnlineList();
        ShowToast($"已关联至 Nexus #{modId.Value}（{rec.Name}）");
    }

    private async void InstallFromGitHub_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new InputDialog(
            "从 GitHub Release 安装 Mod",
            "粘贴 GitHub 仓库地址（如 owner/repo 或 https://github.com/owner/repo）：",
            "") { Owner = this };
        if (dlg.ShowDialog() != true) return;

        var slug = GitHubModService.NormalizeRepoSlug(dlg.ResultText);
        if (string.IsNullOrEmpty(slug))
        {
            ShowToast("无效的 GitHub 仓库地址", isWarning: true);
            return;
        }

        await InstallOrUpdateGitHubModAsync(slug);
    }

    private ImageSource? TryGetCachedThumb(string cacheKey) =>
        !string.IsNullOrEmpty(cacheKey) && _thumbMemoryCache.TryGetValue(cacheKey, out var img) ? img : null;

    private async Task InstallOrUpdateGitHubModAsync(string repoSlug, OnlineModInfo? catalogHint = null)
    {
        try
        {
            var normalizedSlug = GitHubModService.NormalizeRepoSlug(repoSlug) ?? repoSlug;
            SetStatus($"正在获取 GitHub 仓库 {normalizedSlug} 的最新 Release…");
            var rel = await GitHubModService.FetchLatestReleaseAsync(normalizedSlug);
            if (rel == null || string.IsNullOrWhiteSpace(rel.AssetDownloadUrl))
            {
                ShowToast($"仓库 {normalizedSlug} 未找到可下载的 .zip/.dll/.7z/.rar Release 附件", isWarning: true);
                SetStatus($"仓库 {normalizedSlug} 无可用 Release 附件");
                return;
            }

            _gitHubLatestCache[normalizedSlug] = rel;

            // Remember custom repos so they remain as cards in Online Store
            bool isBuiltIn = GitHubModService.CurrentCuratedRepos.Any(b =>
                string.Equals(b.RepoSlug, normalizedSlug, StringComparison.OrdinalIgnoreCase));
            if (!isBuiltIn && !_settings.CustomGitHubRepos.Any(r =>
                string.Equals(r, normalizedSlug, StringComparison.OrdinalIgnoreCase)))
            {
                _settings.CustomGitHubRepos.Add(normalizedSlug);
                _settingsService.Save(_settings);
            }

            var curated = GitHubModService.CurrentCuratedRepos.FirstOrDefault(b =>
                string.Equals(b.RepoSlug, normalizedSlug, StringComparison.OrdinalIgnoreCase));
            var onlineInfo = GitHubModService.ToOnlineModInfo(normalizedSlug, rel, curated);
            int existingIdx = _gitHubCatalog.FindIndex(g =>
                string.Equals(g.GitHubRepo, normalizedSlug, StringComparison.OrdinalIgnoreCase));
            if (existingIdx >= 0) _gitHubCatalog[existingIdx] = onlineInfo;
            else _gitHubCatalog.Add(onlineInfo);
            OnlineBadgeText.Text = (_onlineCatalog.Count + _gitHubCatalog.Count).ToString();

            var pending = new PendingNexusInstall
            {
                GitHubRepo = normalizedSlug,
                GitHubReleaseUrl = rel.HtmlUrl,
                Name = !string.IsNullOrWhiteSpace(catalogHint?.Name)
                    ? catalogHint!.Name
                    : onlineInfo.Name,
                Version = string.IsNullOrWhiteSpace(rel.TagName) ? "1.0.0" : rel.TagName,
                Author = !string.IsNullOrWhiteSpace(rel.Author)
                    ? rel.Author
                    : (normalizedSlug.Split('/').FirstOrDefault() ?? string.Empty),
                Summary = !string.IsNullOrWhiteSpace(catalogHint?.Summary)
                    ? catalogHint!.Summary
                    : onlineInfo.Summary,
                PictureUrl = !string.IsNullOrWhiteSpace(rel.AvatarUrl)
                    ? rel.AvatarUrl
                    : (catalogHint?.PictureUrl ?? string.Empty),
                NexusUpdatedAt = rel.PublishedAt == default ? null : rel.PublishedAt,
                RequestedAt = DateTime.UtcNow
            };

            var cachedPkg = _settings.EnableModCache
                ? ModCacheService.TryFindCachedPackage(_paths.ModCacheDir, null, normalizedSlug, rel.TagName)
                : null;
            if (!string.IsNullOrEmpty(cachedPkg))
            {
                var outcome = PluginManagerService.ImportPackageWithTracking(cachedPkg, _settings.GameDirectory, _settings, pending);
                FinalizeImport(outcome);
                ShowToast(LocalizationService.T($"已从本地缓存秒装：{pending.Name} {pending.Version}", $"Installed from cache: {pending.Name} {pending.Version}"));
                RenderOnlineList();
                return;
            }

            await DownloadAndInstallFromUrlAsync(rel.AssetDownloadUrl, rel.AssetName, pending);
            RenderOnlineList();
        }
        catch (Exception ex)
        {
            HideProgress();
            ShowError($"从 GitHub 安装「{repoSlug}」失败", ex);
        }
    }

    private void InstalledLocate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string keyId) return;
        var card = _installedCards.FirstOrDefault(c => c.KeyId == keyId);
        if (card == null) return;

        string? targetFile = null;
        if (card.ManualPlugin != null) targetFile = card.ManualPlugin.FullPath;
        else if (card.TrackedRecord != null && card.TrackedRecord.PluginKeys.Count > 0)
        {
            var rel = card.TrackedRecord.PluginKeys[0].Replace('/', Path.DirectorySeparatorChar);
            var p1 = Path.Combine(PluginManagerService.GetPluginsDir(_settings.GameDirectory), rel);
            targetFile = File.Exists(p1) ? p1 : (File.Exists(p1 + ".disabled") ? p1 + ".disabled" : null);
        }

        if (!string.IsNullOrEmpty(targetFile) && File.Exists(targetFile))
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{targetFile}\"") { UseShellExecute = true });
        else
            OpenPluginsFolder_Click(sender, e);
    }

    private void InstalledUninstall_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string keyId) return;
        var card = _installedCards.FirstOrDefault(c => c.KeyId == keyId);
        if (card == null) return;

        if (MessageBox.Show($"确定要卸载「{card.Name}」吗？\n（仅移除插件文件，会保留 BepInEx\\config 中的配置文件）", "确认卸载", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        try
        {
            if (card.TrackedRecord != null)
                PluginManagerService.UninstallTrackedMod(card.TrackedRecord, _settings.GameDirectory, _settings);
            else if (card.ManualPlugin != null)
                PluginManagerService.DeletePlugin(card.ManualPlugin, _settings.GameDirectory);

            if (_activePreset != null)
                PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, _activePreset);

            _settingsService.Save(_settings);
            RefreshInstalledView();
            RenderOnlineList();
            SetStatus($"已卸载：{card.Name}");
        }
        catch (Exception ex)
        {
            ShowError("卸载失败", ex);
        }
    }

    private async void InstalledUpdateMod_Click(object sender, RoutedEventArgs e)
    {
        if (_isOpeningInstallDialog) return;
        if (sender is not Button btn || btn.Tag is not string keyId) return;
        var card = _installedCards.FirstOrDefault(c => c.KeyId == keyId);
        if (card == null) return;

        var originalContent = btn.Content;
        _isOpeningInstallDialog = true;
        btn.IsEnabled = false;
        btn.Content = "加载中…";
        try
        {
            if (card.NexusModId is int modId)
            {
                var info = _onlineCatalog.FirstOrDefault(m => m.ModId == modId);
                if (info != null) await StartInstallOrUpdateModAsync(info);
            }
            else if (!string.IsNullOrWhiteSpace(card.GitHubRepo))
            {
                await InstallOrUpdateGitHubModAsync(card.GitHubRepo);
            }
        }
        finally
        {
            btn.Content = originalContent;
            btn.IsEnabled = true;
            _isOpeningInstallDialog = false;
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        _updateBannerDismissed = false;
        _bepUpdateBannerDismissed = false;
        await RunFullUpdateCheckAsync(isScheduled: false, silent: false);
    }

    private void DismissUpdateBanner_Click(object sender, RoutedEventArgs e)
    {
        _updateBannerDismissed = true;
        UpdateBanner.Visibility = Visibility.Collapsed;
    }

    private void DismissBepInExUpdateBanner_Click(object sender, RoutedEventArgs e)
    {
        _bepUpdateBannerDismissed = true;
        BepInExUpdateBanner.Visibility = Visibility.Collapsed;
    }

    private void DismissCompatibilityBanner_Click(object sender, RoutedEventArgs e)
    {
        _compatBannerDismissed = true;
        CompatibilityBanner.Visibility = Visibility.Collapsed;
    }

    private void RefreshCompatibilitySummary()
    {
        if (!GameLocator.ValidateGameDirectory(_settings.GameDirectory))
        {
            CompatibilityBanner.Visibility = Visibility.Collapsed;
            return;
        }

        var enabledKeys = PluginManagerService.ScanPlugins(_settings.GameDirectory)
            .Where(p => p.Enabled)
            .Select(p => p.RelativeKey)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase);
        var signature = string.Join("|", enabledKeys);
        if (!string.Equals(signature, _lastCompatSignature, StringComparison.OrdinalIgnoreCase))
        {
            _lastCompatSignature = signature;
            _compatBannerDismissed = false;
        }

        var report = CompatibilityCheckService.Analyze(_settings.GameDirectory, _settings, _onlineCatalog);
        _lastCompatReport = report;

        if (report.IsClean || _compatBannerDismissed)
        {
            CompatibilityBanner.Visibility = Visibility.Collapsed;
            return;
        }

        if (report.ErrorCount > 0)
        {
            CompatibilityBanner.Background = CompatErrBg;
            CompatibilityBanner.BorderBrush = CompatErrBorder;
            CompatibilityBannerText.Foreground = CompatErrFg;
            CompatibilityBannerText.Text = report.WarningCount > 0
                ? $"⚠ 兼容性检测发现 {report.ErrorCount} 个严重问题、{report.WarningCount} 个警告提醒"
                : $"⚠ 兼容性检测发现 {report.ErrorCount} 个严重问题，建议先排查再启动游戏";
        }
        else
        {
            CompatibilityBanner.Background = CompatWarnBg;
            CompatibilityBanner.BorderBrush = CompatWarnBorder;
            CompatibilityBannerText.Foreground = CompatWarnFg;
            CompatibilityBannerText.Text = $"⚠ 兼容性检测发现 {report.WarningCount} 个警告提醒";
        }

        CompatibilityBanner.Visibility = Visibility.Visible;
    }

    private void CompatibilityCheck_Click(object sender, RoutedEventArgs e)
    {
        var report = CompatibilityCheckService.Analyze(_settings.GameDirectory, _settings, _onlineCatalog);
        _lastCompatReport = report;
        _compatBannerDismissed = false;
        RefreshCompatibilitySummary();

        var dlg = new CompatibilityDialog(
            report,
            () =>
            {
                var r = CompatibilityCheckService.Analyze(_settings.GameDirectory, _settings, _onlineCatalog);
                _lastCompatReport = r;
                RefreshCompatibilitySummary();
                return r;
            },
            HandleCompatibilityQuickAction,
            () => _installedCards)
        { Owner = this };

        dlg.ShowDialog();
        RefreshInstalledView();
        if (dlg.PendingJumpCard != null)
        {
            JumpToModFromCompatibility(dlg.PendingJumpCard);
            return;
        }
        SetStatus(report.IsClean
            ? "兼容性检测完成：未发现严重问题或冲突"
            : $"兼容性检测完成：{report.ErrorCount} 严重 · {report.WarningCount} 警告 · {report.InfoCount} 提示");
    }

    private void JumpToModFromCompatibility(AffectedModMiniCard card)
    {
        var fresh = card.MatchedInstalledCard != null
            ? _installedCards.FirstOrDefault(c => string.Equals(c.KeyId, card.MatchedInstalledCard.KeyId, StringComparison.OrdinalIgnoreCase))
            : null;
        fresh ??= _installedCards.FirstOrDefault(c => string.Equals(c.Name, card.Name, StringComparison.OrdinalIgnoreCase));
        if (fresh == null && card.NexusModId.HasValue)
            fresh = _installedCards.FirstOrDefault(c => c.NexusModId == card.NexusModId.Value);
        if (fresh == null && !string.IsNullOrWhiteSpace(card.GitHubRepo))
            fresh = _installedCards.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.GitHubRepo) && string.Equals(c.GitHubRepo, card.GitHubRepo, StringComparison.OrdinalIgnoreCase));

        if (fresh != null)
        {
            NavInstalled.IsChecked = true;
            if (!string.IsNullOrWhiteSpace(InstalledSearchBox.Text))
                InstalledSearchBox.Text = string.Empty;
            if (!fresh.Enabled && InstalledDisabledModeCombo.SelectedIndex == 2)
                InstalledDisabledModeCombo.SelectedIndex = 0;

            RefreshInstalledView();
            OpenDetailDrawerForInstalled(fresh);

            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                if (InstalledListControl.ItemContainerGenerator.ContainerFromItem(fresh) is FrameworkElement container)
                {
                    container.BringIntoView();
                }
            });

            ShowToast(LocalizationService.T($"已跳转定位：{fresh.Name}", $"Located: {fresh.Name}"));
            return;
        }

        // Not installed locally -> jump to Online Store and search / open detail drawer
        NavOnline.IsChecked = true;
        var cleanName = System.Text.RegularExpressions.Regex.Replace(card.Name, @"\s*\(#\d+\)\s*$", string.Empty).Trim();
        if (card.NexusModId.HasValue)
        {
            var onlineFound = _onlineCatalog.FirstOrDefault(m => m.ModId == card.NexusModId.Value);
            if (onlineFound != null)
            {
                OnlineSearchBox.Text = onlineFound.Name;
                var onlineCard = _renderedOnlineCards.FirstOrDefault(c => c.CardId == "nx:" + onlineFound.ModId);
                if (onlineCard != null)
                {
                    OpenDetailDrawerForOnline(onlineCard);
                }
                else
                {
                    _detailOnlineMod = onlineFound;
                    _detailInstalledMod = null;
                    _detailData = null;
                    EnsureDetailDrawerVisible();
                    PopulateDetailDrawerHeader();
                    _ = LoadDetailDrawerRemoteAsync(onlineFound.ModId, null, onlineFound.Summary);
                }
                ShowToast(LocalizationService.T($"已跳转至在线商店：{onlineFound.Name}", $"Opened Online Store: {onlineFound.Name}"));
                return;
            }
        }

        OnlineSearchBox.Text = cleanName;
        ShowToast(LocalizationService.T($"已跳转至在线商店：{cleanName}", $"Opened Online Store: {cleanName}"));
    }

    private bool HandleCompatibilityQuickAction(CompatibilityIssue issue)
    {
        switch (issue.QuickActionKind)
        {
            case CompatibilityQuickActionKind.EnableMod:
            case CompatibilityQuickActionKind.DisableMod:
                bool enable = issue.QuickActionKind == CompatibilityQuickActionKind.EnableMod;
                var target = issue.QuickActionTarget;
                try
                {
                    string displayName = target;
                    if (target.StartsWith("rec:", StringComparison.OrdinalIgnoreCase))
                    {
                        var recId = target[4..];
                        var rec = _settings.InstalledMods.FirstOrDefault(r => string.Equals(r.Id, recId, StringComparison.OrdinalIgnoreCase));
                        if (rec == null)
                        {
                            ShowToast("未找到对应的模组记录", isWarning: true);
                            return false;
                        }
                        PluginManagerService.SetTrackedModEnabled(rec, _settings.GameDirectory, enable);
                        displayName = rec.Name;
                    }
                    else
                    {
                        var plugin = PluginManagerService.ScanPlugins(_settings.GameDirectory)
                            .FirstOrDefault(p => string.Equals(p.RelativeKey, target, StringComparison.OrdinalIgnoreCase));
                        if (plugin == null)
                        {
                            ShowToast($"未找到插件：{target}", isWarning: true);
                            return false;
                        }
                        PluginManagerService.SetPluginEnabled(plugin, enable);
                        displayName = plugin.DisplayName;
                    }

                    if (_activePreset != null)
                    {
                        PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, _activePreset);
                        _settingsService.Save(_settings);
                    }

                    RefreshInstalledView();
                    ShowToast($"{(enable ? "已启用" : "已禁用")}：{displayName}");
                }
                catch (Exception ex)
                {
                    ShowError($"{(enable ? "启用" : "禁用")}失败", ex);
                }
                return false;

            case CompatibilityQuickActionKind.OpenLogs:
                NavLogs.IsChecked = true;
                LogSourceCombo.SelectedIndex = 0;
                LogLevelCombo.SelectedIndex = 2;
                RefreshLogs();
                return true;

            case CompatibilityQuickActionKind.OpenOnlineStore:
                NavOnline.IsChecked = true;
                OnlineSearchBox.Text = issue.QuickActionTarget ?? string.Empty;
                return true;

            default:
                return false;
        }
    }

    private async void UpdateAll_Click(object sender, RoutedEventArgs e)
    {
        // GitHub mods always update directly without browser popups!
        var ghUpdates = _installedCards.Where(c => c.HasUpdate && !c.NexusModId.HasValue && !string.IsNullOrWhiteSpace(c.GitHubRepo)).ToList();
        foreach (var gh in ghUpdates)
        {
            await InstallOrUpdateGitHubModAsync(gh.GitHubRepo);
        }

        var updatable = _installedCards.Where(c => c.HasUpdate && c.NexusModId.HasValue).ToList();
        if (updatable.Count == 0)
        {
            if (ghUpdates.Count > 0) SetStatus($"已更新 {ghUpdates.Count} 个 GitHub Mod");
            return;
        }

        if (_settings.NexusAccountIsPremium && !string.IsNullOrWhiteSpace(_settings.NexusApiKey))
        {
            int okCount = 0;
            foreach (var card in updatable)
            {
                var info = _onlineCatalog.FirstOrDefault(m => m.ModId == card.NexusModId!.Value);
                if (info != null)
                {
                    await StartInstallOrUpdateModAsync(info);
                    okCount++;
                }
            }
            SetStatus($"全部更新完成：已处理 {okCount + ghUpdates.Count} 个 Mod");
        }
        else
        {
            var first = _onlineCatalog.FirstOrDefault(m => m.ModId == updatable[0].NexusModId!.Value);
            if (first != null)
            {
                ShowToast($"先打开第一个可更新的 Mod「{first.Name}」下载后自动更新");
                await StartInstallOrUpdateModAsync(first);
            }
        }
    }

    private void DetectAndRecordLocalBepInExVersion()
    {
        var detected = BepInExDownloaderService.DetectInstalledBepInExVersion(_settings.GameDirectory);
        if (!string.IsNullOrWhiteSpace(detected) &&
            !string.Equals(_settings.InstalledBepInExVersion, detected, StringComparison.OrdinalIgnoreCase))
        {
            _settings.InstalledBepInExVersion = detected;
            _settingsService.Save(_settings);
        }
    }

    private void ConfigureAutoCheckTimer()
    {
        _autoCheckTimer.Stop();
        if (_settings.AutoCheckIntervalMinutes > 0)
        {
            _autoCheckTimer.Interval = TimeSpan.FromMinutes(_settings.AutoCheckIntervalMinutes);
            _autoCheckTimer.Start();
        }
    }

    private void SelectAutoCheckIntervalCombo(int minutes)
    {
        foreach (ComboBoxItem item in AutoCheckIntervalCombo.Items)
        {
            if (int.TryParse(item.Tag?.ToString(), out int m) && m == minutes)
            {
                AutoCheckIntervalCombo.SelectedItem = item;
                return;
            }
        }
        AutoCheckIntervalCombo.SelectedIndex = 2; // default 30 min
    }

    private async Task RunFullUpdateCheckAsync(bool isScheduled, bool silent)
    {
        DetectAndRecordLocalBepInExVersion();
        await RefreshOnlineCatalogAsync(silent: silent);
        await RefreshGitHubCatalogAsync(forceRefresh: !isScheduled && !silent);
        await CheckLatestBepInExAsync();

        // Auto-link manually dropped DLLs to Nexus catalog
        int linkedNow = 0;
        if (_settings.AutoLinkManualPlugins && _onlineCatalog.Count > 0)
        {
            linkedNow = ModAutoMatcherService.AutoLinkUnmatchedPlugins(_settings.GameDirectory, _settings, _onlineCatalog);
            if (linkedNow > 0)
            {
                _settingsService.Save(_settings);
            }
        }

        RefreshInstalledView();
        RenderOnlineList();
        UpdateBepInExOnlineCard();

        int modUpdates = _installedCards.Count(c => c.HasUpdate);
        bool bepUpdate = !string.IsNullOrWhiteSpace(_settings.InstalledBepInExVersion) &&
                         _latestBepInEx != null &&
                         BepInExDownloaderService.IsNewerBuild(_settings.InstalledBepInExVersion, _latestBepInEx.VersionLabel);

        if (linkedNow > 0)
        {
            ShowToast($"已自动关联 {linkedNow} 个手动放入的 Mod 到 Nexus Mods");
        }
        else if (isScheduled && (modUpdates > 0 || bepUpdate))
        {
            var parts = new List<string>();
            if (modUpdates > 0) parts.Add($"{modUpdates} 个 Mod");
            if (bepUpdate) parts.Add($"BepInEx 6 ({_latestBepInEx!.VersionLabel})");
            ShowToast($"定时检查发现 {string.Join(" 和 ", parts)} 有新版本可用", isWarning: true);
        }
        else if (!silent)
        {
            if (modUpdates == 0 && !bepUpdate)
                ShowToast("全部 Mod 与 BepInEx 6 均已是最新版本");
            else
                ShowToast($"发现 {modUpdates} 个 Mod{(bepUpdate ? " 及 BepInEx 6" : "")} 有新版本可用", isWarning: true);
        }
    }

    // ==================== ONLINE STORE & DOWNLOADS ====================

    private async void RefreshOnline_Click(object sender, RoutedEventArgs e)
    {
        await RunFullUpdateCheckAsync(isScheduled: false, silent: false);
        await CheckLatestBepInExAsync();
    }

    private async Task RefreshOnlineCatalogAsync(bool silent)
    {
        try
        {
            OnlineStatusText.Text = LocalizationService.T("正在从 Nexus Mods 与 GitHub 获取《失落城堡2》模组列表…", "Fetching Lost Castle 2 mods from Nexus & GitHub...");
            var mods = await NexusModsService.FetchCatalogAsync();
            _onlineCatalog = mods;
            ApplyLinkedNexusCoversToGitHub();
            OnlineBadgeText.Text = (_onlineCatalog.Count + _gitHubCatalog.Count).ToString();
            RefreshInstalledView();
            RenderOnlineList();
            if (!LocalizationService.IsEnglish)
            {
                _ = TranslateMissingCatalogSummariesAsync(mods);
            }
            if (!silent) SetStatus(LocalizationService.T($"已刷新在线商店：Nexus {mods.Count} 个 + GitHub {_gitHubCatalog.Count} 个", $"Online refreshed: Nexus {mods.Count} + GitHub {_gitHubCatalog.Count}"));
        }
        catch (Exception ex)
        {
            OnlineStatusText.Text = LocalizationService.T($"加载在线列表失败：{ex.Message}", $"Failed to load catalog: {ex.Message}");
            if (!silent) ShowError(LocalizationService.T("在线商店加载失败", "Failed to Load Online Store"), ex);
        }
    }

    private void ApplyLinkedNexusCoversToGitHub()
    {
        if (_onlineCatalog.Count == 0 || _gitHubCatalog.Count == 0) return;
        var nexusMap = _onlineCatalog.ToDictionary(m => m.ModId);
        foreach (var gh in _gitHubCatalog)
        {
            if (!string.IsNullOrWhiteSpace(gh.PictureUrl)) continue;
            var curated = GitHubModService.CurrentCuratedRepos.FirstOrDefault(b =>
                string.Equals(b.RepoSlug, gh.GitHubRepo, StringComparison.OrdinalIgnoreCase));
            if (curated?.LinkedNexusModId is int linkedId &&
                nexusMap.TryGetValue(linkedId, out var nx) &&
                !string.IsNullOrWhiteSpace(nx.PictureUrl))
            {
                gh.PictureUrl = nx.PictureUrl;
            }
        }
    }

    private async Task RefreshGitHubCatalogAsync(bool forceRefresh)
    {
        if (!forceRefresh && _gitHubCatalog.Count > 0 &&
            (DateTime.UtcNow - _lastGitHubCatalogFetchUtc).TotalMinutes < 10)
        {
            return;
        }

        try
        {
            var extraRepos = _settings.CustomGitHubRepos
                .Concat(_settings.InstalledMods
                    .Where(r => !string.IsNullOrWhiteSpace(r.GitHubRepo))
                    .Select(r => r.GitHubRepo))
                .ToList();

            var ghItems = await GitHubModService.FetchCatalogAsync(extraRepos, _paths.RegistryCachePath, _ipcCts.Token);
            _gitHubCatalog = ghItems;
            ApplyLinkedNexusCoversToGitHub();
            _lastGitHubCatalogFetchUtc = DateTime.UtcNow;

            foreach (var item in ghItems)
            {
                if (!string.IsNullOrWhiteSpace(item.Version) || !string.IsNullOrWhiteSpace(item.DirectDownloadUrl))
                {
                    _gitHubLatestCache[item.GitHubRepo] = new GitHubReleaseInfo
                    {
                        RepoSlug = item.GitHubRepo,
                        TagName = item.Version,
                        ReleaseName = item.Name,
                        Summary = item.Summary,
                        HtmlUrl = item.ReleaseHtmlUrl,
                        PublishedAt = item.UpdatedAt,
                        AssetName = item.DirectAssetName,
                        AssetDownloadUrl = item.DirectDownloadUrl,
                        Author = item.Author,
                        AvatarUrl = item.PictureUrl,
                        TotalDownloads = item.Downloads
                    };
                }
            }

            OnlineBadgeText.Text = (_onlineCatalog.Count + _gitHubCatalog.Count).ToString();
            RefreshInstalledView();
            RenderOnlineList();
        }
        catch
        {
            // Keep existing list cleanly if GitHub fails
        }
    }

    private void OnlineCategory_Changed(object sender, RoutedEventArgs e)
    {
        if (OnlineListControl == null) return;
        if (CatHudBtn?.IsChecked == true) _activeOnlineCategory = OnlineModCategory.HudUi;
        else if (CatGameplayBtn?.IsChecked == true) _activeOnlineCategory = OnlineModCategory.Gameplay;
        else if (CatCoopSafeBtn?.IsChecked == true) _activeOnlineCategory = OnlineModCategory.CoopSafe;
        else if (CatToolBtn?.IsChecked == true) _activeOnlineCategory = OnlineModCategory.ToolLib;
        else if (CatVisualBtn?.IsChecked == true) _activeOnlineCategory = OnlineModCategory.Visual;
        else _activeOnlineCategory = OnlineModCategory.All;
        RenderOnlineList();
    }

    private void OnlineSortDir_Click(object sender, RoutedEventArgs e)
    {
        _onlineSortAscending = !_onlineSortAscending;
        OnlineSortDirBtn.Content = _onlineSortAscending ? "↑" : "↓";
        RenderOnlineList();
    }

    private void OnlineFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (OnlineListControl == null) return;
        RenderOnlineList();
    }

    private async Task TranslateMissingCatalogSummariesAsync(List<OnlineModInfo> mods)
    {
        bool anyUpdated = false;
        foreach (var mod in mods)
        {
            if (_ipcCts.IsCancellationRequested) break;
            if (!_translationService.NeedsRemoteTranslation(mod.ModId, mod.Summary)) continue;
            var res = await _translationService.TranslateAndCacheAsync(mod.ModId, mod.Summary, _ipcCts.Token);
            if (!string.IsNullOrWhiteSpace(res))
            {
                anyUpdated = true;
            }
        }

        if (anyUpdated)
        {
            Dispatcher.Invoke(() =>
            {
                RenderOnlineList();
                RefreshInstalledView();
            });
        }
    }

    private void RenderOnlineList()
    {
        var keyword = OnlineSearchBox.Text.Trim();
        var sortIdx = OnlineSortCombo.SelectedIndex;
        var sourceIdx = OnlineSourceCombo?.SelectedIndex ?? 0;
        bool hideForeign = HideForeignLangCheck?.IsChecked == true;
        bool hideStale = HideStaleModsCheck?.IsChecked == true;

        IEnumerable<OnlineModInfo> query = sourceIdx switch
        {
            1 => _onlineCatalog,
            2 => _gitHubCatalog,
            _ => _onlineCatalog.Concat(_gitHubCatalog)
        };

        if (hideForeign && string.IsNullOrEmpty(keyword))
        {
            query = query.Where(m => !ModCatalogService.IsForeignLanguagePack(m));
        }
        if (hideStale && string.IsNullOrEmpty(keyword))
        {
            query = query.Where(m => m.UpdatedAt == default || (DateTime.Now - m.UpdatedAt).TotalDays <= 90);
        }
        if (_activeOnlineCategory != OnlineModCategory.All)
        {
            query = query.Where(m => ModCatalogService.MatchesCategory(m, _activeOnlineCategory));
        }

        if (!string.IsNullOrEmpty(keyword))
        {
            query = query.Where(m =>
                m.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                m.Summary.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                m.Author.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                (m.IsGitHub && m.GitHubRepo.Contains(keyword, StringComparison.OrdinalIgnoreCase)) ||
                (!m.IsGitHub && _translationService.GetDisplaySummary(m.ModId, m.Summary, true).Contains(keyword, StringComparison.OrdinalIgnoreCase)));
        }

        Func<OnlineModInfo, object> keySelector = sortIdx switch
        {
            0 => m => ModCatalogService.ComputeTrendingScore(m),
            1 => m => m.UpdatedAt,
            2 => m => m.Downloads,
            3 => m => m.Endorsements,
            _ => m => m.Name
        };

        bool useNameCompare = sortIdx == 4;
        IOrderedEnumerable<OnlineModInfo> ordered;
        if (string.IsNullOrEmpty(keyword))
        {
            ordered = useNameCompare
                ? (_onlineSortAscending ? query.OrderByDescending(m => m.Name, StringComparer.OrdinalIgnoreCase) : query.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase))
                : (_onlineSortAscending ? query.OrderBy(keySelector) : query.OrderByDescending(keySelector));
        }
        else
        {
            var baseOrd = query.OrderByDescending(m => m.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase));
            ordered = useNameCompare
                ? (_onlineSortAscending ? baseOrd.ThenByDescending(m => m.Name, StringComparer.OrdinalIgnoreCase) : baseOrd.ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase))
                : (_onlineSortAscending ? baseOrd.ThenBy(keySelector) : baseOrd.ThenByDescending(keySelector));
        }

        var trackedByModId = _settings.InstalledMods
            .Where(r => r.NexusModId.HasValue)
            .GroupBy(r => r.NexusModId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var trackedByGitHub = _settings.InstalledMods
            .Where(r => !string.IsNullOrWhiteSpace(r.GitHubRepo))
            .GroupBy(r => r.GitHubRepo, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var orderedList = ordered.ToList();
        int maxCatalogDownloads = orderedList.Count > 0
            ? Math.Max(1, _onlineCatalog.Concat(_gitHubCatalog).Select(m => m.Downloads).DefaultIfEmpty(1).Max())
            : 1;

        var cards = orderedList.Select(m =>
        {
            string actionText = m.IsGitHub ? "直链安装" : "安装";
            bool actionEnabled = true;

            InstalledModRecord? installed = null;
            if (m.IsGitHub)
            {
                trackedByGitHub.TryGetValue(m.GitHubRepo, out installed);
            }
            else
            {
                trackedByModId.TryGetValue(m.ModId, out installed);
            }

            if (installed != null)
            {
                if (!string.IsNullOrWhiteSpace(m.Version) && NexusModsService.IsNewerVersion(installed.Version, m.Version))
                {
                    actionText = m.Version.StartsWith('v') ? $"更新到 {m.Version}" : $"更新到 v{m.Version}";
                }
                else
                {
                    actionText = "已安装 ✓";
                    actionEnabled = false;
                }
            }

            string cardId = m.IsGitHub ? "gh:" + m.GitHubRepo : "nx:" + m.ModId;
            string dispSummary = m.IsGitHub
                ? m.Summary
                : _translationService.GetDisplaySummary(m.ModId, m.Summary, _settings.TranslateDescriptions);

            return new OnlineCardItem
            {
                CardId = cardId,
                ModId = m.ModId,
                Info = m,
                MaxCatalogDownloads = maxCatalogDownloads,
                DisplaySummary = dispSummary,
                ActionText = actionText,
                ActionEnabled = actionEnabled,
                ThumbnailSource = TryGetCachedThumb(cardId)
            };
        }).ToList();

        int totalAll = _onlineCatalog.Count + _gitHubCatalog.Count;
        if (totalAll > 0)
        {
            OnlineStatusText.Text = string.IsNullOrEmpty(keyword)
                ? $"已同步在线商店：Nexus {_onlineCatalog.Count} 个 + GitHub {_gitHubCatalog.Count} 个（GitHub 卡片支持免登录一键直下）"
                : $"搜索「{keyword}」：找到 {cards.Count} / {totalAll} 个结果（名称匹配优先）";
        }

        _renderedOnlineCards = cards;
        OnlineListControl.ItemsSource = cards;
        _ = LoadThumbnailsForOnlineAsync(cards);
    }

    private async Task CheckLatestBepInExAsync()
    {
        try
        {
            _latestBepInEx = await BepInExDownloaderService.FetchLatestReleaseAsync();
            UpdateBepInExOnlineCard();
        }
        catch
        {
            BepInExCardDesc.Text = "暂时无法连接 builds.bepinex.dev，你也可以在“设置”页手动导入 .zip。";
        }
    }

    private void UpdateBepInExOnlineCard()
    {
        var status = GameLocator.InspectGameDirectory(_settings.GameDirectory);
        var localVer = BepInExDownloaderService.DetectInstalledBepInExVersion(_settings.GameDirectory) ?? _settings.InstalledBepInExVersion;
        var latestVer = _latestBepInEx?.VersionLabel ?? "最新构建";
        bool hasUpdate = status.IsBepInExInstalled &&
                         !string.IsNullOrWhiteSpace(localVer) &&
                         _latestBepInEx != null &&
                         BepInExDownloaderService.IsNewerBuild(localVer, _latestBepInEx.VersionLabel);

        if (status.IsBepInExInstalled)
        {
            if (hasUpdate)
            {
                BepInExVersionBadge.Visibility = Visibility.Visible;
                BepInExVersionBadge.Background = new SolidColorBrush(Color.FromRgb(0x4A, 0x39, 0x12));
                BepInExVersionBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD8, 0x7A));
                BepInExVersionBadgeText.Text = $"可更新：{localVer} → {latestVer}";
                BepInExCardDesc.Text = $"检测到官方新构建 {latestVer}（当前已装 {localVer}），点击右侧一键更新。";
                BepInExInstallBtn.Content = "一键更新框架";

                if (!_bepUpdateBannerDismissed)
                {
                    BepInExUpdateBannerText.Text = $"BepInEx 6 框架有新版本可用：{localVer} → {latestVer}";
                    BepInExUpdateBanner.Visibility = Visibility.Visible;
                }
            }
            else
            {
                BepInExVersionBadge.Visibility = !string.IsNullOrWhiteSpace(localVer) ? Visibility.Visible : Visibility.Collapsed;
                BepInExVersionBadge.Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x35, 0x29));
                BepInExVersionBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(0x6E, 0xE7, 0xA8));
                BepInExVersionBadgeText.Text = $"已装 {localVer}";
                BepInExCardDesc.Text = $"✅ 已安装最新 BepInEx 6{(string.IsNullOrWhiteSpace(localVer) ? "" : $"（{localVer}）")}  ·  官方最新：{latestVer}";
                BepInExInstallBtn.Content = "重新下载 / 更新框架";
                BepInExUpdateBanner.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            BepInExVersionBadge.Visibility = Visibility.Collapsed;
            BepInExUpdateBanner.Visibility = Visibility.Collapsed;
            BepInExCardDesc.Text = $"尚未安装！官方最新：{latestVer}（来自 builds.bepinex.dev，点击即可自动下载并解压到游戏目录）";
            BepInExInstallBtn.Content = "一键下载并安装";
        }
    }

    private async void InstallLatestBepInEx_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            BepInExInstallBtn.IsEnabled = false;
            var release = _latestBepInEx ?? await BepInExDownloaderService.FetchLatestReleaseAsync();
            if (release == null)
            {
                ShowToast("未能解析到 BepInEx-Unity.IL2CPP-win-x64 下载链接", isWarning: true);
                return;
            }

            ShowProgress($"正在下载 {release.FileName} …", 0);
            var progress = new Progress<double>(pct => ShowProgress($"正在下载 {release.FileName} ({pct:F0}%) …", pct));
            await BepInExDownloaderService.DownloadAndInstallAsync(release, _settings.GameDirectory, progress);
            HideProgress();

            _settings.InstalledBepInExVersion = release.VersionLabel;
            _settingsService.Save(_settings);
            _bepUpdateBannerDismissed = true;
            BepInExUpdateBanner.Visibility = Visibility.Collapsed;

            RefreshStatusBadges();
            RefreshInstalledView();
            SetStatus($"已成功安装 BepInEx 6 ({release.VersionLabel})");
            ShowToast($"BepInEx 6 ({release.VersionLabel}) 已安装到游戏目录");
        }
        catch (Exception ex)
        {
            HideProgress();
            ShowError("下载安装 BepInEx 6 失败", ex);
        }
        finally
        {
            BepInExInstallBtn.IsEnabled = true;
        }
    }

    private void OnlineOpenPage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string cardId) return;
        var card = _renderedOnlineCards.FirstOrDefault(c => string.Equals(c.CardId, cardId, StringComparison.OrdinalIgnoreCase));
        if (card == null) return;

        if (card.Info.IsGitHub)
        {
            var url = string.IsNullOrWhiteSpace(card.Info.ReleaseHtmlUrl)
                ? GitHubModService.GetRepoUrl(card.Info.GitHubRepo)
                : card.Info.ReleaseHtmlUrl;
            OpenUrl(url);
        }
        else
        {
            OpenUrl(NexusModsService.GetModPageUrl(card.ModId));
        }
    }

    private async void OnlineInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_isOpeningInstallDialog) return;
        if (sender is not Button btn || btn.Tag is not string cardId) return;
        var card = _renderedOnlineCards.FirstOrDefault(c => string.Equals(c.CardId, cardId, StringComparison.OrdinalIgnoreCase));
        if (card == null) return;

        var originalContent = btn.Content;
        _isOpeningInstallDialog = true;
        btn.IsEnabled = false;
        btn.Content = "加载中…";
        try
        {
            if (card.Info.IsGitHub)
            {
                await InstallOrUpdateGitHubModAsync(card.Info.GitHubRepo, card.Info);
            }
            else
            {
                await StartInstallOrUpdateModAsync(card.Info);
            }
        }
        finally
        {
            btn.Content = originalContent;
            btn.IsEnabled = true;
            _isOpeningInstallDialog = false;
        }
    }

    private async Task StartInstallOrUpdateModAsync(OnlineModInfo info)
    {
        try
        {
            SetStatus($"正在获取「{info.Name}」最新文件信息…");
            var files = await NexusModsService.FetchModFilesAsync(info.ModId);
            var mainFile = NexusModsService.SelectLatestMainFile(files);
            var pending = new PendingNexusInstall
            {
                ModId = info.ModId,
                FileId = mainFile?.FileId,
                Name = info.Name,
                Version = !string.IsNullOrWhiteSpace(mainFile?.Version) ? mainFile.Version : info.Version,
                Author = info.Author,
                Summary = info.Summary,
                PictureUrl = info.PictureUrl,
                NexusUpdatedAt = info.UpdatedAt == default ? null : info.UpdatedAt,
                RequestedAt = DateTime.UtcNow
            };

            var targetVer = !string.IsNullOrWhiteSpace(mainFile?.Version) ? mainFile.Version : info.Version;
            var cachedPkg = _settings.EnableModCache
                ? ModCacheService.TryFindCachedPackage(_paths.ModCacheDir, info.ModId, null, targetVer)
                : null;
            if (!string.IsNullOrEmpty(cachedPkg))
            {
                var outcome = PluginManagerService.ImportPackageWithTracking(cachedPkg, _settings.GameDirectory, _settings, pending);
                FinalizeImport(outcome);
                ShowToast(LocalizationService.T($"已从本地缓存秒装：{pending.Name} v{pending.Version}", $"Installed from cache: {pending.Name} v{pending.Version}"));
                return;
            }

            // Premium API Key -> Direct in-app download & install
            if (_settings.NexusAccountIsPremium && !string.IsNullOrWhiteSpace(_settings.NexusApiKey) && mainFile != null)
            {
                var directUrl = await NexusModsService.GetDownloadLinkAsync(_settings.NexusApiKey, info.ModId, mainFile.FileId);
                await DownloadAndInstallFromUrlAsync(directUrl, $"{info.Name}-{pending.Version}.zip", pending);
                return;
            }

            // Built-in WebView2 login & download window (hides immediately when download starts!)
            if (_settings.UseBuiltInBrowser)
            {
                var webUrl = NexusModsService.GetFileDownloadPageUrl(info.ModId, mainFile?.FileId, useNmm: false);
                var downloadId = Guid.NewGuid().ToString("N");

                if (_visibleWebDialog != null)
                {
                    try { _visibleWebDialog.Close(); } catch { }
                    _visibleWebDialog = null;
                }

                var dlg = new NexusWebDialog(
                    webUrl,
                    $"安装 / 更新：{info.Name} v{pending.Version}",
                    "如未登录请先登录 Nexus（自动记住）；点击「Slow Download」开始下载后此窗口会自动隐藏，仅在主界面显示进度并自动安装。",
                    _paths.WebView2DataDir,
                    autoCloseOnDownloadComplete: true,
                    hideOnDownloadStart: true)
                { Owner = this };

                _visibleWebDialog = dlg;

                dlg.DownloadStartedAndHidden += () =>
                {
                    if (_visibleWebDialog == dlg) _visibleWebDialog = null;
                    SetStatus($"已转入后台下载「{info.Name}」，可继续操作主界面");
                };

                dlg.DownloadProgressChanged += (text, pct) =>
                {
                    _activeBgDownloads[downloadId] = (text, pct);
                    UpdateBgDownloadProgressUi();
                };

                dlg.DownloadCompleted += downloadedPath =>
                {
                    _activeBgDownloads.Remove(downloadId);
                    UpdateBgDownloadProgressUi();
                    try
                    {
                        if (File.Exists(downloadedPath))
                        {
                            var outcome = PluginManagerService.ImportPackageWithTracking(downloadedPath, _settings.GameDirectory, _settings, pending);
                            FinalizeImport(outcome);
                            SetStatus($"✅ {outcome.Message}");
                        }
                    }
                    catch (Exception ex)
                    {
                        ShowError($"安装「{info.Name}」失败", ex);
                    }
                    finally
                    {
                        try
                        {
                            var parent = Path.GetDirectoryName(downloadedPath);
                            if (!string.IsNullOrEmpty(parent) && parent.Contains("LC2MM_wv2_", StringComparison.OrdinalIgnoreCase) && Directory.Exists(parent))
                                Directory.Delete(parent, true);
                        }
                        catch { }
                    }
                };

                dlg.DownloadFailed += reason =>
                {
                    _activeBgDownloads.Remove(downloadId);
                    UpdateBgDownloadProgressUi();
                    SetStatus($"⚠ 「{info.Name}」{reason}");
                    ShowToast($"「{info.Name}」{reason}", isWarning: true);
                };

                dlg.ExternalFallbackRequested += () =>
                {
                    if (_visibleWebDialog == dlg) _visibleWebDialog = null;
                    SetPendingInstall(pending);
                    bool useNmmFallback = !string.IsNullOrWhiteSpace(_settings.NexusApiKey) && NxmProtocolService.IsRegistered(Environment.ProcessPath);
                    var fallbackUrl = NexusModsService.GetFileDownloadPageUrl(info.ModId, mainFile?.FileId, useNmmFallback);
                    OpenUrl(fallbackUrl);
                    SetStatus($"已改用外部浏览器打开「{info.Name}」下载页，点击下载后本软件会自动接管安装");
                };

                dlg.Closed += (_, _) =>
                {
                    if (_visibleWebDialog == dlg) _visibleWebDialog = null;
                };

                dlg.Show();
                return;
            }

            // Fallback / external browser flow -> set pending + open exact file page
            SetPendingInstall(pending);
            bool useNmm = !string.IsNullOrWhiteSpace(_settings.NexusApiKey) && NxmProtocolService.IsRegistered(Environment.ProcessPath);
            var url = NexusModsService.GetFileDownloadPageUrl(info.ModId, mainFile?.FileId, useNmm);
            OpenUrl(url);
            SetStatus($"已打开「{info.Name}」下载页，点击下载后本软件会自动接管安装");
        }
        catch (Exception ex)
        {
            HideProgress();
            ShowError($"安装「{info.Name}」失败", ex);
        }
    }

    private async Task HandleIncomingUriAsync(string rawUri)
    {
        if (string.IsNullOrWhiteSpace(rawUri)) return;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();

        if (rawUri.StartsWith("lc2mm://", StringComparison.OrdinalIgnoreCase))
        {
            await HandleLc2UriAsync(rawUri);
        }
        else if (rawUri.StartsWith("nxm://", StringComparison.OrdinalIgnoreCase))
        {
            await HandleNxmUrlAsync(rawUri);
        }
    }

    private async Task HandleLc2UriAsync(string rawUrl)
    {
        var action = Lc2ProtocolService.ParseUrl(rawUrl);
        if (action == null)
        {
            ShowToast(LocalizationService.T("无法识别的 lc2mm:// 链接", "Unrecognized lc2mm:// link"), isWarning: true);
            return;
        }

        switch (action.Kind)
        {
            case Lc2UriActionKind.Open:
                ShowToast(LocalizationService.T("LC2 Mod Manager 已就绪", "LC2 Mod Manager is ready"));
                break;

            case Lc2UriActionKind.InstallGitHub when !string.IsNullOrWhiteSpace(action.GitHubRepo):
                if (MessageBox.Show(
                        LocalizationService.T(
                            $"收到外部一键安装链接：\n\n确定从 GitHub 安装「{action.GitHubRepo}」最新版本吗？",
                            $"External install link received:\n\nInstall the latest release from GitHub repository '{action.GitHubRepo}'?"),
                        LocalizationService.T("一键安装 GitHub Mod", "One-Click GitHub Install"),
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    await InstallOrUpdateGitHubModAsync(action.GitHubRepo);
                }
                break;

            case Lc2UriActionKind.InstallNexus when action.NexusModId.HasValue:
            {
                NavOnline.IsChecked = true;
                if (_onlineCatalog.Count == 0)
                {
                    try
                    {
                        SetStatus(LocalizationService.T("正在拉取在线商店列表…", "Fetching online store catalog..."));
                        _onlineCatalog = await NexusModsService.FetchCatalogAsync();
                        OnlineBadgeText.Text = (_onlineCatalog.Count + _gitHubCatalog.Count).ToString();
                        RenderOnlineList();
                    }
                    catch { }
                }

                var found = _onlineCatalog.FirstOrDefault(m => m.ModId == action.NexusModId.Value);
                if (found != null)
                {
                    var card = _renderedOnlineCards.FirstOrDefault(c => c.CardId == "nx:" + found.ModId);
                    if (card != null)
                    {
                        OpenDetailDrawerForOnline(card);
                    }
                    else
                    {
                        _detailOnlineMod = found;
                        _detailInstalledMod = null;
                        _detailData = null;
                        EnsureDetailDrawerVisible();
                        PopulateDetailDrawerHeader();
                        _ = LoadDetailDrawerRemoteAsync(found.ModId, null, found.Summary);
                    }
                    ShowToast(LocalizationService.T($"已定位 Nexus #{found.ModId}：{found.Name}", $"Opened Nexus #{found.ModId}: {found.Name}"));
                }
                else if (MessageBox.Show(
                             LocalizationService.T(
                                 $"在线列表暂未收录 Nexus Mod #{action.NexusModId.Value}，是否在浏览器中打开页面？",
                                 $"Nexus Mod #{action.NexusModId.Value} was not found in the catalog. Open its web page?"),
                             "lc2mm://",
                             MessageBoxButton.YesNo,
                             MessageBoxImage.Information) == MessageBoxResult.Yes)
                {
                    OpenUrl(NexusModsService.GetModPageUrl(action.NexusModId.Value));
                }
                break;
            }

            case Lc2UriActionKind.ImportPreset when !string.IsNullOrWhiteSpace(action.ShareCode):
                try
                {
                    var payload = PresetShareService.ParseExportOrShareCode(action.ShareCode);
                    if (MessageBox.Show(
                            LocalizationService.T(
                                $"收到外部一键方案链接：\n\n方案名称：{payload.PresetName}\n包含 Mod 数：{payload.Mods.Count}\n\n确定导入并切换至该方案吗？",
                                $"External profile link received:\n\nName: {payload.PresetName}\nMods: {payload.Mods.Count}\n\nImport and switch to this profile?"),
                            LocalizationService.T("导入方案", "Import Profile"),
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Question) == MessageBoxResult.Yes)
                    {
                        await ApplyImportedPresetPayloadAsync(payload);
                    }
                }
                catch (Exception ex)
                {
                    ShowError(LocalizationService.T("解析方案链接失败", "Failed to parse preset link"), ex);
                }
                break;
        }
    }

    private async Task HandleNxmUrlAsync(string nxmUrl)
    {
        var link = NxmProtocolService.ParseNxmUrl(nxmUrl);
        if (link == null) return;
        if (!link.GameDomain.Equals(NexusModsService.GameDomain, StringComparison.OrdinalIgnoreCase))
        {
            SetStatus($"忽略非失落城堡2的 nxm:// 链接 ({link.GameDomain})");
            return;
        }

        if (string.IsNullOrWhiteSpace(_settings.NexusApiKey))
        {
            MessageBox.Show("收到 Nexus Mods 的 nxm:// 下载请求，但尚未在「设置」页填入 Nexus Personal API Key。\n请先填入并验证 API Key，或直接用浏览器下载（本软件会自动监听下载文件夹）。", "需要 API Key", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            var info = _onlineCatalog.FirstOrDefault(m => m.ModId == link.ModId);
            var pending = new PendingNexusInstall
            {
                ModId = link.ModId,
                FileId = link.FileId,
                Name = info?.Name ?? $"NexusMod #{link.ModId}",
                Version = info?.Version ?? "1.0.0",
                Author = info?.Author ?? string.Empty,
                Summary = info?.Summary ?? string.Empty,
                PictureUrl = info?.PictureUrl ?? string.Empty,
                RequestedAt = DateTime.UtcNow
            };

            SetStatus($"正在通过 nxm:// 获取「{pending.Name}」下载直链…");
            var url = await NexusModsService.GetDownloadLinkAsync(_settings.NexusApiKey, link.ModId, link.FileId, link.Key, link.Expires);
            await DownloadAndInstallFromUrlAsync(url, $"{pending.Name}-{link.FileId}.zip", pending);
        }
        catch (Exception ex)
        {
            HideProgress();
            ShowError("处理 nxm:// 下载失败", ex);
        }
    }

    private async Task DownloadAndInstallFromUrlAsync(string url, string fileName, PendingNexusInstall pending)
    {
        var safeName = string.Join("_", fileName.Split(Path.GetInvalidFileNameChars()));
        var tempPath = Path.Combine(Path.GetTempPath(), $"LC2MM_dl_{Guid.NewGuid():N}_{safeName}");
        try
        {
            ShowProgress($"正在下载 {pending.Name} v{pending.Version} …", 0);
            var progress = new Progress<double>(pct => ShowProgress($"正在下载 {pending.Name} v{pending.Version} ({pct:F0}%) …", pct));
            await NexusModsService.DownloadFileAsync(url, tempPath, progress);
            HideProgress();

            if (_settings.EnableModCache)
            {
                ModCacheService.StorePackage(tempPath, _paths.ModCacheDir, pending.ModId, pending.GitHubRepo, pending.Version);
                RefreshModCacheStats();
            }
            var outcome = PluginManagerService.ImportPackageWithTracking(tempPath, _settings.GameDirectory, _settings, pending);
            FinalizeImport(outcome);
            ClearPendingInstall();
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
        }
    }

    private void OnDownloadedFileCompleted(string fullPath)
    {
        Dispatcher.Invoke(() =>
        {
            try
            {
                var fileName = Path.GetFileName(fullPath);
                var extractedModId = NexusModsService.TryExtractModIdFromNexusFilename(fileName);
                PendingNexusInstall? matchedMeta = null;

                // Policy 1: Active pending request within 10 minutes
                if (_pendingInstall != null && (DateTime.UtcNow - _pendingInstall.RequestedAt).TotalMinutes <= 10)
                {
                    if (extractedModId == null || extractedModId == _pendingInstall.ModId)
                    {
                        matchedMeta = _pendingInstall;
                    }
                }

                // Policy 2: Filename matches -<ModId>- of a known Lost Castle 2 online mod
                if (matchedMeta == null && extractedModId.HasValue)
                {
                    var cat = _onlineCatalog.FirstOrDefault(m => m.ModId == extractedModId.Value);
                    if (cat != null)
                    {
                        matchedMeta = new PendingNexusInstall
                        {
                            ModId = cat.ModId,
                            Name = cat.Name,
                            Version = cat.Version,
                            Author = cat.Author,
                            Summary = cat.Summary,
                            PictureUrl = cat.PictureUrl,
                            NexusUpdatedAt = cat.UpdatedAt == default ? null : cat.UpdatedAt
                        };
                    }
                }

                if (matchedMeta == null) return;

                if (_settings.EnableModCache)
                {
                    ModCacheService.StorePackage(fullPath, _paths.ModCacheDir, matchedMeta.ModId, matchedMeta.GitHubRepo, matchedMeta.Version);
                    RefreshModCacheStats();
                }
                var outcome = PluginManagerService.ImportPackageWithTracking(fullPath, _settings.GameDirectory, _settings, matchedMeta);
                ClearPendingInstall();
                FinalizeImport(outcome);
                SetStatus($"已自动导入下载文件：{outcome.Message}");
            }
            catch (Exception ex)
            {
                ShowError("自动导入下载文件失败", ex);
            }
        });
    }

    private void SetPendingInstall(PendingNexusInstall pending)
    {
        _pendingInstall = pending;
        var msg = $"正在等待浏览器下载「{pending.Name} v{pending.Version}」完成后自动安装/更新…（监听目录：{_settings.DownloadsFolderPath}）";
        PendingDownloadText.Text = msg;
        OnlinePendingText.Text = msg;
        PendingDownloadBanner.Visibility = Visibility.Visible;
        OnlinePendingBanner.Visibility = Visibility.Visible;
    }

    private void ClearPendingInstall()
    {
        _pendingInstall = null;
        PendingDownloadBanner.Visibility = Visibility.Collapsed;
        OnlinePendingBanner.Visibility = Visibility.Collapsed;
    }

    private void CancelPendingDownload_Click(object sender, RoutedEventArgs e) => ClearPendingInstall();

    private void ShowProgress(string text, double percent)
    {
        DownloadProgressText.Text = text;
        DownloadProgressBar.Value = percent;
        DownloadProgressBanner.Visibility = Visibility.Visible;
        OnlineProgressText.Text = text;
        OnlineProgressBar.Value = percent;
        OnlineProgressBanner.Visibility = Visibility.Visible;
    }

    private void HideProgress()
    {
        if (_activeBgDownloads.Count > 0)
        {
            UpdateBgDownloadProgressUi();
            return;
        }
        DownloadProgressBanner.Visibility = Visibility.Collapsed;
        OnlineProgressBanner.Visibility = Visibility.Collapsed;
    }

    private void UpdateBgDownloadProgressUi()
    {
        if (_activeBgDownloads.Count == 0)
        {
            DownloadProgressBanner.Visibility = Visibility.Collapsed;
            OnlineProgressBanner.Visibility = Visibility.Collapsed;
            return;
        }

        var latest = _activeBgDownloads.Values.Last();
        var text = _activeBgDownloads.Count == 1
            ? latest.Text
            : $"正在后台下载（共 {_activeBgDownloads.Count} 项）：{latest.Text}";
        var avgPct = _activeBgDownloads.Values.Average(v => v.Percent);

        DownloadProgressText.Text = text;
        DownloadProgressBar.Value = avgPct;
        DownloadProgressBanner.Visibility = Visibility.Visible;
        OnlineProgressText.Text = text;
        OnlineProgressBar.Value = avgPct;
        OnlineProgressBanner.Visibility = Visibility.Visible;
    }

    private async Task LoadThumbnailsForInstalledAsync(List<InstalledCardItem> cards)
    {
        _installedThumbCts?.Cancel();
        var cts = new CancellationTokenSource();
        _installedThumbCts = cts;
        var ct = cts.Token;

        foreach (var card in cards)
        {
            if (ct.IsCancellationRequested) return;
            if (card.ThumbnailSource != null || card.TrackedRecord == null) continue;

            string? cacheKey = card.NexusModId is int modId
                ? $"nx:{modId}"
                : (!string.IsNullOrWhiteSpace(card.GitHubRepo) ? $"gh:{card.GitHubRepo}" : null);
            if (string.IsNullOrEmpty(cacheKey)) continue;

            if (_thumbMemoryCache.TryGetValue(cacheKey, out var memImg))
            {
                card.ThumbnailSource = memImg;
                continue;
            }

            string? path = card.NexusModId is int nxId
                ? await NexusModsService.GetOrDownloadThumbnailAsync(card.TrackedRecord.PictureUrl, nxId, _paths.ThumbsCacheDir, ct)
                : await GitHubModService.GetOrDownloadCoverAsync(card.TrackedRecord.PictureUrl, card.GitHubRepo, _paths.ThumbsCacheDir, ct);
            if (ct.IsCancellationRequested || path == null) continue;
            var img = LoadFrozenBitmap(path);
            if (img != null)
            {
                _thumbMemoryCache[cacheKey] = img;
                card.ThumbnailSource = img;
            }
        }
    }

    private async Task LoadThumbnailsForOnlineAsync(List<OnlineCardItem> cards)
    {
        _onlineThumbCts?.Cancel();
        var cts = new CancellationTokenSource();
        _onlineThumbCts = cts;
        var ct = cts.Token;

        foreach (var card in cards)
        {
            if (ct.IsCancellationRequested) return;
            if (card.ThumbnailSource != null) continue;

            if (_thumbMemoryCache.TryGetValue(card.CardId, out var memImg))
            {
                card.ThumbnailSource = memImg;
                continue;
            }

            string? path = card.Info.IsGitHub
                ? await GitHubModService.GetOrDownloadCoverAsync(card.Info.PictureUrl, card.Info.GitHubRepo, _paths.ThumbsCacheDir, ct)
                : await NexusModsService.GetOrDownloadThumbnailAsync(card.Info.PictureUrl, card.ModId, _paths.ThumbsCacheDir, ct);
            if (ct.IsCancellationRequested || path == null) continue;
            var img = LoadFrozenBitmap(path);
            if (img != null)
            {
                _thumbMemoryCache[card.CardId] = img;
                card.ThumbnailSource = img;
            }
        }
    }

    private static BitmapImage? LoadFrozenBitmap(string filePath)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 104;
            bmp.UriSource = new Uri(filePath, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    // ==================== MANUAL IMPORT & DRAG/DROP ====================

    private void ImportMod_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择 Mod (.zip / .rar / .7z / .dll) 或 BepInEx 6 框架压缩包",
            Filter = "Mod / BepInEx 文件 (*.zip;*.rar;*.7z;*.dll)|*.zip;*.rar;*.7z;*.dll|压缩包 (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z|DLL 插件 (*.dll)|*.dll",
            Multiselect = true
        };
        if (dlg.ShowDialog() == true) ImportFiles(dlg.FileNames);
    }

    private void DropZone_Click(object sender, MouseButtonEventArgs e) => ImportMod_Click(sender, e);

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            DropZoneBorder.BorderBrush = (Brush)FindResource("AccentBlueBrush");
        }
        else e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        DropZoneBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x5C));
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            ImportFiles(files);
    }

    private void ImportFiles(IEnumerable<string> paths)
    {
        var messages = new List<string>();
        var errors = new List<string>();

        foreach (var path in paths)
        {
            try
            {
                PendingNexusInstall? meta = null;
                var modId = NexusModsService.TryExtractModIdFromNexusFilename(Path.GetFileName(path));
                if (modId.HasValue)
                {
                    var cat = _onlineCatalog.FirstOrDefault(m => m.ModId == modId.Value);
                    if (cat != null)
                    {
                        meta = new PendingNexusInstall
                        {
                            ModId = cat.ModId, Name = cat.Name, Version = cat.Version,
                            Author = cat.Author, Summary = cat.Summary, PictureUrl = cat.PictureUrl,
                            NexusUpdatedAt = cat.UpdatedAt == default ? null : cat.UpdatedAt
                        };
                    }
                }

                var outcome = PluginManagerService.ImportPackageWithTracking(path, _settings.GameDirectory, _settings, meta);
                if (_settings.EnableModCache && !outcome.IsBepInExRuntime && outcome.Record != null)
                {
                    ModCacheService.StorePackage(path, _paths.ModCacheDir, outcome.Record.NexusModId, outcome.Record.GitHubRepo, outcome.Record.Version);
                }
                messages.Add(outcome.Message);
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(path)}：{ex.Message}");
            }
        }

        if (_activePreset != null && GameLocator.ValidateGameDirectory(_settings.GameDirectory))
            PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, _activePreset);
        _settingsService.Save(_settings);

        RefreshModCacheStats();
        RefreshStatusBadges();
        RefreshInstalledView();
        RenderOnlineList();

        if (messages.Count > 0) SetStatus(messages[^1]);
        if (errors.Count > 0)
            ShowToast($"部分导入失败：{string.Join("；", errors)}", isWarning: true);
        else if (messages.Count > 0)
            ShowToast(messages.Count == 1 ? messages[0] : $"已导入 {messages.Count} 项：{messages[^1]}");
    }

    private void FinalizeImport(ImportOutcome outcome)
    {
        if (_activePreset != null && GameLocator.ValidateGameDirectory(_settings.GameDirectory))
            PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, _activePreset);
        _settingsService.Save(_settings);

        RefreshModCacheStats();
        RefreshStatusBadges();
        RefreshInstalledView();
        RenderOnlineList();
        SetStatus(outcome.Message);
        ShowToast(outcome.Message);
    }

    private void OpenPluginsFolder_Click(object sender, RoutedEventArgs e)
    {
        if (!GameLocator.ValidateGameDirectory(_settings.GameDirectory)) return;
        var dir = PluginManagerService.GetPluginsDir(_settings.GameDirectory);
        Directory.CreateDirectory(dir);
        OpenFolder(dir);
    }

    // ==================== CONFIG EDITOR ====================

    private void RefreshConfig_Click(object sender, RoutedEventArgs e)
    {
        if (_isActiveCfgDirty && !ConfirmDiscardOrSaveDirtyCfg()) return;
        RefreshConfigFiles();
        SetStatus(LocalizationService.T("已刷新 BepInEx\\config", "Refreshed BepInEx\\config"));
    }

    private void RefreshConfigFiles()
    {
        if (!GameLocator.ValidateGameDirectory(_settings.GameDirectory))
        {
            _cfgFileItems = new List<CfgFileListItem>();
            CfgFileListBox.ItemsSource = null;
            CfgEntriesHost.Children.Clear();
            CfgEmptyHint.Visibility = Visibility.Visible;
            return;
        }

        var cfgDir = PluginManagerService.GetConfigDir(_settings.GameDirectory);
        if (!Directory.Exists(cfgDir))
        {
            _cfgDocuments = new List<CfgDocument>();
            _cfgFileItems = new List<CfgFileListItem>();
            _activeCfg = null;
            _lastSelectedCfgItem = null;
            MarkCfgDirty(false);
            CfgFileListBox.ItemsSource = null;
            CfgEntriesHost.Children.Clear();
            CfgEmptyHint.Visibility = Visibility.Visible;
            return;
        }

        var installedManifests = ModManifestService.ScanInstalledManifests(_settings.GameDirectory, _settings.InstalledMods);
        CfgTranslationService.LoadManifestOverrides(installedManifests);

        _cfgDocuments = Directory.EnumerateFiles(cfgDir, "*.cfg", SearchOption.AllDirectories)
            .Select(p => { try { return CfgParser.Parse(p); } catch { return null; } })
            .Where(d => d != null)
            .Cast<CfgDocument>()
            .ToList();

        ApplyCfgFileFilter();
    }

    private void CfgFileFilterBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyCfgFileFilter();

    private void CfgFileSort_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (CfgFileListBox == null) return;
        ApplyCfgFileFilter();
    }

    private void ApplyCfgFileFilter()
    {
        if (CfgFileListBox == null) return;
        var filter = CfgFileFilterBox.Text.Trim();
        var prevPath = _activeCfg?.FilePath;
        bool useZh = !LocalizationService.IsEnglish;
        bool sortByRecent = (CfgFileSortCombo?.SelectedIndex ?? 0) == 0;

        var items = _cfgDocuments
            .Select(d => new CfgFileListItem
            {
                Document = d,
                FriendlyTitle = CfgTranslationService.GetFriendlyConfigTitle(d.FileName, _settings.InstalledMods, useZh)
            })
            .Where(it => string.IsNullOrEmpty(filter) ||
                         it.FileName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                         it.FriendlyTitle.Contains(filter, StringComparison.OrdinalIgnoreCase));

        _cfgFileItems = sortByRecent
            ? items.OrderByDescending(it => it.LastModified).ThenBy(it => it.FileName, StringComparer.OrdinalIgnoreCase).ToList()
            : items.OrderBy(it => it.FriendlyTitle, StringComparer.OrdinalIgnoreCase).ThenBy(it => it.FileName, StringComparer.OrdinalIgnoreCase).ToList();

        _suppressCfgSelectionGuard = true;
        CfgFileListBox.ItemsSource = _cfgFileItems;
        if (_cfgFileItems.Count == 0)
        {
            _activeCfg = null;
            _lastSelectedCfgItem = null;
            MarkCfgDirty(false);
            CfgEntriesHost.Children.Clear();
            CfgEmptyHint.Visibility = Visibility.Visible;
            _suppressCfgSelectionGuard = false;
            return;
        }

        CfgEmptyHint.Visibility = Visibility.Collapsed;
        var pick = _cfgFileItems.FirstOrDefault(it => it.Document.FilePath == prevPath) ?? _cfgFileItems[0];
        CfgFileListBox.SelectedItem = pick;
        _lastSelectedCfgItem = pick;
        _activeCfg = pick.Document;
        _suppressCfgSelectionGuard = false;
        RenderActiveCfg();
    }

    private void CfgFileListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressCfgSelectionGuard) return;
        var nextItem = CfgFileListBox.SelectedItem as CfgFileListItem;
        if (nextItem == null) return;

        if (_isActiveCfgDirty && _lastSelectedCfgItem != null &&
            !string.Equals(_lastSelectedCfgItem.Document.FilePath, nextItem.Document.FilePath, StringComparison.OrdinalIgnoreCase))
        {
            if (!ConfirmDiscardOrSaveDirtyCfg())
            {
                _suppressCfgSelectionGuard = true;
                CfgFileListBox.SelectedItem = _lastSelectedCfgItem;
                _suppressCfgSelectionGuard = false;
                return;
            }
        }

        _lastSelectedCfgItem = nextItem;
        _activeCfg = nextItem.Document;
        MarkCfgDirty(false);
        RenderActiveCfg();
    }

    private void MarkCfgDirty(bool dirty)
    {
        _isActiveCfgDirty = dirty;
        UpdateSaveButtonDirtyStyle();
    }

    private void UpdateSaveButtonDirtyStyle()
    {
        if (CfgSaveBtn == null) return;
        if (_isActiveCfgDirty)
        {
            CfgSaveBtn.Content = LocalizationService.T("● 保存更改", "● Save Changes");
            CfgSaveBtn.Background = new SolidColorBrush(Color.FromRgb(0xD9, 0x82, 0x18));
        }
        else
        {
            CfgSaveBtn.Content = LocalizationService.T("保存更改", "Save");
            CfgSaveBtn.Background = (Brush)FindResource("AccentBlueBrush");
        }
    }

    private bool ConfirmDiscardOrSaveDirtyCfg()
    {
        if (!_isActiveCfgDirty || _activeCfg == null) return true;
        var res = MessageBox.Show(
            LocalizationService.T(
                $"当前配置「{_activeCfg.FileName}」有未保存的修改。\n\n点「是」保存并继续，点「否」放弃修改，点「取消」留在此页。",
                $"Unsaved changes in '{_activeCfg.FileName}'.\n\nYes = Save, No = Discard, Cancel = Stay."),
            LocalizationService.T("未保存更改", "Unsaved Changes"),
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);

        if (res == MessageBoxResult.Cancel) return false;
        if (res == MessageBoxResult.Yes)
        {
            try
            {
                CfgParser.Save(_activeCfg);
                MarkCfgDirty(false);
                SetStatus(LocalizationService.T($"已保存：{_activeCfg.FileName}", $"Saved: {_activeCfg.FileName}"));
            }
            catch (Exception ex)
            {
                ShowError(LocalizationService.T("保存配置失败", "Failed to save config"), ex);
                return false;
            }
        }
        else
        {
            // Reload original file from disk so discarded edits don't linger in memory
            try
            {
                var reloaded = CfgParser.Parse(_activeCfg.FilePath);
                int idx = _cfgDocuments.FindIndex(d => d.FilePath == _activeCfg.FilePath);
                if (idx >= 0) _cfgDocuments[idx] = reloaded;
                _activeCfg = reloaded;
            }
            catch { }
            MarkCfgDirty(false);
        }
        return true;
    }

    private void CfgSearchBox_TextChanged(object sender, TextChangedEventArgs e) => RenderActiveCfg();

    private void RenderActiveCfg()
    {
        CfgEntriesHost.Children.Clear();
        if (_activeCfg == null)
        {
            CfgEmptyHint.Visibility = Visibility.Visible;
            return;
        }

        CfgEmptyHint.Visibility = Visibility.Collapsed;
        var keyword = CfgSearchBox.Text.Trim();
        bool useZh = !LocalizationService.IsEnglish;
        _suppressCfgEvents = true;

        foreach (var section in _activeCfg.Sections)
        {
            var sectionDisplay = CfgTranslationService.GetSectionDisplay(section.Name, useZh);
            var entries = section.Entries
                .Where(en =>
                {
                    if (string.IsNullOrEmpty(keyword)) return true;
                    var keyDisp = CfgTranslationService.GetKeyDisplay(section.Name, en.Key, useZh);
                    var descDisp = CfgTranslationService.GetDescriptionDisplay(section.Name, en.Key, en.Description, _translationService, useZh);
                    return section.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                           sectionDisplay.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                           en.Key.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                           keyDisp.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                           en.Description.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                           descDisp.Contains(keyword, StringComparison.OrdinalIgnoreCase);
                })
                .ToList();

            if (entries.Count == 0) continue;

            string secKey = $"{_activeCfg.FileName}::{section.Name}";
            bool isCollapsed = string.IsNullOrEmpty(keyword) && _collapsedCfgSections.Contains(secKey);

            var bodyPanel = new StackPanel
            {
                Visibility = isCollapsed ? Visibility.Collapsed : Visibility.Visible
            };
            var chevronText = new TextBlock
            {
                Text = isCollapsed ? "▸" : "▾",
                FontSize = 12,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            var headerBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x18, 0x20, 0x30)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2A, 0x36, 0x4E)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 8, 0, 6),
                Cursor = Cursors.Hand
            };
            var headerPanel = new DockPanel();
            headerPanel.Children.Add(new TextBlock
            {
                Text = $"{entries.Count}",
                FontSize = 11,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
            DockPanel.SetDock(headerPanel.Children[^1], Dock.Right);
            var leftHdr = new StackPanel { Orientation = Orientation.Horizontal };
            leftHdr.Children.Add(chevronText);
            leftHdr.Children.Add(new TextBlock
            {
                Text = sectionDisplay,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("AccentBlueBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
            headerPanel.Children.Add(leftHdr);
            headerBorder.Child = headerPanel;
            headerBorder.MouseLeftButtonUp += (_, _) =>
            {
                bool nowCollapsed = bodyPanel.Visibility == Visibility.Visible;
                bodyPanel.Visibility = nowCollapsed ? Visibility.Collapsed : Visibility.Visible;
                chevronText.Text = nowCollapsed ? "▸" : "▾";
                if (nowCollapsed) _collapsedCfgSections.Add(secKey);
                else _collapsedCfgSections.Remove(secKey);
            };

            foreach (var entry in entries)
                bodyPanel.Children.Add(BuildCfgEntryRow(section.Name, entry, useZh));

            CfgEntriesHost.Children.Add(headerBorder);
            CfgEntriesHost.Children.Add(bodyPanel);
        }

        _suppressCfgEvents = false;

        if (useZh)
        {
            _ = TranslateMissingCfgDescriptionsAsync(_activeCfg);
        }
    }

    private async Task TranslateMissingCfgDescriptionsAsync(CfgDocument doc)
    {
        bool anyUpdated = false;
        foreach (var sec in doc.Sections)
        {
            foreach (var en in sec.Entries)
            {
                if (_ipcCts.IsCancellationRequested || _activeCfg != doc || LocalizationService.IsEnglish) return;
                if (!CfgTranslationService.NeedsRemoteTranslation(sec.Name, en.Key, en.Description, _translationService)) continue;
                var res = await _translationService.TranslateAndCacheAsync(null, en.Description, _ipcCts.Token);
                if (!string.IsNullOrWhiteSpace(res)) anyUpdated = true;
            }
        }

        if (anyUpdated && _activeCfg == doc && !LocalizationService.IsEnglish)
        {
            Dispatcher.Invoke(RenderActiveCfg);
        }
    }

    private UIElement BuildCfgEntryRow(string sectionName, CfgEntry entry, bool useZh)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x18, 0x22)),
            BorderBrush = (Brush)FindResource("BorderBrushDark"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 8)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        left.Children.Add(new TextBlock
        {
            Text = CfgTranslationService.GetKeyDisplay(sectionName, entry.Key, useZh),
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap
        });

        var descText = CfgTranslationService.GetDescriptionDisplay(sectionName, entry.Key, entry.Description, _translationService, useZh);
        if (!string.IsNullOrWhiteSpace(descText))
        {
            var descBlock = new TextBlock
            {
                Text = descText,
                FontSize = 11.8,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            };
            if (!string.IsNullOrWhiteSpace(entry.Description) && !string.Equals(descText, entry.Description, StringComparison.Ordinal))
            {
                descBlock.ToolTip = entry.Description;
            }
            left.Children.Add(descBlock);
        }

        var meta = new List<string>();
        if (!string.IsNullOrWhiteSpace(entry.SettingType))
        {
            var friendlyType = entry.IsBoolean ? LocalizationService.T("开关", "Switch") : entry.SettingType;
            meta.Add($"{LocalizationService.T("类型", "Type")}: {friendlyType}");
        }
        if (!string.IsNullOrWhiteSpace(entry.DefaultValue))
        {
            var friendlyDef = entry.IsBoolean
                ? (entry.DefaultValue.Equals("true", StringComparison.OrdinalIgnoreCase)
                    ? LocalizationService.T("已开启", "On")
                    : LocalizationService.T("已关闭", "Off"))
                : entry.DefaultValue;
            meta.Add($"{LocalizationService.T("默认", "Default")}: {friendlyDef}");
        }
        if (entry.HasRange) meta.Add($"{LocalizationService.T("范围", "Range")}: {entry.RangeMin} ~ {entry.RangeMax}");
        if (meta.Count > 0)
            left.Children.Add(new TextBlock { Text = string.Join("  |  ", meta), FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x6C, 0x7A, 0x91)), Margin = new Thickness(0, 3, 0, 0) });
        Grid.SetColumn(left, 0);
        grid.Children.Add(left);

        FrameworkElement editor;
        Action<string>? applyValue;
        bool isMultiFlag = entry.Value.Contains(',') || entry.DefaultValue.Contains(',');

        if (entry.IsBoolean)
        {
            bool cur = entry.Value.Equals("true", StringComparison.OrdinalIgnoreCase);
            var onLabel = LocalizationService.T("已开启", "On");
            var offLabel = LocalizationService.T("已关闭", "Off");
            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var toggle = new CheckBox { IsChecked = cur, Style = (Style)FindResource("ToggleSwitch"), VerticalAlignment = VerticalAlignment.Center };
            var stateText = new TextBlock
            {
                Text = cur ? onLabel : offLabel,
                Foreground = cur ? SwitchOnTextBrush : SwitchOffTextBrush,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            toggle.Checked += (_, _) => { entry.Value = "true"; stateText.Text = onLabel; stateText.Foreground = SwitchOnTextBrush; if (!_suppressCfgEvents) MarkCfgDirty(true); };
            toggle.Unchecked += (_, _) => { entry.Value = "false"; stateText.Text = offLabel; stateText.Foreground = SwitchOffTextBrush; if (!_suppressCfgEvents) MarkCfgDirty(true); };
            panel.Children.Add(toggle);
            panel.Children.Add(stateText);
            applyValue = v =>
            {
                bool b = v.Equals("true", StringComparison.OrdinalIgnoreCase);
                toggle.IsChecked = b;
                stateText.Text = b ? onLabel : offLabel;
                stateText.Foreground = b ? SwitchOnTextBrush : SwitchOffTextBrush;
            };
            editor = panel;
        }
        else if (entry.HasAcceptableValues && !isMultiFlag)
        {
            var combo = new ComboBox { ItemsSource = entry.AcceptableValues, SelectedItem = entry.AcceptableValues.FirstOrDefault(v => v.Equals(entry.Value, StringComparison.OrdinalIgnoreCase)), VerticalAlignment = VerticalAlignment.Center };
            combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is string val) { entry.Value = val; if (!_suppressCfgEvents) MarkCfgDirty(true); } };
            applyValue = v => combo.SelectedItem = entry.AcceptableValues.FirstOrDefault(x => x.Equals(v, StringComparison.OrdinalIgnoreCase));
            editor = combo;
        }
        else
        {
            var tb = new TextBox { Text = entry.Value, Height = 32, Padding = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            if (entry.HasAcceptableValues)
            {
                tb.ToolTip = LocalizationService.T("可选值（逗号分隔多选）：", "Allowed values (comma-separated): ") + string.Join(", ", entry.AcceptableValues);
            }
            tb.TextChanged += (_, _) => { entry.Value = tb.Text; if (!_suppressCfgEvents) MarkCfgDirty(true); };
            applyValue = v => tb.Text = v;
            editor = tb;
        }

        Grid.SetColumn(editor, 1);
        grid.Children.Add(editor);

        var resetBtn = new Button { Content = LocalizationService.T("恢复默认", "Reset"), Style = (Style)FindResource("SecondaryButton"), FontSize = 11.5, Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsEnabled = !string.IsNullOrEmpty(entry.DefaultValue) };
        resetBtn.Click += (_, _) => { if (string.IsNullOrEmpty(entry.DefaultValue)) return; entry.Value = entry.DefaultValue; applyValue?.Invoke(entry.DefaultValue); };
        Grid.SetColumn(resetBtn, 2);
        grid.Children.Add(resetBtn);

        border.Child = grid;
        return border;
    }

    private void SaveCfg_Click(object sender, RoutedEventArgs e)
    {
        if (_activeCfg == null) return;
        try
        {
            CfgParser.Save(_activeCfg);
            _activeCfg.LastModified = DateTime.Now;
            MarkCfgDirty(false);
            ShowToast(LocalizationService.T($"已保存：{_activeCfg.FileName}", $"Saved: {_activeCfg.FileName}"));
            SetStatus(LocalizationService.T($"已保存：{_activeCfg.FileName}", $"Saved: {_activeCfg.FileName}"));
        }
        catch (Exception ex) { ShowError(LocalizationService.T("保存配置失败", "Failed to save config"), ex); }
    }

    private void ResetAllCfg_Click(object sender, RoutedEventArgs e)
    {
        if (_activeCfg == null) return;
        if (MessageBox.Show(
                LocalizationService.T($"确定将「{_activeCfg.FileName}」内所有有默认值的配置项恢复为默认吗？（需点击“保存更改”生效）",
                    $"Reset all entries in '{_activeCfg.FileName}' to default values? (Click Save to apply.)"),
                LocalizationService.T("全部恢复默认", "Reset All"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        int changed = 0;
        foreach (var sec in _activeCfg.Sections)
        {
            foreach (var en in sec.Entries)
            {
                if (!string.IsNullOrEmpty(en.DefaultValue) && en.Value != en.DefaultValue)
                {
                    en.Value = en.DefaultValue;
                    changed++;
                }
            }
        }
        if (changed > 0) MarkCfgDirty(true);
        RenderActiveCfg();
        SetStatus(LocalizationService.T($"已将 {changed} 项恢复为默认值（请点“保存更改”）", $"Reset {changed} entries to default (click Save)"));
    }

    private void DeleteCfg_Click(object sender, RoutedEventArgs e)
    {
        if (_activeCfg == null || !File.Exists(_activeCfg.FilePath)) return;
        var fileName = _activeCfg.FileName;
        var fullPath = _activeCfg.FilePath;
        if (MessageBox.Show(
                LocalizationService.T($"确定将配置文件「{fileName}」移入 Windows 回收站吗？\n下次启动游戏时对应 Mod 会自动重新生成默认配置。",
                    $"Move '{fileName}' to the Windows Recycle Bin?\nThe mod will regenerate a fresh config on next launch."),
                LocalizationService.T("删除配置（移入回收站）", "Delete Config (Recycle Bin)"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            RecycleBinService.SendToRecycleBin(fullPath);
            MarkCfgDirty(false);
            RefreshConfigFiles();
            ShowToast(LocalizationService.T($"已移入回收站：{fileName}", $"Moved to Recycle Bin: {fileName}"));
            SetStatus(LocalizationService.T($"已将 {fileName} 移入回收站", $"Moved {fileName} to Recycle Bin"));
        }
        catch (Exception ex)
        {
            ShowError(LocalizationService.T("移入回收站失败", "Failed to send to Recycle Bin"), ex);
        }
    }

    private void OpenCfgInNotepad_Click(object sender, RoutedEventArgs e)
    {
        if (_activeCfg != null && File.Exists(_activeCfg.FilePath))
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{_activeCfg.FilePath}\"") { UseShellExecute = true });
    }

    private void OpenConfigFolder_Click(object sender, RoutedEventArgs e)
    {
        if (!GameLocator.ValidateGameDirectory(_settings.GameDirectory)) return;
        var dir = PluginManagerService.GetConfigDir(_settings.GameDirectory);
        Directory.CreateDirectory(dir);
        OpenFolder(dir);
    }

    // ==================== LOG VIEWER ====================

    private void RefreshLogs_Click(object sender, RoutedEventArgs e) => RefreshLogs();

    private void LogFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (LogListBox == null) return;
        if (sender == LogSourceCombo) RefreshLogs();
        else ApplyLogFilter();
    }

    private void LogKeywordBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyLogFilter();

    private void RefreshLogs()
    {
        string? logPath = LogSourceCombo.SelectedIndex == 1
            ? LogService.GetUnityPlayerLogPath()
            : LogService.GetBepInExLogPath(_settings.GameDirectory);

        if (string.IsNullOrEmpty(logPath) || !File.Exists(logPath))
        {
            LogPathText.Text = "当前日志：未找到日志文件";
            _allLogLines = new List<LogLine>();
            LogListBox.ItemsSource = null;
            LogCountText.Text = "0 行";
            return;
        }

        try
        {
            LogPathText.Text = $"当前日志：{logPath}";
            _allLogLines = LogService.ReadLog(logPath);
            ApplyLogFilter();
            SetStatus($"已加载日志：{_allLogLines.Count} 行");
        }
        catch (Exception ex) { ShowError("读取日志失败", ex); }
    }

    private void ApplyLogFilter()
    {
        var levelIndex = LogLevelCombo.SelectedIndex;
        var keyword = LogKeywordBox.Text.Trim();
        var filtered = _allLogLines
            .Where(l => levelIndex switch { 1 => l.Level is LogLevel.Warning or LogLevel.Error or LogLevel.Fatal, 2 => l.Level is LogLevel.Error or LogLevel.Fatal, _ => true })
            .Where(l => string.IsNullOrEmpty(keyword) || l.Text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .Select(l => new LogViewItem
            {
                LineNumber = l.LineNumber,
                Text = l.Text,
                ColorBrush = l.Level switch { LogLevel.Fatal => LogFatalBrush, LogLevel.Error => LogErrorBrush, LogLevel.Warning => LogWarnBrush, LogLevel.Message => LogMessageBrush, LogLevel.Debug => LogDebugBrush, _ => LogInfoBrush }
            })
            .ToList();

        LogListBox.ItemsSource = filtered;
        LogCountText.Text = $"{filtered.Count} / {_allLogLines.Count} 行";
    }

    private void OpenLogFolder_Click(object sender, RoutedEventArgs e)
    {
        if (LogSourceCombo.SelectedIndex == 1)
        {
            var dir = Path.GetDirectoryName(LogService.GetUnityPlayerLogPath());
            if (!string.IsNullOrEmpty(dir)) OpenFolder(dir);
            return;
        }
        OpenFolder(Path.Combine(_settings.GameDirectory, "BepInEx"));
    }

    // ==================== SETTINGS ====================

    private void AutoDetectGameDir_Click(object sender, RoutedEventArgs e)
    {
        var detected = GameLocator.DetectGameDirectory();
        if (string.IsNullOrEmpty(detected)) { MessageBox.Show("未能自动检测到 Lost Castle 2 目录，请手动浏览选择。", "自动检测", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        _settings.GameDirectory = detected;
        _settingsService.Save(_settings);
        GameDirTextBox.Text = detected;
        RefreshStatusBadges();
        RefreshInstalledView();
        SetStatus($"已检测到游戏目录：{detected}");
    }

    private void BrowseGameDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "选择 Lost Castle 2 游戏安装目录（包含 LostCastle2.exe）" };
        if (Directory.Exists(_settings.GameDirectory)) dlg.InitialDirectory = _settings.GameDirectory;
        if (dlg.ShowDialog() != true) return;
        if (!GameLocator.ValidateGameDirectory(dlg.FolderName)) { MessageBox.Show("所选目录中未找到 LostCastle2.exe。", "目录无效", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        _settings.GameDirectory = dlg.FolderName;
        _settingsService.Save(_settings);
        GameDirTextBox.Text = dlg.FolderName;
        RefreshStatusBadges();
        RefreshInstalledView();
        SetStatus($"游戏目录已更新：{dlg.FolderName}");
    }

    private void OpenGameDir_Click(object sender, RoutedEventArgs e) => OpenFolder(_settings.GameDirectory);

    private void ImportRuntimeZip_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "选择 BepInEx 6 (Unity IL2CPP win-x64) 压缩包", Filter = "ZIP 压缩包 (*.zip)|*.zip" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            DoorstopService.ExtractBepInExZipToGameDir(dlg.FileName, _settings.GameDirectory);
            DetectAndRecordLocalBepInExVersion();
            RefreshStatusBadges();
            RefreshInstalledView();
            SetStatus("已导入 BepInEx 6 框架");
            ShowToast("BepInEx 6 已部署到游戏目录");
        }
        catch (Exception ex) { ShowError("导入 BepInEx 6 失败", ex); }
    }

    private void OpenBepInExBuilds_Click(object sender, RoutedEventArgs e) => OpenUrl(BepInExDownloaderService.ProjectPageUrl);

    private void SettingsBepModeToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;
        bool enable = SettingsBepModeToggle.IsChecked == true;
        try
        {
            DoorstopService.SetModMode(_settings.GameDirectory, enable, enable ? true : _settings.DisableWinHttpOnVanilla);
            RefreshStatusBadges();
            var msg = enable
                ? LocalizationService.T("已开启 Mod 加载模式", "Switched to Modded Mode")
                : LocalizationService.T("已切换为纯净原版模式", "Switched to Vanilla Mode");
            SetStatus(msg);
            ShowToast(msg);
        }
        catch (Exception ex)
        {
            SettingsBepModeToggle.IsChecked = !enable;
            ShowError(LocalizationService.T("切换模式失败", "Failed to Switch Mode"), ex);
        }
    }

    private void UseBuiltInBrowser_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;
        _settings.UseBuiltInBrowser = UseBuiltInBrowserCheckBox.IsChecked == true;
        _settingsService.Save(_settings);
        SetStatus(_settings.UseBuiltInBrowser ? "已开启内置登录/下载窗口" : "已切换为外部浏览器 + 自动监听");
    }

    private void OpenBuiltInLogin_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new NexusWebDialog(
            "https://users.nexusmods.com/auth/sign_in",
            "登录 Nexus Mods 账号",
            "请在此登录一次 Nexus Mods 账号（Cookie 自动保存在软件内，登录完成后直接关闭此窗口即可）。",
            _paths.WebView2DataDir,
            autoCloseOnDownloadComplete: false)
        { Owner = this };

        dlg.ShowDialog();
        if (dlg.OpenExternalRequested)
        {
            OpenUrl("https://users.nexusmods.com/auth/sign_in");
        }
        SetStatus("内置登录窗口已关闭");
    }

    private void ClearWebViewCache_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("确定要清除内置浏览器的登录状态与缓存吗？（可用于切换其他 Nexus 账号）", "清除登录缓存", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        try
        {
            NexusWebDialog.ResetCachedEnvironment();
            if (Directory.Exists(_paths.WebView2DataDir))
            {
                RecycleBinService.SendToRecycleBin(_paths.WebView2DataDir);
            }
            SetStatus("已清除内置浏览器登录缓存（已移入回收站）");
            ShowToast("已清除内置浏览器登录缓存（已移入回收站）");
        }
        catch (Exception ex)
        {
            ShowError("清除缓存失败（请确认内置窗口已关闭）", ex);
        }
    }

    private void AutoCheckInterval_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSettingsEvents || AutoCheckIntervalCombo.SelectedItem is not ComboBoxItem item) return;
        if (int.TryParse(item.Tag?.ToString(), out int minutes))
        {
            _settings.AutoCheckIntervalMinutes = minutes;
            _settingsService.Save(_settings);
            ConfigureAutoCheckTimer();
            SetStatus(minutes == 0 ? "已关闭定时自动检查更新" : $"已设置定时后台巡检：每 {minutes} 分钟一次");
        }
    }

    private void AutoLinkManual_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;
        _settings.AutoLinkManualPlugins = AutoLinkManualCheckBox.IsChecked == true;
        _settingsService.Save(_settings);
        if (_settings.AutoLinkManualPlugins && _onlineCatalog.Count > 0)
        {
            int linked = ModAutoMatcherService.AutoLinkUnmatchedPlugins(_settings.GameDirectory, _settings, _onlineCatalog);
            if (linked > 0)
            {
                _settingsService.Save(_settings);
                RefreshInstalledView();
                RenderOnlineList();
                ShowToast($"已自动关联 {linked} 个手动放入的 Mod");
            }
        }
    }

    private void WatchDownloads_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;
        _settings.WatchDownloadsFolder = WatchDownloadsCheckBox.IsChecked == true;
        _settingsService.Save(_settings);
        RestartDownloadWatcher();
        SetStatus(_settings.WatchDownloadsFolder ? "已开启下载文件夹自动监听" : "已关闭下载文件夹自动监听");
    }

    private void BrowseDownloadsDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "选择浏览器下载目录" };
        if (Directory.Exists(_settings.DownloadsFolderPath)) dlg.InitialDirectory = _settings.DownloadsFolderPath;
        if (dlg.ShowDialog() != true) return;
        _settings.DownloadsFolderPath = dlg.FolderName;
        _settingsService.Save(_settings);
        DownloadsDirTextBox.Text = dlg.FolderName;
        RestartDownloadWatcher();
        SetStatus($"监听目录已更新：{dlg.FolderName}");
    }

    private async void ValidateApiKey_Click(object sender, RoutedEventArgs e)
    {
        var key = NexusApiKeyTextBox.Text.Trim();
        if (string.IsNullOrEmpty(key))
        {
            _settings.NexusApiKey = string.Empty;
            _settings.NexusUserName = string.Empty;
            _settings.NexusAccountIsPremium = false;
            _settingsService.Save(_settings);
            RefreshAccountAndNxmBadges();
            SetStatus("已清除 Nexus API Key");
            return;
        }

        NexusAccountStatusText.Text = "正在验证 API Key…";
        var (valid, user, isPrem, msg) = await NexusModsService.ValidateApiKeyAsync(key);
        if (valid)
        {
            _settings.NexusApiKey = key;
            _settings.NexusUserName = user;
            _settings.NexusAccountIsPremium = isPrem;
            _settingsService.Save(_settings);
        }
        RefreshAccountAndNxmBadges();
        MessageBox.Show(msg, valid ? "验证成功" : "验证失败", MessageBoxButton.OK, valid ? MessageBoxImage.Information : MessageBoxImage.Warning);
        SetStatus(msg);
    }

    private void OpenApiKeyPage_Click(object sender, RoutedEventArgs e) => OpenUrl(NexusModsService.ApiKeyPageUrl);

    private void RegisterNxm_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("无法获取当前程序路径。");
            NxmProtocolService.RegisterProtocol(exe);
            RefreshAccountAndNxmBadges();
            SetStatus("已注册 nxm:// 协议至 LC2ModManager");
        }
        catch (Exception ex) { ShowError("注册 nxm:// 失败", ex); }
    }

    private void UnregisterNxm_Click(object sender, RoutedEventArgs e)
    {
        NxmProtocolService.UnregisterProtocol();
        RefreshAccountAndNxmBadges();
        SetStatus("已取消注册 nxm:// 协议");
    }

    private void RegisterLc2Protocol_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("无法获取当前程序路径。");
            Lc2ProtocolService.RegisterProtocol(exe);
            RefreshAccountAndNxmBadges();
            ShowToast(LocalizationService.T("已注册 lc2mm:// 一键协议", "Registered lc2mm:// protocol"));
            SetStatus(LocalizationService.T("已注册 lc2mm:// 协议至 LC2ModManager", "Registered lc2mm:// protocol"));
        }
        catch (Exception ex) { ShowError(LocalizationService.T("注册 lc2mm:// 失败", "Failed to register lc2mm://"), ex); }
    }

    private void UnregisterLc2Protocol_Click(object sender, RoutedEventArgs e)
    {
        Lc2ProtocolService.UnregisterProtocol();
        RefreshAccountAndNxmBadges();
        SetStatus(LocalizationService.T("已取消注册 lc2mm:// 协议", "Unregistered lc2mm:// protocol"));
    }

    // ==================== SAVE BACKUP & SAFE RESTORE (v2.9) ====================

    private void RefreshSaveBackupStatus()
    {
        if (SaveBackupStatusText == null) return;
        try
        {
            var loc = SaveBackupService.DiscoverSaveLocations(_settings?.GameDirectory);
            var backups = SaveBackupService.ListBackups(_paths.SaveBackupsDir);
            var latest = backups.FirstOrDefault();

            if (loc.TotalFiles == 0)
            {
                SaveBackupStatusText.Text = LocalizationService.T(
                    $"暂未检测到本机存档（LocalLow / Steam userdata\\2445690）  ·  已有备份：{backups.Count} 份",
                    $"No saves detected yet  ·  Backups: {backups.Count}");
                return;
            }

            var latestPart = latest != null
                ? LocalizationService.T(
                    $"最近备份：{latest.CreatedAt:yyyy-MM-dd HH:mm}（共 {backups.Count} 份）",
                    $"Latest: {latest.CreatedAt:yyyy-MM-dd HH:mm} ({backups.Count} total)")
                : LocalizationService.T("尚未创建备份", "No backups yet");

            SaveBackupStatusText.Text = LocalizationService.T(
                $"已检测存档：{loc.TotalFiles} 个文件（{ModCacheService.FormatBytes(loc.TotalBytes)}，含 {loc.SteamUserDirs.Count} 个 Steam 账号）  ·  {latestPart}",
                $"Detected saves: {loc.TotalFiles} files ({ModCacheService.FormatBytes(loc.TotalBytes)}, {loc.SteamUserDirs.Count} Steam account(s))  ·  {latestPart}");
        }
        catch
        {
            SaveBackupStatusText.Text = LocalizationService.T("检测存档状态失败", "Failed to inspect save folders");
        }
    }

    private async void BackupSaves_Click(object sender, RoutedEventArgs e)
    {
        LaunchModePopup.IsOpen = false;
        try
        {
            SetStatus(LocalizationService.T("正在备份《失落城堡 2》存档…", "Backing up Lost Castle 2 saves..."));
            var gameDir = _settings.GameDirectory;
            var backupsDir = _paths.SaveBackupsDir;
            var result = await Task.Run(() => SaveBackupService.CreateBackup(backupsDir, gameDir));
            RefreshSaveBackupStatus();
            var name = Path.GetFileName(result.ZipPath);
            ShowToast(LocalizationService.T(
                $"存档已备份：{result.FileCount} 个文件（{ModCacheService.FormatBytes(result.ZipSizeBytes)}）",
                $"Saves backed up: {result.FileCount} files ({ModCacheService.FormatBytes(result.ZipSizeBytes)})"));
            SetStatus(LocalizationService.T($"已保存备份：{name}", $"Saved backup: {name}"));
        }
        catch (Exception ex)
        {
            ShowError(LocalizationService.T("备份存档失败", "Failed to backup saves"), ex);
        }
    }

    private async void RestoreSaves_Click(object sender, RoutedEventArgs e)
    {
        if (GameLocator.IsGameRunning())
        {
            MessageBox.Show(
                LocalizationService.T(
                    "检测到《失落城堡 2》正在运行，请先关闭游戏再还原存档！",
                    "Lost Castle 2 is running. Please close the game before restoring saves."),
                LocalizationService.T("无法还原", "Cannot Restore"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        _paths.EnsureBaseDirectories();
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = LocalizationService.T("选择要还原的存档备份 (.zip)", "Select a Save Backup (.zip)"),
            Filter = "LC2 Save Backup (*.zip)|*.zip",
            InitialDirectory = _paths.SaveBackupsDir
        };
        if (dlg.ShowDialog() != true) return;

        var zipName = Path.GetFileName(dlg.FileName);
        if (MessageBox.Show(
                LocalizationService.T(
                    $"确定从以下备份还原存档吗？\n\n{zipName}\n\n• 还原前会自动先为当前存档生成一份 pre_restore 安全备份，可随时反悔。\n• 若启用了 Steam 云存档，下次启动时如提示云冲突，请选择「使用本地文件」。",
                    $"Restore saves from:\n\n{zipName}\n\n• A safety backup (pre_restore) of your current saves will be created automatically first.\n• If Steam Cloud shows a conflict on next launch, choose Local Files."),
                LocalizationService.T("确认还原存档", "Confirm Save Restore"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            SetStatus(LocalizationService.T("正在还原存档（自动创建安全备份中）…", "Restoring saves (creating safety backup)..."));
            var gameDir = _settings.GameDirectory;
            var backupsDir = _paths.SaveBackupsDir;
            var result = await Task.Run(() => SaveBackupService.RestoreBackup(dlg.FileName, backupsDir, gameDir));
            RefreshSaveBackupStatus();

            var safetyNote = !string.IsNullOrEmpty(result.SafetyBackupPath)
                ? LocalizationService.T(
                    $"\n\n还原前安全备份：{Path.GetFileName(result.SafetyBackupPath)}",
                    $"\n\nSafety backup: {Path.GetFileName(result.SafetyBackupPath)}")
                : string.Empty;

            MessageBox.Show(
                LocalizationService.T(
                    $"已成功还原 {result.RestoredFileCount} 个存档文件！{safetyNote}\n\n提示：下次启动游戏时若 Steam 提示云存档冲突，请选择「本地存档」。",
                    $"Restored {result.RestoredFileCount} save file(s)!{safetyNote}\n\nTip: If Steam Cloud prompts a conflict on next launch, select Local Files."),
                LocalizationService.T("还原完成", "Restore Complete"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            SetStatus(LocalizationService.T($"已还原存档：{zipName}", $"Restored saves: {zipName}"));
        }
        catch (Exception ex)
        {
            ShowError(LocalizationService.T("还原存档失败", "Failed to restore saves"), ex);
        }
    }

    private void OpenSaveBackups_Click(object sender, RoutedEventArgs e)
    {
        _paths.EnsureBaseDirectories();
        OpenFolder(_paths.SaveBackupsDir);
    }

    private void DisableWinHttpCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;
        _settings.DisableWinHttpOnVanilla = DisableWinHttpCheckBox.IsChecked == true;
        _settingsService.Save(_settings);
    }

    private void LaunchMode_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;
        _settings.LaunchViaSteam = LaunchSteamRadio.IsChecked == true;
        _settingsService.Save(_settings);
    }

    private void SettingsTab_Checked(object sender, RoutedEventArgs e)
    {
        if (SettingsGroupGeneral == null) return;
        SettingsGroupGeneral.Visibility = SettingsTabGeneral.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SettingsGroupGame.Visibility = SettingsTabGame.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SettingsGroupDownloads.Visibility = SettingsTabDownloads.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SettingsGroupData.Visibility = SettingsTabData.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SettingsGroupAbout.Visibility = SettingsTabAbout.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SettingsScrollViewer?.ScrollToTop();
    }

    private void OpenGitHubRepo_Click(object sender, RoutedEventArgs e) =>
        OpenUrl("https://github.com/wilfredsanders23-ops/LC2ModManager");

    private void OpenAuthorGuide_Click(object sender, RoutedEventArgs e) =>
        OpenUrl("https://github.com/wilfredsanders23-ops/LC2ModManager/blob/main/docs/MOD_AUTHOR_GUIDE.md");

    private void OpenStateDir_Click(object sender, RoutedEventArgs e)
    {
        _paths.EnsureBaseDirectories();
        OpenFolder(_paths.RootDir);
    }

    // ==================== MOD CACHE & DIAGNOSTICS (v2.7) ====================

    private void RefreshModCacheStats()
    {
        if (ModCacheStatsText == null) return;
        var (count, bytes) = ModCacheService.GetCacheStats(_paths.ModCacheDir);
        ModCacheStatsText.Text = LocalizationService.T(
            $"当前缓存：{count} 个文件，共 {ModCacheService.FormatBytes(bytes)}  ·  重装/切换方案时秒装，免重复去 N 网等待",
            $"Cached: {count} files ({ModCacheService.FormatBytes(bytes)})  ·  Reinstall instantly without re-downloading");
    }

    private void EnableModCacheToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;
        _settings.EnableModCache = EnableModCacheToggle.IsChecked == true;
        _settingsService.Save(_settings);
        SetStatus(_settings.EnableModCache
            ? LocalizationService.T("已开启本地 Mod 缓存", "Enabled local mod cache")
            : LocalizationService.T("已关闭本地 Mod 缓存", "Disabled local mod cache"));
    }

    private void OpenModCache_Click(object sender, RoutedEventArgs e)
    {
        _paths.EnsureBaseDirectories();
        OpenFolder(_paths.ModCacheDir);
    }

    private void CleanModCache_Click(object sender, RoutedEventArgs e)
    {
        var (count, bytes) = ModCacheService.GetCacheStats(_paths.ModCacheDir);
        if (count == 0)
        {
            ShowToast(LocalizationService.T("本地缓存已经是空的", "Mod cache is already empty"));
            return;
        }
        if (MessageBox.Show(
                LocalizationService.T($"确定将本地缓存中的 {count} 个文件（{ModCacheService.FormatBytes(bytes)}）移入 Windows 回收站吗？",
                    $"Move {count} cached files ({ModCacheService.FormatBytes(bytes)}) to the Windows Recycle Bin?"),
                LocalizationService.T("清理缓存", "Clear Mod Cache"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            int moved = ModCacheService.ClearCacheToRecycleBin(_paths.ModCacheDir);
            RefreshModCacheStats();
            ShowToast(LocalizationService.T($"已清理 {moved} 个缓存文件（已移入回收站）", $"Moved {moved} cached files to Recycle Bin"));
        }
        catch (Exception ex)
        {
            ShowError(LocalizationService.T("清理缓存失败", "Failed to clear cache"), ex);
        }
    }

    private void CopyDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var report = DiagnosticsService.BuildDiagnosticReport(_settings.GameDirectory, _settings, _lastCompatReport);
            Clipboard.SetText(report);
            ShowToast(LocalizationService.T("已复制诊断信息到剪贴板", "Diagnostics copied to clipboard"));
            SetStatus(LocalizationService.T("已复制环境、模组清单与最近报错日志到剪贴板", "Diagnostic report copied to clipboard"));
        }
        catch (Exception ex)
        {
            ShowError(LocalizationService.T("复制诊断信息失败", "Failed to copy diagnostics"), ex);
        }
    }

    // ==================== RIGHT-SIDE MOD DETAIL DRAWER (v2.7) ====================

    private static bool IsClickInsideButton(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is System.Windows.Controls.Primitives.ButtonBase ||
                source is System.Windows.Controls.Primitives.ToggleButton)
            {
                return true;
            }
            source = source is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }
        return false;
    }

    private void OnlineCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (IsClickInsideButton(e.OriginalSource as DependencyObject)) return;
        if (sender is not FrameworkElement fe || fe.Tag is not string cardId) return;
        var card = _renderedOnlineCards.FirstOrDefault(c => string.Equals(c.CardId, cardId, StringComparison.OrdinalIgnoreCase));
        if (card == null) return;
        OpenDetailDrawerForOnline(card);
    }

    private void InstalledCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (IsClickInsideButton(e.OriginalSource as DependencyObject)) return;
        if (sender is not FrameworkElement fe || fe.Tag is not string keyId) return;
        var card = _installedCards.FirstOrDefault(c => string.Equals(c.KeyId, keyId, StringComparison.OrdinalIgnoreCase));
        if (card == null) return;
        OpenDetailDrawerForInstalled(card);
    }

    private void OpenDetailDrawerForOnline(OnlineCardItem card)
    {
        _detailOnlineMod = card.Info;
        _detailInstalledMod = null;
        _detailData = null;
        EnsureDetailDrawerVisible();
        PopulateDetailDrawerHeader();
        _ = LoadDetailDrawerRemoteAsync(
            card.Info.IsGitHub ? null : card.Info.ModId,
            card.Info.IsGitHub ? card.Info.GitHubRepo : null,
            card.DisplaySummary);
    }

    private void OpenDetailDrawerForInstalled(InstalledCardItem card)
    {
        _detailInstalledMod = card;
        _detailOnlineMod = card.NexusModId.HasValue
            ? _onlineCatalog.FirstOrDefault(m => m.ModId == card.NexusModId.Value)
            : (!string.IsNullOrWhiteSpace(card.GitHubRepo)
                ? _gitHubCatalog.FirstOrDefault(g => string.Equals(g.GitHubRepo, card.GitHubRepo, StringComparison.OrdinalIgnoreCase))
                : null);
        _detailData = null;
        EnsureDetailDrawerVisible();
        PopulateDetailDrawerHeader();
        _ = LoadDetailDrawerRemoteAsync(
            card.NexusModId,
            string.IsNullOrWhiteSpace(card.GitHubRepo) ? null : card.GitHubRepo,
            card.DetailSummary);
    }

    private void EnsureDetailDrawerVisible()
    {
        if (ModDetailDrawer.Visibility != Visibility.Visible)
        {
            ModDetailDrawer.Visibility = Visibility.Visible;
            ModDetailSplitter.Visibility = Visibility.Visible;
            DetailSplitterCol.Width = new GridLength(6);
            DetailDrawerCol.Width = new GridLength(340, GridUnitType.Pixel);
            DetailDrawerCol.MinWidth = 300;
            DetailDrawerCol.MaxWidth = 540;
        }
    }

    private void CloseDetailDrawer_Click(object sender, RoutedEventArgs e) => CloseDetailDrawer();

    private void CloseDetailDrawer()
    {
        _detailCts?.Cancel();
        if (ModDetailDrawer == null) return;
        ModDetailDrawer.Visibility = Visibility.Collapsed;
        ModDetailSplitter.Visibility = Visibility.Collapsed;
        DetailSplitterCol.Width = new GridLength(0);
        DetailDrawerCol.MinWidth = 0;
        DetailDrawerCol.MaxWidth = double.PositiveInfinity;
        DetailDrawerCol.Width = new GridLength(0);
    }

    private void PopulateDetailDrawerHeader()
    {
        string name = string.Empty;
        string author = string.Empty;
        string version = string.Empty;
        DateTime updated = default;
        string summary = string.Empty;
        ImageSource? thumb = null;
        OnlineModInfo? metaForTags = _detailOnlineMod;

        if (_detailInstalledMod != null)
        {
            name = _detailInstalledMod.Name;
            author = _detailInstalledMod.Author;
            version = _detailInstalledMod.VersionLabel;
            updated = _detailInstalledMod.UpdatedAt;
            summary = _detailInstalledMod.DetailSummary;
            thumb = _detailInstalledMod.ThumbnailSource;
            if (_detailInstalledMod.HasUpdate && !string.IsNullOrWhiteSpace(_detailInstalledMod.LatestVersion))
            {
                DetailPrimaryBtn.Content = LocalizationService.T($"更新到 v{_detailInstalledMod.LatestVersion}", $"Update to v{_detailInstalledMod.LatestVersion}");
                DetailPrimaryBtn.IsEnabled = true;
            }
            else
            {
                DetailPrimaryBtn.Content = _detailInstalledMod.Enabled
                    ? LocalizationService.T("禁用 Mod", "Disable")
                    : LocalizationService.T("启用 Mod", "Enable");
                DetailPrimaryBtn.IsEnabled = true;
            }
            DetailWebBtn.Visibility = (_detailInstalledMod.NexusModId.HasValue || !string.IsNullOrWhiteSpace(_detailInstalledMod.GitHubRepo))
                ? Visibility.Visible
                : Visibility.Collapsed;
            DetailCopyLinkBtn.Visibility = DetailWebBtn.Visibility;
        }
        else if (_detailOnlineMod != null)
        {
            name = _detailOnlineMod.Name;
            author = _detailOnlineMod.Author;
            version = string.IsNullOrWhiteSpace(_detailOnlineMod.Version)
                ? ""
                : (_detailOnlineMod.Version.StartsWith('v') ? _detailOnlineMod.Version : $"v{_detailOnlineMod.Version}");
            updated = _detailOnlineMod.UpdatedAt;
            summary = _detailOnlineMod.IsGitHub
                ? _detailOnlineMod.Summary
                : _translationService.GetDisplaySummary(_detailOnlineMod.ModId, _detailOnlineMod.Summary, _settings.TranslateDescriptions);
            var cardId = _detailOnlineMod.IsGitHub ? "gh:" + _detailOnlineMod.GitHubRepo : "nx:" + _detailOnlineMod.ModId;
            thumb = TryGetCachedThumb(cardId);

            var onlineCard = _renderedOnlineCards.FirstOrDefault(c => string.Equals(c.CardId, cardId, StringComparison.OrdinalIgnoreCase));
            DetailPrimaryBtn.Content = onlineCard?.ActionText ?? (_detailOnlineMod.IsGitHub ? LocalizationService.T("直链安装", "Install") : LocalizationService.T("安装", "Install"));
            DetailPrimaryBtn.IsEnabled = onlineCard?.ActionEnabled ?? true;
            DetailWebBtn.Visibility = Visibility.Visible;
            DetailCopyLinkBtn.Visibility = (_detailOnlineMod.IsGitHub || _detailOnlineMod.ModId > 0)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        DetailTitleText.Text = name;
        DetailInitialLetter.Text = string.IsNullOrWhiteSpace(name) ? "M" : name.Trim()[0].ToString().ToUpperInvariant();
        DetailThumbImage.Source = thumb;

        var metaParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(author)) metaParts.Add(author);
        if (!string.IsNullOrWhiteSpace(version)) metaParts.Add(version);
        if (updated != default) metaParts.Add(updated.ToString("yyyy-MM-dd"));
        DetailMetaText.Text = string.Join("  ·  ", metaParts);

        DetailTagsPanel.Children.Clear();
        if (metaForTags != null)
        {
            foreach (var tag in ModCatalogService.GetDisplayTags(metaForTags))
            {
                bool isCoop = tag.Contains("联机安全") || tag.Contains("Co-op");
                DetailTagsPanel.Children.Add(new Border
                {
                    Background = isCoop
                        ? new SolidColorBrush(Color.FromRgb(0x13, 0x2B, 0x23))
                        : new SolidColorBrush(Color.FromRgb(0x21, 0x2B, 0x3E)),
                    BorderBrush = isCoop
                        ? new SolidColorBrush(Color.FromRgb(0x25, 0x5A, 0x47))
                        : new SolidColorBrush(Color.FromRgb(0x32, 0x42, 0x5E)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(8, 2, 8, 2),
                    Margin = new Thickness(0, 0, 5, 4),
                    Child = new TextBlock
                    {
                        Text = tag,
                        FontSize = 10.5,
                        Foreground = isCoop
                            ? new SolidColorBrush(Color.FromRgb(0x8B, 0xEA, 0xC4))
                            : new SolidColorBrush(Color.FromRgb(0xB8, 0xC9, 0xE6))
                    }
                });
            }
        }

        if (!string.IsNullOrWhiteSpace(summary))
        {
            DetailSummaryText.Text = summary;
            DetailSummaryCard.Visibility = Visibility.Visible;
        }
        else
        {
            DetailSummaryCard.Visibility = Visibility.Collapsed;
        }

        DetailFullTextBox.Text = summary;
        RenderDetailTabContent();
    }

    private async Task LoadDetailDrawerRemoteAsync(int? nexusModId, string? gitHubRepo, string? fallbackSummary)
    {
        _detailCts?.Cancel();
        _detailCts = new CancellationTokenSource();
        var ct = _detailCts.Token;

        if (!nexusModId.HasValue && string.IsNullOrWhiteSpace(gitHubRepo))
        {
            DetailLoadingText.Visibility = Visibility.Collapsed;
            RenderDetailTabContent();
            return;
        }

        DetailLoadingText.Text = LocalizationService.T("正在拉取详情与更新日志…", "Loading README & changelog…");
        DetailLoadingText.Visibility = Visibility.Visible;
        try
        {
            var data = await ModDetailService.FetchDetailAsync(nexusModId, gitHubRepo, fallbackSummary, ct);
            if (ct.IsCancellationRequested) return;
            _detailData = data;
            DetailLoadingText.Visibility = Visibility.Collapsed;
            RenderDetailTabContent();
        }
        catch
        {
            if (!ct.IsCancellationRequested) DetailLoadingText.Visibility = Visibility.Collapsed;
        }
    }

    private void DetailTab_Changed(object sender, RoutedEventArgs e)
    {
        if (DetailReadmePanel == null) return;
        RenderDetailTabContent();
    }

    private void RenderDetailTabContent()
    {
        if (DetailReadmePanel == null) return;
        DetailReadmePanel.Visibility = DetailTabReadme.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DetailChangelogPanel.Visibility = DetailTabChangelog.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DetailDepsPanel.Visibility = DetailTabDeps.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (DetailTabReadme.IsChecked == true)
        {
            var full = _detailData?.FullDescription;
            DetailFullTextBox.Text = !string.IsNullOrWhiteSpace(full)
                ? full
                : (DetailSummaryCard.Visibility == Visibility.Visible
                    ? LocalizationService.T("（暂无更多远程介绍）", "(No additional remote description)")
                    : LocalizationService.T("（暂无简介）", "(No description)"));
        }
        else if (DetailTabChangelog.IsChecked == true)
        {
            RenderDetailChangelog();
        }
        else if (DetailTabDeps.IsChecked == true)
        {
            RenderDetailDependencies();
        }
    }

    private void RenderDetailChangelog()
    {
        DetailChangelogPanel.Children.Clear();
        var logs = _detailData?.Changelogs;
        if (logs == null || logs.Count == 0)
        {
            DetailChangelogPanel.Children.Add(new TextBlock
            {
                Text = LocalizationService.T("暂无远程更新日志记录。", "No changelog entries available."),
                FontSize = 12,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(0, 4, 0, 0)
            });
            return;
        }

        foreach (var entry in logs)
        {
            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x22, 0x32)),
                BorderBrush = (Brush)FindResource("BorderBrushDark"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var sp = new StackPanel();
            var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            var dateTb = new TextBlock { Text = entry.DateText, FontSize = 11, Foreground = (Brush)FindResource("TextMutedBrush"), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(dateTb, Dock.Right);
            hdr.Children.Add(dateTb);
            hdr.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x23, 0x34, 0x52)),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 1, 7, 1),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = entry.Version, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0xA4, 0xC8, 0xFF)) }
            });
            sp.Children.Add(hdr);
            sp.Children.Add(new TextBlock
            {
                Text = entry.Notes,
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(0xC6, 0xD1, 0xE3)),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18
            });
            card.Child = sp;
            DetailChangelogPanel.Children.Add(card);
        }
    }

    private void RenderDetailDependencies()
    {
        DetailDepsPanel.Children.Clear();
        int? modId = _detailInstalledMod?.NexusModId ?? (_detailOnlineMod != null && !_detailOnlineMod.IsGitHub ? _detailOnlineMod.ModId : null);
        string? ghRepo = !string.IsNullOrWhiteSpace(_detailInstalledMod?.GitHubRepo)
            ? _detailInstalledMod!.GitHubRepo
            : (_detailOnlineMod?.IsGitHub == true ? _detailOnlineMod.GitHubRepo : null);

        string? pluginPath = null;
        if (_detailInstalledMod?.ManualPlugin != null) pluginPath = _detailInstalledMod.ManualPlugin.FullPath;
        else if (_detailInstalledMod?.TrackedRecord != null && _detailInstalledMod.TrackedRecord.PluginKeys.Count > 0)
        {
            var firstKey = _detailInstalledMod.TrackedRecord.PluginKeys[0].Replace('/', Path.DirectorySeparatorChar);
            var candidate = Path.Combine(PluginManagerService.GetPluginsDir(_settings.GameDirectory), firstKey);
            if (File.Exists(candidate)) pluginPath = candidate;
            else if (File.Exists(candidate + ".disabled")) pluginPath = candidate + ".disabled";
        }

        var deps = ModCatalogService.GetKnownDependencies(modId, ghRepo, pluginPath, _settings.GameDirectory, _settings, _onlineCatalog);
        foreach (var dep in deps)
        {
            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x22, 0x32)),
                BorderBrush = dep.IsInstalled
                    ? new SolidColorBrush(Color.FromRgb(0x26, 0x52, 0x42))
                    : (dep.IsOptionalOrExternal ? (Brush)FindResource("BorderBrushDark") : new SolidColorBrush(Color.FromRgb(0x5E, 0x45, 0x1D))),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 8, Height = 8,
                Fill = dep.IsInstalled ? DotVanillaBrush : (dep.IsOptionalOrExternal ? SwitchOffTextBrush : DotWarnBrush),
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            titleRow.Children.Add(new TextBlock { Text = dep.Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("TextPrimaryBrush"), TextWrapping = TextWrapping.Wrap });
            left.Children.Add(titleRow);
            left.Children.Add(new TextBlock { Text = dep.Detail, FontSize = 11.2, Foreground = (Brush)FindResource("TextMutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(15, 3, 0, 0) });
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            if (dep.IsInstalled)
            {
                var ok = new TextBlock
                {
                    Text = LocalizationService.T("已就绪 ✓", "Ready ✓"),
                    FontSize = 11.2,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = SwitchOnTextBrush,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(ok, 1);
                grid.Children.Add(ok);
            }
            else if (dep.ActionTargetType != "None")
            {
                var goBtn = new Button
                {
                    Content = LocalizationService.T("去安装", "Install"),
                    Style = (Style)FindResource("PrimaryButton"),
                    FontSize = 11.2,
                    Padding = new Thickness(10, 4, 10, 4),
                    VerticalAlignment = VerticalAlignment.Center
                };
                goBtn.Click += async (_, _) =>
                {
                    if (dep.ActionTargetType == "BepInEx") InstallLatestBepInEx_Click(goBtn, new RoutedEventArgs());
                    else if (dep.ActionTargetType == "Nexus" && int.TryParse(dep.ActionTarget, out int id))
                    {
                        var target = _onlineCatalog.FirstOrDefault(m => m.ModId == id);
                        if (target != null) await StartInstallOrUpdateModAsync(target);
                    }
                    else if (dep.ActionTargetType == "GitHub")
                    {
                        await InstallOrUpdateGitHubModAsync(dep.ActionTarget);
                    }
                };
                Grid.SetColumn(goBtn, 1);
                grid.Children.Add(goBtn);
            }

            card.Child = grid;
            DetailDepsPanel.Children.Add(card);
        }
    }

    private async void DetailPrimaryAction_Click(object sender, RoutedEventArgs e)
    {
        if (_detailInstalledMod != null)
        {
            if (_detailInstalledMod.HasUpdate)
            {
                if (_detailInstalledMod.NexusModId.HasValue)
                {
                    var info = _onlineCatalog.FirstOrDefault(m => m.ModId == _detailInstalledMod.NexusModId.Value);
                    if (info != null) await StartInstallOrUpdateModAsync(info);
                }
                else if (!string.IsNullOrWhiteSpace(_detailInstalledMod.GitHubRepo))
                {
                    await InstallOrUpdateGitHubModAsync(_detailInstalledMod.GitHubRepo);
                }
            }
            else
            {
                bool nextEnabled = !_detailInstalledMod.Enabled;
                if (_detailInstalledMod.TrackedRecord != null)
                    PluginManagerService.SetTrackedModEnabled(_detailInstalledMod.TrackedRecord, _settings.GameDirectory, nextEnabled);
                else if (_detailInstalledMod.ManualPlugin != null)
                    PluginManagerService.SetPluginEnabled(_detailInstalledMod.ManualPlugin, nextEnabled);
                if (_activePreset != null)
                {
                    PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, _activePreset);
                    _settingsService.Save(_settings);
                }
                RefreshInstalledView();
                var updated = _installedCards.FirstOrDefault(c => c.KeyId == _detailInstalledMod.KeyId);
                if (updated != null) _detailInstalledMod = updated;
                PopulateDetailDrawerHeader();
            }
            return;
        }

        if (_detailOnlineMod != null)
        {
            if (_detailOnlineMod.IsGitHub) await InstallOrUpdateGitHubModAsync(_detailOnlineMod.GitHubRepo, _detailOnlineMod);
            else await StartInstallOrUpdateModAsync(_detailOnlineMod);
        }
    }

    private void DetailWebAction_Click(object sender, RoutedEventArgs e)
    {
        int? modId = _detailInstalledMod?.NexusModId ?? (_detailOnlineMod != null && !_detailOnlineMod.IsGitHub ? _detailOnlineMod.ModId : null);
        string? ghRepo = !string.IsNullOrWhiteSpace(_detailInstalledMod?.GitHubRepo)
            ? _detailInstalledMod!.GitHubRepo
            : (_detailOnlineMod?.IsGitHub == true ? _detailOnlineMod.GitHubRepo : null);

        if (!string.IsNullOrWhiteSpace(ghRepo))
        {
            OpenUrl(_detailOnlineMod?.ReleaseHtmlUrl is { Length: > 0 } u ? u : GitHubModService.GetRepoUrl(ghRepo));
        }
        else if (modId.HasValue)
        {
            OpenUrl(NexusModsService.GetModPageUrl(modId.Value));
        }
    }

    private void DetailCopyLink_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            int? modId = _detailInstalledMod?.NexusModId ?? (_detailOnlineMod != null && !_detailOnlineMod.IsGitHub ? _detailOnlineMod.ModId : null);
            string? ghRepo = !string.IsNullOrWhiteSpace(_detailInstalledMod?.GitHubRepo)
                ? _detailInstalledMod!.GitHubRepo
                : (_detailOnlineMod?.IsGitHub == true ? _detailOnlineMod.GitHubRepo : null);

            string? link = !string.IsNullOrWhiteSpace(ghRepo)
                ? Lc2ProtocolService.BuildGitHubInstallLink(ghRepo)
                : (modId.HasValue && modId.Value > 0 ? Lc2ProtocolService.BuildNexusInstallLink(modId.Value) : null);

            if (string.IsNullOrWhiteSpace(link)) return;
            Clipboard.SetText(link);
            ShowToast(LocalizationService.T($"已复制一键安装链接：{link}", $"Copied one-click link: {link}"));
        }
        catch (Exception ex)
        {
            ShowError(LocalizationService.T("复制链接失败", "Failed to copy link"), ex);
        }
    }

    // ==================== HELPERS ====================

    private static void OpenFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!Directory.Exists(path)) { MessageBox.Show($"目录不存在：{path}", "提示", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    private static void OpenUrl(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    private void ShowError(string title, Exception ex)
    {
        SetStatus($"{title}：{ex.Message}");
        MessageBox.Show(ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
