using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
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
    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public string KeyId { get; init; } = string.Empty;
    public int? NexusModId { get; init; }
    public string GitHubRepo { get; init; } = string.Empty;
    public InstalledModRecord? TrackedRecord { get; init; }
    public PluginModItem? ManualPlugin { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Version { get; init; } = "1.0.0";
    public string VersionLabel => MainWindow.FormatVersionBadge(Version);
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
    public string DownloadsToolTip => LocalizationService.T($"下载量：{Downloads:N0} 次", $"Downloads: {Downloads:N0}");
    public double DownloadHeatWidth => CardMetricsHelper.ComputeHeatWidth(Downloads, MaxCatalogDownloads);
    public Visibility EndorsementsVisibility => NexusModId.HasValue && (Endorsements > 0 || Downloads > 0) ? Visibility.Visible : Visibility.Collapsed;
    public string EndorsementsText => CardMetricsHelper.FormatCount(Endorsements);
    public string EndorsementsToolTip => LocalizationService.T($"点赞 / 推荐：{Endorsements:N0}", $"Endorsements: {Endorsements:N0}");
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
    private string _hoverDescription = string.Empty;
    public string HoverDescription
    {
        get => _hoverDescription;
        set
        {
            if (string.Equals(_hoverDescription, value, StringComparison.Ordinal)) return;
            _hoverDescription = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HoverDescription)));
        }
    }
    public string HoverOriginalLine => OriginalSummaryLine;
    public Visibility HoverOriginalVisibility => OriginalSummaryVisibility;
    public string HoverFooterHint => LocalizationService.T("点击卡片可展开右侧完整详情 / README", "Click card to open full details / README");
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
    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public bool IsInstalledUpToDate { get; init; }

    public string CardId { get; init; } = string.Empty;
    public int ModId { get; init; }
    public OnlineModInfo Info { get; init; } = new();
    public int MaxCatalogDownloads { get; init; } = 1;
    public string Name => Info.Name;
    public string DisplaySummary { get; init; } = string.Empty;
    public string Summary => string.IsNullOrWhiteSpace(DisplaySummary) ? "（暂无简介）" : DisplaySummary;
    private string _hoverDescription = string.Empty;
    public string HoverDescription
    {
        get => _hoverDescription;
        set
        {
            if (string.Equals(_hoverDescription, value, StringComparison.Ordinal)) return;
            _hoverDescription = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HoverDescription)));
        }
    }
    public string HoverOriginalLine { get; init; } = string.Empty;
    public Visibility HoverOriginalVisibility => string.IsNullOrWhiteSpace(HoverOriginalLine) ? Visibility.Collapsed : Visibility.Visible;
    public string HoverFooterHint => LocalizationService.T("点击卡片可展开右侧完整详情 / README", "Click card to open full details / README");
    public string VersionLabel => MainWindow.FormatVersionBadge(Info.Version);
    public Visibility VersionBadgeVisibility => string.IsNullOrWhiteSpace(VersionLabel) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility GitHubBadgeVisibility => Info.IsGitHub ? Visibility.Visible : Visibility.Collapsed;
    public string GitHubBadgeToolTip => LocalizationService.T("来自 GitHub Release（免登录直下）", "From GitHub Releases (no login required)");
    public string InitialLetter => string.IsNullOrWhiteSpace(Info.Name) ? "M" : Info.Name.Trim()[0].ToString().ToUpperInvariant();

    public string AuthorName => Info.Author;
    public Visibility AuthorVisibility => string.IsNullOrWhiteSpace(Info.Author) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility DownloadsVisibility => Info.Downloads > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string DownloadsText => CardMetricsHelper.FormatCount(Info.Downloads);
    public string DownloadsToolTip => LocalizationService.T($"下载量：{Info.Downloads:N0} 次（蓝条为对数热度比例）", $"Downloads: {Info.Downloads:N0} (blue bar = log-scale download popularity)");
    public double DownloadHeatWidth => CardMetricsHelper.ComputeHeatWidth(Info.Downloads, MaxCatalogDownloads);
    public Visibility NexusEndorsementsVisibility => !Info.IsGitHub ? Visibility.Visible : Visibility.Collapsed;
    public Visibility GitHubStarsVisibility => Info.IsGitHub && Info.HasGitHubStars && Info.Endorsements > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility EndorsementsVisibility => (NexusEndorsementsVisibility == Visibility.Visible || GitHubStarsVisibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
    public string EndorsementsText => CardMetricsHelper.FormatCount(Info.Endorsements);
    public string EndorsementsToolTip => Info.IsGitHub
        ? LocalizationService.T($"GitHub Stars：{Info.Endorsements:N0}", $"GitHub Stars: {Info.Endorsements:N0}")
        : LocalizationService.T($"点赞 / 推荐：{Info.Endorsements:N0}", $"Endorsements: {Info.Endorsements:N0}");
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

public sealed class CfgFileListItem : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private bool _isDirty;

    public CfgDocument Document { get; init; } = new();
    public string FriendlyTitle { get; init; } = string.Empty;
    public string FileName => Document.FileName;
    public DateTime LastModified => Document.LastModified;
    public string ModifiedShortText => Document.LastModified == default ? "" : Document.LastModified.ToString("MM-dd");

    public bool IsDirty
    {
        get => _isDirty;
        set
        {
            if (_isDirty == value) return;
            _isDirty = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsDirty)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DirtyVisibility)));
        }
    }

    public Visibility DirtyVisibility => _isDirty ? Visibility.Visible : Visibility.Collapsed;
}

public sealed class LogViewItem
{
    public int LineNumber { get; init; }
    public string Text { get; init; } = string.Empty;
    public Brush ColorBrush { get; init; } = Brushes.LightGray;
    public TextWrapping WrapMode { get; init; } = TextWrapping.NoWrap;
}

public partial class MainWindow : Window
{
    private readonly AppPaths _paths;
    private readonly SettingsService _settingsService;
    private readonly ModTranslationService _translationService;
    private readonly DownloadWatcherService _downloadWatcher = new();
    private readonly CancellationTokenSource _ipcCts = new();
    private readonly bool _isUiDumpMode;
    private readonly string? _uiDumpOutputDir;
    private readonly HashSet<string> _expandedKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _hoverDetailFetching = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageSource> _thumbMemoryCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Text, double Percent)> _activeBgDownloads = new();
    private readonly DispatcherTimer _toastTimer = new();
    private readonly DispatcherTimer _autoCheckTimer = new();
    private NexusWebDialog? _visibleWebDialog;
    private CancellationTokenSource? _onlineThumbCts;
    private CancellationTokenSource? _installedThumbCts;
    private bool _isOpeningInstallDialog;
    private bool _isCheckingUpdates;
    private OnlineModCategory _activeOnlineCategory = OnlineModCategory.All;
    private bool _onlineSortAscending;
    private bool _installedSortAscending;
    private bool _isActiveCfgDirty;
    private bool _suppressCfgEvents;
    private bool _suppressCfgSelectionGuard;
    private readonly HashSet<string> _collapsedCfgSections = new(StringComparer.OrdinalIgnoreCase);
    private OnlineModInfo? _detailOnlineMod;
    private InstalledCardItem? _detailInstalledMod;
    private string? _selectedInstalledKeyId;
    private string? _selectedOnlineCardId;
    private ModDetailData? _detailData;
    private CancellationTokenSource? _detailCts;
    private List<CfgFileListItem> _cfgFileItems = new();
    private CfgFileListItem? _lastSelectedCfgItem;
    private Dictionary<CfgEntry, string> _cfgOriginalValues = new();

    private AppSettings _settings = new();
    private ModPreset? _activePreset;
    private bool _suppressPresetSelection;
    private bool _suppressSettingsEvents;
    private bool _isVanillaModeActive;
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
    private bool _isLoadingGitHubCatalog;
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

    public MainWindow() : this(null, null) { }

    public MainWindow(string? initialUri, string? uiDumpOutputDir = null)
    {
        InitializeComponent();
        _uiDumpOutputDir = uiDumpOutputDir;
        _isUiDumpMode = !string.IsNullOrWhiteSpace(uiDumpOutputDir);
        if (!_isUiDumpMode)
        {
            DarkTitleBarHelper.EnableDarkTitleBar(this);
        }

        _paths = new AppPaths();
        _paths.EnsureBaseDirectories();
        _settingsService = new SettingsService(_paths, readOnly: _isUiDumpMode);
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
            try { _visibleWebDialog?.Close(); } catch { }
            _visibleWebDialog = null;
            _toastTimer.Stop();
            _autoCheckTimer.Stop();
            _downloadWatcher.Dispose();
            _ipcCts.Cancel();
            _onlineThumbCts?.Cancel();
            _installedThumbCts?.Cancel();
            _detailCts?.Cancel();
        };

        LoadInitialState();
        if (!_isUiDumpMode)
        {
            NxmProtocolService.StartPipeListener(url => Dispatcher.Invoke(() => _ = HandleIncomingUriAsync(url)), _ipcCts.Token);
        }

        Loaded += async (_, _) =>
        {
            if (_isUiDumpMode)
            {
                await RunSilentUiDumpAsync(_uiDumpOutputDir!);
                return;
            }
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
        SelectUiLanguageCombo(_settings.UiLanguage);
        SettingsTranslateDescCheck.IsChecked = _settings.TranslateDescriptions;
        LangTranslateDescToggle.IsChecked = _settings.TranslateDescriptions;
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
        if (!_isUiDumpMode)
        {
            ConfigureAutoCheckTimer();
            RestartDownloadWatcher();
        }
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

    private void UiLanguageCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSettingsEvents || FooterVersionText == null || UiLanguageCombo?.SelectedItem is not ComboBoxItem item) return;
        ApplySelectedLanguage(item.Tag?.ToString() ?? "zh-CN");
    }

    private void LangGlobeBtn_Click(object sender, RoutedEventArgs e)
    {
        LangPopoverPopup.IsOpen = !LangPopoverPopup.IsOpen;
    }

    private void LangOptZh_Click(object sender, RoutedEventArgs e)
    {
        LangPopoverPopup.IsOpen = false;
        ApplySelectedLanguage("zh-CN");
    }

    private void LangOptEn_Click(object sender, RoutedEventArgs e)
    {
        LangPopoverPopup.IsOpen = false;
        ApplySelectedLanguage("en-US");
    }

    private void LangTranslateDescToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;
        ApplyTranslateDescriptions(LangTranslateDescToggle.IsChecked == true);
    }

    private void SettingsTranslateDesc_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents || FooterVersionText == null) return;
        ApplyTranslateDescriptions(SettingsTranslateDescCheck.IsChecked == true);
    }

    private void ApplyTranslateDescriptions(bool enabled)
    {
        _settings.TranslateDescriptions = enabled;
        _settingsService.Save(_settings);

        _suppressSettingsEvents = true;
        SettingsTranslateDescCheck.IsChecked = enabled;
        LangTranslateDescToggle.IsChecked = enabled;
        _suppressSettingsEvents = false;

        ApplyLocalizedGitHubSummaries();
        UpdateBepInExOnlineCard();
        RefreshInstalledView();
        RenderOnlineList();
        ApplyCfgFileFilter();
        RenderActiveCfg();
        if (ModDetailDrawer.Visibility == Visibility.Visible)
        {
            PopulateDetailDrawerHeader();
            RenderDetailTabContent();
        }

        if (enabled)
        {
            if (_onlineCatalog.Count > 0) _ = TranslateMissingCatalogSummariesAsync(_onlineCatalog);
            if (_activeCfg != null) _ = TranslateMissingCfgDescriptionsAsync(_activeCfg);
        }

        SetStatus(enabled
            ? LocalizationService.T("已开启模组简介与配置描述字段汉化", "Description translation enabled")
            : LocalizationService.T("已关闭描述字段汉化，显示原文", "Description translation disabled (showing originals)"));
    }

    private void ApplySelectedLanguage(string tag)
    {
        _settings.UiLanguage = tag;
        LocalizationService.SetLanguage(tag);
        _settings.TranslateDescriptions = !LocalizationService.IsEnglish;
        _settingsService.Save(_settings);

        _suppressSettingsEvents = true;
        SelectUiLanguageCombo(tag);
        SettingsTranslateDescCheck.IsChecked = _settings.TranslateDescriptions;
        LangTranslateDescToggle.IsChecked = _settings.TranslateDescriptions;
        _suppressSettingsEvents = false;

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

        if (_settings.TranslateDescriptions)
        {
            if (_onlineCatalog.Count > 0) _ = TranslateMissingCatalogSummariesAsync(_onlineCatalog);
            if (_activeCfg != null) _ = TranslateMissingCfgDescriptionsAsync(_activeCfg);
        }

        SetStatus(LocalizationService.T("已切换为简体中文（全界面 + 模组/配置汉化）", "Switched to English (Full UI + original descriptions)"));
    }

    private void ApplyUiLanguage()
    {
        Title = "LC2 Mod Manager";
        PresetHeaderText.Text = LocalizationService.T("方案", "Profile");
        PresetHeaderText.ToolTip = LocalizationService.T("仅保存当前 Mod 勾选清单", "Saves enabled mod list only");
        PresetNewBtn.ToolTip = LocalizationService.T("新建方案", "New Profile");
        PresetCloneBtn.ToolTip = LocalizationService.T("克隆当前方案（勾选改动会自动保存）", "Clone Profile (changes auto-save)");
        PresetRenameBtn.ToolTip = LocalizationService.T("重命名当前方案", "Rename Profile");
        PresetMoreBtn.ToolTip = LocalizationService.T("导出、导入或删除方案", "Export, Import, or Delete");
        ExportPresetLabel.Text = LocalizationService.T("导出 / 分享方案", "Export / Share");
        ImportPresetLabel.Text = LocalizationService.T("导入方案", "Import Profile");
        PresetDeleteLabel.Text = LocalizationService.T("删除当前方案", "Delete Profile");
        UpdateLaunchSplitVisuals();
        RogueWarningText.Text = LocalizationService.T(
            "⚠ 检测到根目录存在 winmm.dll，可能来自其他第三方补丁并导致冲突。",
            "⚠ Detected winmm.dll in game root — may conflict with BepInEx.");

        NavInstalledLabel.Text = LocalizationService.T("已安装", "Installed");
        NavOnlineLabel.Text = LocalizationService.T("在线商店", "Online");
        NavConfigLabel.Text = LocalizationService.T("Config 编辑器", "Config Editor");
        NavLogsLabel.Text = LocalizationService.T("日志排查", "Log Viewer");
        NavSettingsLabel.Text = LocalizationService.T("设置", "Settings");
        NavHelpLabel.Text = LocalizationService.T("帮助", "Help");

        // Installed view
        InstalledHeaderTitle.Text = LocalizationService.T("已安装 Mod", "Installed Mods");
        EnableAllModsBtn.ToolTip = LocalizationService.T(
            "全部启用\n启用当前列表中所有已安装 Mod",
            "Enable All\nEnable all installed mods");
        DisableAllModsBtn.ToolTip = LocalizationService.T(
            "全部禁用\n一键停用所有已安装 Mod（保留文件不卸载）",
            "Disable All\nDisable all installed mods without uninstalling");
        CompatCheckBtn.ToolTip = LocalizationService.T(
            "兼容性检测\n检测依赖缺失、已知冲突、IL2CPP 兼容与运行日志报错",
            "Compatibility Check\nScan missing deps, conflicts, IL2CPP issues & runtime log errors");
        ImportModBtn.ToolTip = LocalizationService.T(
            "导入本地 Mod / 框架\n点击选择，或直接拖入 .zip / .rar / .7z / .dll 自动安装或更新\n也可在左侧「在线商店」一键安装 BepInEx 6 与 Mod",
            "Import Local Mod / Framework\nClick to pick, or drag & drop .zip / .rar / .7z / .dll into this window\nOr install BepInEx 6 & mods from the Online Store");
        OpenPluginsBtn.ToolTip = LocalizationService.T(
            "打开 plugins 目录\n在资源管理器中查看 BepInEx\\plugins 文件夹",
            "Open plugins Folder\nReveal BepInEx\\plugins in File Explorer");
        RefreshInstalledBtn.ToolTip = LocalizationService.T(
            "刷新并检查更新\n重新扫描本地插件并后台检测 Mod / BepInEx 更新与兼容性",
            "Refresh & Check Updates\nRescan local plugins and quietly check updates & compatibility");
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
        UpdateAllBtn.Content = LocalizationService.T("全部更新", "Update All");
        DragDropOverlayText.Text = LocalizationService.T(
            "松开鼠标即可导入并安装 / 更新 .zip · .rar · .7z · .dll",
            "Release to import and install / update .zip · .rar · .7z · .dll");

        // Online view
        OnlineHeaderTitle.Text = LocalizationService.T("在线商店", "Online");
        BepInExPinnedTagText.Text = LocalizationService.T("必需框架", "Required");
        AddGitHubBtn.ToolTip = LocalizationService.T(
            "添加 GitHub 仓库\n粘贴任意 owner/repo 链接到在线商店，支持免登录直链安装与自动查更新",
            "Add GitHub Repository\nPaste any owner/repo link to install directly without login & track updates");
        LoginNexusBtn.ToolTip = LocalizationService.T(
            "登录 Nexus Mods\n打开软件内置登录窗口，保存登录状态以便直接下载 Nexus 模组",
            "Sign in to Nexus Mods\nOpen the built-in login window to download mods from Nexus");
        RefreshOnlineBtn.ToolTip = LocalizationService.T(
            "刷新在线商店\n重新拉取 Nexus Mods 与 GitHub 最新模组列表、版本与封面",
            "Refresh Online Store\nReload the latest Nexus Mods & GitHub catalog, versions, and covers");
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
        HideStaleModsCheck.Content = LocalizationService.T("隐藏较旧（>90天）", "Hide Stale (>90d)");
        OnlineFiltersBtnText.Text = LocalizationService.T("筛选", "Filters");
        OnlineFiltersPopupTitle.Text = LocalizationService.T("快捷过滤", "Quick Filters");
        UpdateOnlineFiltersBadge();

        // Detail drawer
        DetailTabReadme.Content = LocalizationService.T("简介 / README", "README");
        DetailTabChangelog.Content = LocalizationService.T("更新日志", "Changelog");
        DetailTabDeps.Content = LocalizationService.T("前置依赖", "Dependencies");
        DetailWebBtnText.Text = LocalizationService.T("打开网页", "Web Page");
        DetailCopyLinkBtn.Content = LocalizationService.T("复制链接", "Copy Link");
        DetailCopyLinkBtn.ToolTip = LocalizationService.T("复制 lc2mm:// 一键安装链接", "Copy lc2mm:// one-click install link");

        // Config view
        ConfigHeaderTitle.Text = LocalizationService.T("Config 编辑器", "Config Editor");
        CfgSearchBox.Tag = LocalizationService.T("搜索配置项 / 分类...", "Search keys / sections...");
        CfgRefreshBtn.ToolTip = LocalizationService.T("刷新配置列表", "Refresh Config List");
        CfgMoreBtn.ToolTip = LocalizationService.T("更多操作（记事本 / 恢复默认 / 删除）", "More Actions (Notepad / Reset All / Delete)");
        CfgResetAllLabel.Text = LocalizationService.T("全部恢复默认", "Reset All to Defaults");
        CfgDeleteLabel.Text = LocalizationService.T("删除配置（移入回收站）", "Delete Config (Recycle Bin)");
        CfgNotepadLabel.Text = LocalizationService.T("在记事本中打开", "Open in Notepad");
        UpdateSaveButtonDirtyStyle();
        CfgOpenDirBtn.Content = LocalizationService.T("打开配置目录", "Open Config Folder");
        CfgFileFilterBox.Tag = LocalizationService.T("筛选配置...", "Filter .cfg...");
        SetComboItemText(CfgFileSortCombo, 0, LocalizationService.T("最近修改", "Modified"));
        SetComboItemText(CfgFileSortCombo, 1, LocalizationService.T("按名称", "Name"));

        // Logs view
        LogsHeaderTitle.Text = LocalizationService.T("日志排查", "Log Viewer");
        CopyDiagnosticsLogBtn.Content = LocalizationService.T("复制诊断信息", "Copy Diagnostics");
        LogsRefreshBtn.Content = LocalizationService.T("刷新", "Refresh");
        LogsOpenDirBtn.Content = LocalizationService.T("打开日志目录", "Open Logs");
        LogWrapCheck.Content = LocalizationService.T("自动换行", "Wrap");
        LogScrollBottomBtn.Content = LocalizationService.T("滚到底部", "Bottom");
        LogErrorPillBtn.ToolTip = LocalizationService.T("点击快捷切换仅看 Error / Fatal", "Click to filter Error / Fatal");
        LogWarnPillBtn.ToolTip = LocalizationService.T("点击快捷切换查看 Warning 及以上", "Click to filter Warning+");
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
        LaunchSteamRadio.Content = LocalizationService.T("通过 Steam 启动（推荐，完整支持 Steam 联机与成就）", "Launch via Steam (Recommended, full Steam co-op & achievements)");
        SetFormattedContent(LaunchDirectRadio, LocalizationService.T("直接启动 `LostCastle2.exe`", "Launch `LostCastle2.exe` directly"));
        SettingsVanillaTitle.Text = LocalizationService.T("原版启动选项", "Vanilla Launch Options");
        SetFormattedContent(DisableWinHttpCheckBox, LocalizationService.T("纯净原版启动时，同时将 `winhttp.dll` 临时改名为 `winhttp.dll.disabled`（更彻底屏蔽代理加载）", "When launching Vanilla, also rename `winhttp.dll` to `winhttp.dll.disabled` (stricter proxy bypass)"));
        SetFormattedHelpText(SettingsProtocolTitle, LocalizationService.T("协议关联（`nxm://` & `lc2mm://`）", "Protocol Links (`nxm://` & `lc2mm://`)"));
        SettingsProtocolDesc.Text = LocalizationService.T(
            "均为纯本机当前用户注册表项（HKCU），无需管理员权限，也不依赖任何第三方服务器。",
            "Pure local current-user (HKCU) protocol handlers — no admin rights or external server required.");
        BrowseDownloadsDirBtn.Content = LocalizationService.T("更改目录", "Change Folder");
        SetFormattedHelpText(NexusApiKeyLabel, LocalizationService.T(
            "Nexus Personal API Key（可选：免费账号配 `nxm://` 可从网页直接推送给本软件；Premium 会员可全自动一键直链下载）",
            "Nexus Personal API Key (optional: free accounts use `nxm://` links; Premium enables direct downloads)"));
        NexusApiKeyTextBox.Tag = LocalizationService.T("粘贴你的 Nexus Personal API Key...", "Paste your Nexus Personal API Key...");
        ValidateApiKeyBtn.Content = LocalizationService.T("保存并验证", "Save & Verify");
        GetApiKeyBtn.Content = LocalizationService.T("获取 API Key", "Get API Key");
        RegisterNxmBtn.Content = LocalizationService.T("注册 nxm:// 协议", "Register nxm://");
        UnregisterNxmBtn.Content = LocalizationService.T("取消注册", "Unregister");
        SettingsOpenGitHubRepoBtn.Content = LocalizationService.T("打开 GitHub 仓库", "Open GitHub Repo");
        SettingsOpenAuthorGuideBtn.Content = LocalizationService.T("Mod 作者接入指南", "Mod Author Guide");
        SettingsGameDirTitle.Text = LocalizationService.T("游戏安装目录", "Game Directory");
        SetFormattedHelpText(SettingsGameDirDesc, LocalizationService.T(
            "必须包含 `LostCastle2.exe`。管理器直接读写该目录下的 `doorstop_config.ini` 与 `BepInEx` 文件夹。",
            "Must contain `LostCastle2.exe`. Reads/writes `doorstop_config.ini` and `BepInEx` directly."));
        SettingsAutoDetectBtn.Content = LocalizationService.T("自动检测", "Auto-Detect");
        SettingsBrowseBtn.Content = LocalizationService.T("浏览选择", "Browse");
        SettingsOpenGameBtn.Content = LocalizationService.T("打开目录", "Open Folder");
        SettingsBepTitle.Text = LocalizationService.T("BepInEx 6 (IL2CPP) 框架", "BepInEx 6 (IL2CPP) Framework");
        SettingsBepModeTitle.Text = LocalizationService.T("Mod 加载总开关", "Mod Loader Switch");
        OnlineEmptyAddGitHubBtn.Content = LocalizationService.T("+ 添加 GitHub 仓库", "+ Add GitHub Repo");
        OnlineEmptyResetBtn.Content = LocalizationService.T("清除筛选", "Clear Filters");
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
        SetFormattedContent(AutoLinkManualCheckBox, LocalizationService.T(
            "自动识别并关联手动放入 `BepInEx\\plugins` 的 `.dll` 到 Nexus Mods（支持自动查更新、封面与汉化）",
            "Auto-link manually placed `.dll` plugins in `BepInEx\\plugins` to Nexus Mods for update checks & covers"));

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
        SettingsAboutVersionText.Text = AppInfo.ShortVersion;
        SettingsAboutSubTag.Text = LocalizationService.T("失落城堡 2 社区模组管理器", "Community Mod Manager for Lost Castle 2");
        SetFormattedHelpText(SettingsAboutBody, LocalizationService.T(
            $"LC2 Mod Manager {AppInfo.ShortVersion} · 非商用源码公开协议（禁止商用 · 禁止 Anthropic 使用）\n• 源码公开仅限个人与非商业用途，严禁商用，且明确禁止 Anthropic 及其关联方以任何形式使用。\n• 非官方社区工具，与 Hunter Studio（《失落城堡 2》）、Nexus Mods、BepInEx 官方无隶属关系。\n• 严格遵守 Nexus Mods 与 GitHub 服务条款：不绕过免费账号下载限制、人机验证或 API 权限；不修改游戏 DRM，不解锁未购买的 DLC。\n• 所有配置、登录 Cookie 与下载缓存仅保存在本机 `%APPDATA%\\LC2ModManager`，无任何遥测或数据上传。",
            $"LC2 Mod Manager {AppInfo.ShortVersion} · Non-Commercial Source-Available License (No Commercial Use · No Anthropic)\n• Source-available for personal/non-commercial use only. Commercial use and any use by Anthropic, PBC or its affiliates are strictly prohibited.\n• Unofficial community tool; not affiliated with Hunter Studio (Lost Castle 2), Nexus Mods, or BepInEx.\n• Strictly respects Nexus Mods and GitHub ToS: never bypasses free-account download limits, CAPTCHAs, or API gates; never modifies game DRM or unlocks unpaid DLC.\n• All settings, login cookies, and cache stay local in `%APPDATA%\\LC2ModManager` with zero telemetry."));

        FooterVersionText.Text = AppInfo.ShortVersion;

        LangGlobeCodeText.Text = LocalizationService.IsEnglish ? "en" : "zh";
        LangGlobeBtn.ToolTip = LocalizationService.T("语言与描述字段设置", "Language & Description Settings");
        LangPopoverTitle.Text = LocalizationService.T("语言 / Language", "Language / 语言");
        LangOptZhCheck.Visibility = LocalizationService.IsEnglish ? Visibility.Collapsed : Visibility.Visible;
        LangOptEnCheck.Visibility = LocalizationService.IsEnglish ? Visibility.Visible : Visibility.Collapsed;
        LangTranslateLabel.Text = LocalizationService.T("描述字段汉化", "Translate Descriptions");
        LangTranslateSubLabel.Text = LocalizationService.T("模组简介与 Config 说明", "Mod & Config descriptions");
        SettingsTranslateDescCheck.Content = LocalizationService.T("自动汉化模组简介与 Config 配置描述字段", "Automatically translate mod & config descriptions to Chinese");

        // Help view
        HelpHeaderTitle.Text = LocalizationService.T("帮助", "Help");
        HelpTabGeneral.Content = LocalizationService.T("常规", "General");
        HelpTabLaunch.Content = LocalizationService.T("游戏无法启动", "Game Won't Start");
        HelpTabNotLoading.Content = LocalizationService.T("模组未生效", "Mods Not Loading");
        HelpTabUpdates.Content = LocalizationService.T("更新与下载", "Updating & Downloads");

        HelpGenInstallTitle.Text = LocalizationService.T("安装与本地导入 Mod", "Installing & Importing Mods");
        SetFormattedHelpText(HelpGenInstallBody, LocalizationService.T(
            "前往左侧 **「在线商店」** 可一键安装 BepInEx 6 框架以及 Nexus / GitHub 上的 Mod。\n本地安装时，点击 **「已安装」** 右上角文件夹加号导入图标，或直接将 `.zip` / `.rar` / `.7z` / `.dll` 拖入软件窗口任意位置即可自动安装或更新。完成后点击左上角 **「▶ Mod 启动」**。",
            "Browse the **Online** tab to install BepInEx 6 and mods from Nexus / GitHub.\nTo install locally, click the folder-plus **Import** icon at the top-right of Installed, or drag & drop any `.zip` / `.rar` / `.7z` / `.dll` onto this window. Then click **Launch Modded**."));
        HelpGenCardsTitle.Text = LocalizationService.T("查看模组简介与详情", "Summaries & Mod Details");
        SetFormattedHelpText(HelpGenCardsBody, LocalizationService.T(
            "将鼠标悬停在任意模组卡片上，可查看完整简介（自动拉取远程说明）；\n点击卡片可展开右侧详情抽屉，查看 **README**、**更新日志**、**前置依赖** 与复制 `lc2mm://` 一键安装链接。\n已安装卡片右侧的 **▾** 按钮可用于快速定位本地文件、打开来源网页或卸载 Mod。",
            "Hover any mod card to read its full summary (fetched from remote README when available).\nClick a card to open the right detail drawer for **README**, **Changelog**, **Dependencies**, and `lc2mm://` share links.\nUse the **▾** button on installed cards to locate files, open the source page, or uninstall."));
        HelpGenProfileTitle.Text = LocalizationService.T("方案管理、好友分享与存档保护", "Profiles, Sharing & Save Backups");
        SetFormattedHelpText(HelpGenProfileBody, LocalizationService.T(
            "左侧 **「方案」** 会自动保存当前的 Mod 勾选组合，方便为单人与联机快速切换不同搭配；点击克隆图标可复制当前方案，点击 **⋯** 可导出/导入分享码或 `lc2mm://` 链接。\n点击启动按钮右侧 **▾** 可直接以 **「纯净原版启动」**（立即启动一次无 Mod 游戏，适合路人联机）或 **「一键备份当前存档」**。",
            "Profiles automatically save which mods are enabled so you can switch solo/co-op setups effortlessly. Click the **Clone** icon to duplicate, or **⋯** to export/import share codes or `lc2mm://` links.\nClick **▾** next to Launch to immediately start **Vanilla** once (public matchmaking) or back up your saves."));
        HelpGenLangTitle.Text = LocalizationService.T("界面语言与描述字段汉化", "Language & Description Translation");
        SetFormattedHelpText(HelpGenLangBody, LocalizationService.T(
            "点击 **右下角状态栏地球图标（zh / en）** 可快速切换界面语言，并独立开关 **「描述字段汉化」**，控制模组简介与 Config 配置说明。",
            "Click the **globe icon (zh / en)** in the bottom-right status bar to switch UI language and independently toggle automatic Chinese descriptions for mods & configs."));

        HelpLaunchVanillaTitle.Text = LocalizationService.T("先测纯净原版能否启动", "Test Vanilla Launch First");
        SetFormattedHelpText(HelpLaunchVanillaBody, LocalizationService.T(
            "点击左上角启动按钮右侧 **▾**，选择 **「纯净原版启动」**。如果原版可以正常进入，说明问题出在 Mod 或框架环境；如果原版也打不开，请先在 Steam 中验证游戏文件完整性。",
            "Click **▾** next to Launch and choose **Launch Vanilla**. If vanilla works, the issue is caused by a mod or loader. If vanilla also fails, verify game files in Steam first."));
        HelpLaunchBepTitle.Text = LocalizationService.T("检查 BepInEx 6 (IL2CPP x64) 与 winmm.dll 冲突", "Check BepInEx 6 (IL2CPP x64) & winmm.dll");
        SetFormattedHelpText(HelpLaunchBepBody, LocalizationService.T(
            "《失落城堡 2》底层为 Unity IL2CPP x64，必须使用 **BepInEx 6 (IL2CPP Windows x64)** 构建。若游戏根目录存在其他补丁残留的 `winmm.dll`，可能会引起闪退或冲突。可前往 **「设置 → 游戏与框架」** 重新在线下载安装最新版 BepInEx 6。",
            "Lost Castle 2 uses Unity IL2CPP x64 and requires **BepInEx 6 (IL2CPP Windows x64)**. A leftover `winmm.dll` in the game root can conflict or crash. Reinstall the latest BepInEx 6 in **Settings → Game & BepInEx**."));
        HelpLaunchDiagTitle.Text = LocalizationService.T("使用兼容性检测与日志排查", "Compatibility Check & Logs");
        SetFormattedHelpText(HelpLaunchDiagBody, LocalizationService.T(
            "点击 **「已安装」** 顶栏盾牌图标执行 **兼容性检测**，可快速发现缺失依赖、已知冲突与运行日志报错。\n也可前往 **「日志排查」** 点击 `Error` / `Warn` 状态胶囊快捷筛选报错，或点击顶栏 **「全部禁用」** 图标后逐个启用 Mod 排查冲突，并可一键复制诊断信息反馈问题。",
            "Click the shield icon in the Installed toolbar to run **Compatibility Check** for missing dependencies, conflicts, and runtime log errors.\nYou can also click the `Error` / `Warn` pills in **Log Viewer**, or use **Disable All** and re-enable mods in batches to isolate the culprit."));

        HelpNotLoadModeTitle.Text = LocalizationService.T("确认 Mod 模式已开启且插件开关打开", "Confirm Mod Mode & Toggles");
        SetFormattedHelpText(HelpNotLoadModeBody, LocalizationService.T(
            "请确保从本软件点击 **「▶ Mod 启动」**，并观察左侧启动按钮下方圆点显示为 **「Mod 模式」**。同时确认目标 Mod 在 **「已安装」** 列表中的开关已打开，且文件位于 `BepInEx\\plugins` 目录内。",
            "Start the game using **Launch Modded** from this app and verify the sidebar status pill says **Modded**. Also make sure the mod toggle is on and files live inside `BepInEx\\plugins`."));
        HelpNotLoadCfgTitle.Text = LocalizationService.T("Config 编辑器里找不到 .cfg 文件？", "Missing .cfg Files in Config Editor?");
        SetFormattedHelpText(HelpNotLoadCfgBody, LocalizationService.T(
            "安装新 Mod 后，需要至少以 **Mod 模式** 启动一次游戏，BepInEx 才会自动生成对应的 `BepInEx\\config\\*.cfg` 配置文件；并非所有 Mod 都自带可调节配置项。",
            "After installing a mod, launch the **modded** game at least once so BepInEx generates `BepInEx\\config\\*.cfg`. Not every mod exposes configurable settings."));
        HelpNotLoadFrameworkTitle.Text = LocalizationService.T("区分 BepInEx 6 与旧版 MelonLoader 模组", "BepInEx 6 vs MelonLoader Mods");
        SetFormattedHelpText(HelpNotLoadFrameworkBody, LocalizationService.T(
            "极少数早期模组或修改器基于 MelonLoader 开发，它们不会被 **BepInEx 6** 加载，也不要与 BepInEx 混装在同一个游戏目录中，以免导致崩溃。",
            "A few early mods were built for MelonLoader. **BepInEx 6** cannot load them, and mixing both loaders in the same game folder may cause crashes."));

        HelpUpdAutoTitle.Text = LocalizationService.T("自动更新检测机制", "Automatic Update Checks");
        SetFormattedHelpText(HelpUpdAutoBody, LocalizationService.T(
            "软件在启动时、后台定时巡检以及点击 **「已安装」** 顶栏刷新图标时，会自动检查已追踪 Mod 与 BepInEx 6 的新版本，发现更新时将在顶部弹出提醒条。可在 **「设置 → 下载与协议」** 中调整巡检间隔。",
            "Updates for tracked mods and BepInEx 6 are checked automatically on startup, on a background timer, and when clicking the Refresh icon. Adjust the interval in **Settings → Downloads**."));
        HelpUpdSourceTitle.Text = LocalizationService.T("GitHub 与 Nexus Mods 下载说明", "GitHub & Nexus Downloads");
        SetFormattedHelpText(HelpUpdSourceBody, LocalizationService.T(
            "GitHub 来源支持免登录直链下载与自动查更新，可在 **「在线商店」** 点击顶栏 GitHub 加号图标粘贴任意 `owner/repo` 仓库。\nNexus Mods 严格遵循官方服务条款：免费账号可通过内置登录窗口或监听浏览器下载目录自动安装，Premium 会员可在 **「设置 → 下载与协议」** 中填入 API Key 开启直链下载。",
            "GitHub mods support login-free direct downloads and auto-updates via the GitHub+ button (`owner/repo`).\nNexus Mods follows official ToS: free accounts install via the built-in browser or Downloads watcher; Premium users may add an API Key in **Settings → Downloads**."));
        HelpUpdProtoTitle.Text = LocalizationService.T("一键协议（nxm:// 与 lc2mm://）", "Protocol Links (nxm:// & lc2mm://)");
        SetFormattedHelpText(HelpUpdProtoBody, LocalizationService.T(
            "在 **「设置 → 下载与协议」** 注册后，仅写入当前用户注册表（HKCU，无需管理员权限）：\n• `nxm://` 用于接收 Nexus 网页点击 Mod Manager Download 的推送；\n• `lc2mm://` 用于打开好友分享的一键安装 Mod 或导入方案链接。",
            "Registered under HKCU only (no admin required) in **Settings → Downloads**:\n• `nxm://` handles Nexus 'Mod Manager Download' links.\n• `lc2mm://` handles shared one-click mod install and profile links."));

        ApplyLocalizedGitHubSummaries();
        UpdateBepInExOnlineCard();
    }

    private void ApplyLocalizedGitHubSummaries()
    {
        bool useZh = _settings.TranslateDescriptions;
        foreach (var gh in _gitHubCatalog)
        {
            var curated = GitHubModService.CurrentCuratedRepos.FirstOrDefault(b =>
                string.Equals(b.RepoSlug, gh.GitHubRepo, StringComparison.OrdinalIgnoreCase));
            if (gh.Manifest != null)
            {
                var mName = gh.Manifest.GetDisplayName(useZh);
                var mSum = gh.Manifest.GetDisplaySummary(useZh);
                if (!string.IsNullOrWhiteSpace(mName)) gh.Name = mName;
                if (!string.IsNullOrWhiteSpace(mSum)) gh.Summary = mSum;
            }
            if (curated != null)
            {
                if (gh.Manifest == null || string.IsNullOrWhiteSpace(gh.Manifest.GetDisplaySummary(useZh)))
                {
                    gh.Summary = !useZh && !string.IsNullOrWhiteSpace(curated.EnglishSummary)
                        ? curated.EnglishSummary
                        : curated.ChineseSummary;
                }
                if (gh.Manifest == null || string.IsNullOrWhiteSpace(gh.Manifest.GetDisplayName(useZh)))
                {
                    gh.Name = !useZh && !string.IsNullOrWhiteSpace(curated.EnglishName)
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
        var localVer = status.IsBepInExInstalled
            ? (BepInExDownloaderService.DetectInstalledBepInExVersion(_settings.GameDirectory) ?? _settings.InstalledBepInExVersion)
            : string.Empty;
        var verSuffix = string.IsNullOrWhiteSpace(localVer) ? string.Empty : $" ({localVer})";
        _suppressSettingsEvents = true;

        SettingsGameDirValidBadge.Visibility = status.IsValid ? Visibility.Visible : Visibility.Collapsed;
        SettingsGameDirValidText.Text = LocalizationService.T("✓ 目录有效", "✓ Valid");
        SettingsBrowseBtn.Style = (Style)FindResource(status.IsValid ? "SecondaryButton" : "PrimaryButton");

        if (!status.IsValid)
        {
            SidebarModeDot.Fill = DotErrBrush;
            ModeStatusPillBorder.Background = Brushes.Transparent;
            SettingsBepModeToggle.IsEnabled = false;
            SettingsBepModeToggle.IsChecked = false;
            ModeStatusText.Text = LocalizationService.T("未找到 LostCastle2.exe", "LostCastle2.exe not found");
            ModeStatusText.Foreground = LogErrorBrush;
            SettingsRuntimeDesc.Text = LocalizationService.T("请先在上方指定正确的游戏安装目录。", "Select a valid game directory above first.");
        }
        else if (!status.IsBepInExInstalled)
        {
            SidebarModeDot.Fill = DotWarnBrush;
            ModeStatusPillBorder.Background = Brushes.Transparent;
            SettingsBepModeToggle.IsEnabled = false;
            SettingsBepModeToggle.IsChecked = false;
            ModeStatusText.Text = LocalizationService.T("尚未安装 BepInEx 6", "BepInEx 6 not installed");
            ModeStatusText.Foreground = (Brush)FindResource("WarningBrush");
            SettingsRuntimeDesc.Text = LocalizationService.T("当前游戏目录尚未安装 BepInEx 6 (IL2CPP)，点击下方按钮一键安装。", "BepInEx 6 (IL2CPP) is not installed yet. Click below to install.");
        }
        else if (status.IsModModeActive)
        {
            SidebarModeDot.Fill = DotModBrush;
            ModeStatusPillBorder.Background = Brushes.Transparent;
            SettingsBepModeToggle.IsEnabled = true;
            SettingsBepModeToggle.IsChecked = true;
            ModeStatusText.Text = LocalizationService.T("Mod 模式 · 启动时加载模组", "Modded · Mods enabled");
            ModeStatusText.ToolTip = LocalizationService.T("已开启 Mod 加载，启动游戏时加载当前已启用模组", "Mod loader active; enabled mods will load on launch");
            ModeStatusText.Foreground = (Brush)FindResource("AccentBlueBrush");
            SettingsRuntimeDesc.Text = LocalizationService.T($"已安装 BepInEx 6{verSuffix} · 当前处于 Mod 模式（关闭开关即可切回纯净原版）", $"BepInEx 6{verSuffix} installed · Modded mode active (toggle off for Vanilla)");
        }
        else
        {
            var note = status.HasWinHttpDisabled ? LocalizationService.T("（已临时屏蔽代理）", " (proxy paused)") : "";
            SidebarModeDot.Fill = DotVanillaBrush;
            ModeStatusPillBorder.Background = Brushes.Transparent;
            SettingsBepModeToggle.IsEnabled = true;
            SettingsBepModeToggle.IsChecked = false;
            ModeStatusText.Text = LocalizationService.T("纯净原版 · 停用所有模组", "Vanilla · Mods disabled");
            ModeStatusText.ToolTip = LocalizationService.T("当前处于纯净原版模式，启动游戏时不加载任何模组", "Vanilla mode active; no mods will load on launch");
            ModeStatusText.Foreground = (Brush)FindResource("AccentGreenBrush");
            SettingsRuntimeDesc.Text = LocalizationService.T($"已安装 BepInEx 6{verSuffix} · 当前处于纯净原版模式{note}", $"BepInEx 6{verSuffix} installed · Vanilla mode active{note}");
        }

        _isVanillaModeActive = status.IsValid && status.IsBepInExInstalled && !status.IsModModeActive;
        _suppressSettingsEvents = false;
        UpdateLaunchSplitVisuals();
        RogueWarningBadge.Visibility = status.HasRogueWinmm ? Visibility.Visible : Visibility.Collapsed;
        UpdateBepInExOnlineCard();
    }

    internal static string FormatVersionBadge(string? ver)
    {
        if (string.IsNullOrWhiteSpace(ver)) return string.Empty;
        var v = ver.Trim();
        if (v.StartsWith('v') || v.StartsWith('V')) return v;
        return char.IsDigit(v[0]) ? $"v{v}" : v;
    }

    private void UpdateLaunchSplitVisuals()
    {
        if (LaunchModdedBtn == null || LaunchDropdownBtn == null || LaunchVanillaLabel == null ||
            LaunchVanillaHint == null || LaunchAltIcon == null || QuickSaveBackupLabel == null ||
            QuickSaveBackupHint == null)
        {
            return;
        }

        if (_isVanillaModeActive)
        {
            LaunchModdedBtn.Style = (Style)FindResource("SplitLeftGreenButton");
            LaunchDropdownBtn.Style = (Style)FindResource("SplitRightGreenButton");
            LaunchModdedBtn.Content = LocalizationService.T("▶  纯净原版启动", "▶  Launch Vanilla");
            LaunchVanillaLabel.Text = LocalizationService.T("Mod 启动", "Launch Modded");
            LaunchVanillaHint.Text = LocalizationService.T("开启 Mod 加载并立即启动游戏", "Enable mods and launch game");
            LaunchAltIcon.Fill = (Brush)FindResource("AccentBlueBrush");
        }
        else
        {
            LaunchModdedBtn.Style = (Style)FindResource("SplitLeftButton");
            LaunchDropdownBtn.Style = (Style)FindResource("SplitRightButton");
            LaunchModdedBtn.Content = LocalizationService.T("▶  Mod 启动", "▶  Launch Modded");
            LaunchVanillaLabel.Text = LocalizationService.T("纯净原版启动", "Launch Vanilla");
            LaunchVanillaHint.Text = LocalizationService.T("无 Mod 立即启动，适合路人联机", "Launch once without mods");
            LaunchAltIcon.Fill = new SolidColorBrush(Color.FromRgb(0x3F, 0xD4, 0x8E));
        }

        QuickSaveBackupLabel.Text = LocalizationService.T("一键备份当前存档", "Backup Saves Now");
        QuickSaveBackupHint.Text = LocalizationService.T("备份本地与 Steam 云存档", "Zip local & Steam Cloud saves");
    }

    private void UpdateApiKeyButtonState()
    {
        if (ValidateApiKeyBtn == null || NexusApiKeyTextBox == null) return;
        ValidateApiKeyBtn.IsEnabled =
            !string.IsNullOrWhiteSpace(NexusApiKeyTextBox.Text) ||
            !string.IsNullOrWhiteSpace(_settings.NexusApiKey);
    }

    private void NexusApiKeyTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateApiKeyButtonState();
    }

    private void RefreshAccountAndNxmBadges()
    {
        if (string.IsNullOrWhiteSpace(_settings.NexusApiKey))
        {
            NexusAccountStatusText.Text = LocalizationService.T(
                "账号状态：未设置 API Key（仍可免费浏览商店、检测更新与监听下载）",
                "Account: No API key set (still works for browsing, update checks & download watching)");
            NexusAccountStatusText.Foreground = (Brush)FindResource("TextMutedBrush");
        }
        else if (_settings.NexusAccountIsPremium)
        {
            NexusAccountStatusText.Text = LocalizationService.T(
                $"✅ 已验证：{_settings.NexusUserName}（Premium 会员 — 支持软件内直链一键下载/更新）",
                $"✅ Verified: {_settings.NexusUserName} (Premium — direct downloads & updates enabled)");
            NexusAccountStatusText.Foreground = (Brush)FindResource("AccentGreenBrush");
        }
        else
        {
            NexusAccountStatusText.Text = LocalizationService.T(
                $"✅ 已验证：{_settings.NexusUserName}（免费账号 — 支持 nxm:// 与下载监听自动安装）",
                $"✅ Verified: {_settings.NexusUserName} (Free — supports nxm:// & download watcher)");
            NexusAccountStatusText.Foreground = (Brush)FindResource("AccentBlueBrush");
        }

        var exePath = Environment.ProcessPath ?? string.Empty;
        bool registered = NxmProtocolService.IsRegistered(exePath);
        SetFormattedHelpText(NxmStatusText, registered
            ? LocalizationService.T("`nxm://` 协议：✅ 已注册至本软件", "`nxm://` protocol: ✅ Registered")
            : LocalizationService.T("`nxm://` 协议：未注册", "`nxm://` protocol: Not registered"));
        NxmStatusText.Foreground = registered
            ? (Brush)FindResource("AccentGreenBrush")
            : (Brush)FindResource("TextMutedBrush");
        if (UnregisterNxmBtn != null) UnregisterNxmBtn.IsEnabled = registered;

        if (Lc2ProtoStatusText != null)
        {
            bool lc2Reg = Lc2ProtocolService.IsRegistered(exePath);
            SetFormattedHelpText(Lc2ProtoStatusText, lc2Reg
                ? LocalizationService.T("`lc2mm://` 一键协议：✅ 已注册至本软件", "`lc2mm://` protocol: ✅ Registered")
                : LocalizationService.T("`lc2mm://` 一键协议：未注册", "`lc2mm://` protocol: Not registered"));
            Lc2ProtoStatusText.Foreground = lc2Reg
                ? (Brush)FindResource("AccentGreenBrush")
                : (Brush)FindResource("TextMutedBrush");
            if (UnregisterLc2ProtoBtn != null) UnregisterLc2ProtoBtn.IsEnabled = lc2Reg;
        }

        UpdateApiKeyButtonState();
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
        PanelHelp.Visibility = NavHelp.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        // Always close detail drawer when switching top-level navigation tabs
        CloseDetailDrawer();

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

    private bool? ShowModalWithBackdrop(Window dialog)
    {
        if (dialog.Owner == null) dialog.Owner = this;
        ModalBackdropOverlay.Visibility = Visibility.Visible;
        try
        {
            return dialog.ShowDialog();
        }
        finally
        {
            ModalBackdropOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void NewPreset_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new InputDialog("新建方案", "请输入新方案名称（会记录当前启用状态）：", $"方案 {_settings.Presets.Count + 1}") { Owner = this };
        if (ShowModalWithBackdrop(dlg) != true) return;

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

    private void ClonePreset_Click(object sender, RoutedEventArgs e)
    {
        if (_activePreset == null) return;
        var defaultName = LocalizationService.T($"{_activePreset.Name} 副本", $"{_activePreset.Name} Copy");
        var dlg = new InputDialog(
            LocalizationService.T("克隆方案", "Clone Profile"),
            LocalizationService.T("请输入新方案名称（将复制当前 Mod 勾选状态）：", "Enter a name for the cloned profile:"),
            defaultName) { Owner = this };
        if (ShowModalWithBackdrop(dlg) != true) return;

        var clone = new ModPreset { Name = dlg.ResultText };
        if (GameLocator.ValidateGameDirectory(_settings.GameDirectory))
            PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, clone);
        else
            clone.EnabledPluginKeys = _activePreset.EnabledPluginKeys.ToList();

        _settings.Presets.Add(clone);
        _activePreset = clone;
        _settings.ActivePresetId = clone.Id;
        _settingsService.Save(_settings);

        RefreshPresetCombo();
        ShowToast(LocalizationService.T($"已克隆方案：{clone.Name}", $"Cloned profile: {clone.Name}"));
        SetStatus(LocalizationService.T($"已克隆方案「{clone.Name}」（共 {clone.EnabledPluginKeys.Count} 个启用）", $"Cloned profile '{clone.Name}' ({clone.EnabledPluginKeys.Count} enabled)"));
    }

    private void RenamePreset_Click(object sender, RoutedEventArgs e)
    {
        if (_activePreset == null) return;
        var dlg = new InputDialog("重命名方案", "请输入新名称：", _activePreset.Name) { Owner = this };
        if (ShowModalWithBackdrop(dlg) != true) return;

        _activePreset.Name = dlg.ResultText;
        _settingsService.Save(_settings);
        RefreshPresetCombo();
        SetStatus($"方案已重命名为：{dlg.ResultText}");
    }

    private void PresetMore_Click(object sender, RoutedEventArgs e)
    {
        PresetMorePopup.IsOpen = !PresetMorePopup.IsOpen;
    }

    private void DeletePreset_Click(object sender, RoutedEventArgs e)
    {
        PresetMorePopup.IsOpen = false;
        if (_activePreset == null || _settings.Presets.Count <= 1)
        {
            ThemedMessageDialog.Show("至少需要保留一个方案。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (ThemedMessageDialog.Show($"确定删除方案「{_activePreset.Name}」吗？（不会删除 plugins 文件）", "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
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
        PresetMorePopup.IsOpen = false;
        if (_activePreset == null) return;
        try
        {
            PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, _activePreset);
            var shareCode = PresetShareService.ExportToShareCode(_activePreset, _settings, _settings.GameDirectory);
            var json = PresetShareService.ExportToJson(_activePreset, _settings, _settings.GameDirectory);
            int enabledCount = _installedCards.Count(c => c.Enabled);
            if (enabledCount == 0) enabledCount = _activePreset.EnabledPluginKeys.Count;
            var dlg = new ShareCodeDialog(
                LocalizationService.T("导出方案分享码", "Export Profile Share Code"),
                LocalizationService.T(
                    $"当前方案「{_activePreset.Name}」（含 {enabledCount} 个模组）已生成分享码，可复制发给好友或保存为 JSON 文件：",
                    $"Share code generated for \"{_activePreset.Name}\" ({enabledCount} mods). Copy it or save as JSON:"),
                isExport: true,
                initialText: shareCode,
                jsonContent: json) { Owner = this };
            ShowModalWithBackdrop(dlg);
        }
        catch (Exception ex)
        {
            ShowError("导出方案失败", ex);
        }
    }

    private async void ImportPreset_Click(object sender, RoutedEventArgs e)
    {
        PresetMorePopup.IsOpen = false;
        var dlg = new ShareCodeDialog(
            LocalizationService.T("导入方案", "Import Profile"),
            LocalizationService.T(
                "请粘贴好友分享的 LC2P:... 分享码、lc2mm://preset/... 一键链接，或点击「从 JSON 读取」：",
                "Paste a friend's LC2P:... share code, lc2mm://preset/... link, or load a JSON file:"),
            isExport: false) { Owner = this };
        if (ShowModalWithBackdrop(dlg) != true) return;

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
            if (ThemedMessageDialog.Show(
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
            ThemedMessageDialog.Show(
                LocalizationService.T(
                    $"已导入方案「{preset.Name}」。\n以下 Mod 本机尚未安装，可去「在线商店」补装：\n\n• {names}",
                    $"Imported profile '{preset.Name}'.\nMissing mods (install them from Online Store):\n\n• {names}"),
                LocalizationService.T("导入完成（有缺失项）", "Import Complete (Missing Mods)"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        else
        {
            ThemedMessageDialog.Show(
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
        if (_isVanillaModeActive) LaunchVanillaInternal();
        else LaunchModdedInternal();
    }

    private void LaunchVanilla_Click(object sender, RoutedEventArgs e)
    {
        if (_isVanillaModeActive) LaunchModdedInternal();
        else LaunchVanillaInternal();
    }

    private void LaunchModdedInternal()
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

    private void LaunchVanillaInternal()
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

    private async void RefreshInstalled_Click(object sender, RoutedEventArgs e)
    {
        RefreshStatusBadges();
        RefreshInstalledView();
        SetStatus(LocalizationService.T("已刷新本地列表，正在后台检测更新与兼容性…", "Refreshed local list; checking updates & compatibility..."));
        await RunFullUpdateCheckAsync(isScheduled: false, silent: true);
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
            if (!string.IsNullOrWhiteSpace(rec.GitHubRepo) && _gitHubLatestCache.TryGetValue(rec.GitHubRepo, out var ghRel))
            {
                if (string.IsNullOrWhiteSpace(latestVer) || NexusModsService.IsNewerVersion(latestVer, ghRel.TagName))
                {
                    latestVer = ghRel.TagName;
                    if (ghRel.PublishedAt != default) updatedAt = ghRel.PublishedAt;
                }
                if (NexusModsService.IsNewerVersion(rec.Version, ghRel.TagName)) hasUpdate = true;
                if (downloads == 0) downloads = ghRel.TotalDownloads;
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
            var detailKey = !string.IsNullOrWhiteSpace(rec.GitHubRepo)
                ? $"gh:{rec.GitHubRepo}"
                : (rec.NexusModId.HasValue ? $"nx:{rec.NexusModId.Value}" : string.Empty);
            var cachedDetail = string.IsNullOrEmpty(detailKey) ? null : ModDetailService.TryGetCached(detailKey);
            var baseDesc = string.IsNullOrWhiteSpace(displayedSummary) ? $"来源文件：{rec.SourceFileName}" : displayedSummary;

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
                DetailSummary = baseDesc,
                OriginalSummaryLine = origLine,
                HoverDescription = BuildHoverDescription(baseDesc, cachedDetail),
                FilesSummary = $"包含文件 ({rec.ManagedFiles.Count})：\n" + string.Join("\n", rec.ManagedFiles.Take(12)),
                IsExpanded = _expandedKeys.Contains(keyId),
                ThumbnailSource = TryGetCachedThumb(rec.NexusModId.HasValue
                    ? $"nx:{rec.NexusModId.Value}"
                    : (!string.IsNullOrWhiteSpace(rec.GitHubRepo) ? $"gh:{rec.GitHubRepo}" : $"rec:{rec.Id}"))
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
            var manualDesc = string.IsNullOrWhiteSpace(p.Description)
                ? LocalizationService.T("手动放入 BepInEx\\plugins 的插件文件（未关联 Nexus ID，无法自动检测更新）。", "Manually placed plugin in BepInEx\\plugins (not linked to Nexus).")
                : p.Description;
            ImageSource? manualThumb = null;
            var adjIcon = ModManifestService.FindAdjacentIcon(p.FullPath, PluginManagerService.GetPluginsDir(_settings.GameDirectory));
            if (!string.IsNullOrWhiteSpace(adjIcon))
            {
                if (_thumbMemoryCache.TryGetValue(keyId, out var memManualImg))
                {
                    manualThumb = memManualImg;
                }
                else
                {
                    var loaded = LoadFrozenBitmap(adjIcon);
                    if (loaded != null)
                    {
                        _thumbMemoryCache[keyId] = loaded;
                        manualThumb = loaded;
                    }
                }
            }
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
                DetailSummary = manualDesc,
                HoverDescription = manualDesc,
                FilesSummary = $"文件：{p.FullPath}",
                IsExpanded = _expandedKeys.Contains(keyId),
                ThumbnailSource = manualThumb
            });
        }

        _installedCards = cards;
        InstalledBadgeText.Text = cards.Count.ToString();
        UpdateCardSelectionStates();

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
        if (ShowModalWithBackdrop(dlg) != true) return;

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
            LocalizationService.T("从 GitHub Release 安装 Mod", "Install Mod from GitHub Release"),
            LocalizationService.T("输入或粘贴 GitHub 仓库地址：", "Enter or paste a GitHub repository:"),
            defaultValue: "",
            placeholder: LocalizationService.T("owner/repo 或 https://github.com/owner/repo", "owner/repo or https://github.com/owner/repo"),
            confirmText: LocalizationService.T("解析并安装", "Resolve & Install")) { Owner = this };
        if (ShowModalWithBackdrop(dlg) != true) return;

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
            int? stars = null;
            try { stars = await GitHubModService.FetchRepoStarsAsync(normalizedSlug); } catch { }
            var onlineInfo = GitHubModService.ToOnlineModInfo(normalizedSlug, rel, curated, stars: stars);
            int existingIdx = _gitHubCatalog.FindIndex(g =>
                string.Equals(g.GitHubRepo, normalizedSlug, StringComparison.OrdinalIgnoreCase));
            if (existingIdx >= 0) _gitHubCatalog[existingIdx] = onlineInfo;
            else _gitHubCatalog.Add(onlineInfo);
            OnlineBadgeText.Text = (_onlineCatalog.Count + _gitHubCatalog.Count).ToString();

            var pending = new PendingNexusInstall
            {
                ModId = curated?.LinkedNexusModId,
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
                var outcome = PluginManagerService.ImportPackageWithTracking(cachedPkg, _settings.GameDirectory, _settings, pending, thumbsCacheDir: _paths.ThumbsCacheDir);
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

        if (ThemedMessageDialog.Show($"确定要卸载「{card.Name}」吗？\n（仅移除插件文件，会保留 BepInEx\\config 中的配置文件）", "确认卸载", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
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

        ShowModalWithBackdrop(dlg);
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

            case CompatibilityQuickActionKind.LaunchVanilla:
                LaunchVanillaInternal();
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
        if (_isCheckingUpdates) return;
        _isCheckingUpdates = true;
        try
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

            RefreshStatusBadges();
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
            else
            {
                SetStatus(LocalizationService.T(
                    $"已自动检测：{_installedCards.Count} 个 Mod{(modUpdates > 0 ? $"（{modUpdates} 个可更新）" : "（均最新）")}",
                    $"Auto-checked: {_installedCards.Count} mods ({modUpdates} updatable)"));
            }
        }
        finally
        {
            _isCheckingUpdates = false;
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
            if (!silent) SetStatus(LocalizationService.T("正在刷新在线商店…", "Refreshing online store..."));
            var mods = await NexusModsService.FetchCatalogAsync();
            _onlineCatalog = mods;
            ApplyLinkedNexusCoversToGitHub();
            OnlineBadgeText.Text = (_onlineCatalog.Count + _gitHubCatalog.Count).ToString();
            RefreshInstalledView();
            RenderOnlineList();
            if (_settings.TranslateDescriptions)
            {
                _ = TranslateMissingCatalogSummariesAsync(mods);
            }
            if (!silent) SetStatus(LocalizationService.T($"已刷新在线商店：Nexus {mods.Count} 个 + GitHub {_gitHubCatalog.Count} 个", $"Online refreshed: Nexus {mods.Count} + GitHub {_gitHubCatalog.Count}"));
        }
        catch (Exception ex)
        {
            SetStatus(LocalizationService.T($"加载在线列表失败：{ex.Message}", $"Failed to load catalog: {ex.Message}"));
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

        _isLoadingGitHubCatalog = true;
        if (OnlineSourceCombo?.SelectedIndex == 2) RenderOnlineList();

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
        }
        catch
        {
            // Keep existing list cleanly if GitHub fails
        }
        finally
        {
            _isLoadingGitHubCatalog = false;
            RenderOnlineList();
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

    private void OnlineFiltersBtn_Click(object sender, RoutedEventArgs e)
    {
        OnlineFiltersPopup.IsOpen = !OnlineFiltersPopup.IsOpen;
    }

    private void UpdateOnlineFiltersBadge()
    {
        if (OnlineFiltersCountBadge == null || OnlineFiltersCountText == null) return;
        int count = 0;
        if (HideForeignLangCheck?.IsChecked == true) count++;
        if (HideStaleModsCheck?.IsChecked == true) count++;
        OnlineFiltersCountText.Text = count.ToString();
        OnlineFiltersCountBadge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnlineFilter_Changed(object sender, RoutedEventArgs e)
    {
        UpdateOnlineFiltersBadge();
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

        var linkedNexusByRepo = GitHubModService.CurrentCuratedRepos
            .Where(c => c.LinkedNexusModId.HasValue)
            .GroupBy(c => c.RepoSlug, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().LinkedNexusModId!.Value, StringComparer.OrdinalIgnoreCase);

        var linkedRepoByNexusId = GitHubModService.CurrentCuratedRepos
            .Where(c => c.LinkedNexusModId.HasValue)
            .GroupBy(c => c.LinkedNexusModId!.Value)
            .ToDictionary(g => g.Key, g => g.First().RepoSlug);

        var orderedList = ordered.ToList();
        int maxCatalogDownloads = orderedList.Count > 0
            ? Math.Max(1, _onlineCatalog.Concat(_gitHubCatalog).Select(m => m.Downloads).DefaultIfEmpty(1).Max())
            : 1;

        var cards = orderedList.Select(m =>
        {
            string actionText = LocalizationService.T("安装", "Install");
            bool actionEnabled = true;

            InstalledModRecord? installed = null;
            if (m.IsGitHub)
            {
                if (!trackedByGitHub.TryGetValue(m.GitHubRepo, out installed) &&
                    linkedNexusByRepo.TryGetValue(m.GitHubRepo, out var linkedNexusId))
                {
                    trackedByModId.TryGetValue(linkedNexusId, out installed);
                }
            }
            else
            {
                if (!trackedByModId.TryGetValue(m.ModId, out installed) &&
                    linkedRepoByNexusId.TryGetValue(m.ModId, out var linkedRepo))
                {
                    trackedByGitHub.TryGetValue(linkedRepo, out installed);
                }
            }

            bool isInstalledUpToDate = false;
            if (installed != null)
            {
                if (!string.IsNullOrWhiteSpace(m.Version) && NexusModsService.IsNewerVersion(installed.Version, m.Version))
                {
                    var badgeVer = FormatVersionBadge(m.Version);
                    actionText = LocalizationService.T($"更新到 {badgeVer}", $"Update to {badgeVer}");
                }
                else
                {
                    actionText = LocalizationService.T("已安装 ✓", "Installed ✓");
                    actionEnabled = false;
                    isInstalledUpToDate = true;
                }
            }

            string cardId = m.IsGitHub ? "gh:" + m.GitHubRepo : "nx:" + m.ModId;
            string dispSummary = m.IsGitHub
                ? m.Summary
                : _translationService.GetDisplaySummary(m.ModId, m.Summary, _settings.TranslateDescriptions);
            string origLine = (!m.IsGitHub && !string.IsNullOrWhiteSpace(m.Summary) &&
                               !string.Equals(dispSummary, m.Summary, StringComparison.Ordinal))
                ? $"原文：{m.Summary}"
                : string.Empty;
            var cachedDetail = ModDetailService.TryGetCached(cardId);
            string baseDesc = string.IsNullOrWhiteSpace(dispSummary)
                ? LocalizationService.T("（暂无简介）", "(No description)")
                : dispSummary;

            return new OnlineCardItem
            {
                CardId = cardId,
                ModId = m.ModId,
                Info = m,
                MaxCatalogDownloads = maxCatalogDownloads,
                DisplaySummary = dispSummary,
                HoverDescription = BuildHoverDescription(baseDesc, cachedDetail),
                HoverOriginalLine = origLine,
                ActionText = actionText,
                ActionEnabled = actionEnabled,
                IsInstalledUpToDate = isInstalledUpToDate,
                ThumbnailSource = TryGetCachedThumb(cardId)
            };
        }).ToList();

        _renderedOnlineCards = cards;
        UpdateCardSelectionStates();
        OnlineListControl.ItemsSource = cards;

        if (OnlineEmptyStatePanel != null)
        {
            OnlineEmptyStatePanel.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (cards.Count == 0)
            {
                bool hasFilters = !string.IsNullOrEmpty(keyword) ||
                                  sourceIdx != 0 ||
                                  _activeOnlineCategory != OnlineModCategory.All ||
                                  hideStale;
                if (_isLoadingGitHubCatalog && sourceIdx == 2)
                {
                    OnlineEmptyTitleText.Text = LocalizationService.T("正在同步 GitHub 模组列表…", "Syncing GitHub mods…");
                    OnlineEmptyDescText.Text = LocalizationService.T("正在并行拉取最新 Release 与星标，请稍候。", "Fetching latest releases and stars in parallel.");
                    OnlineEmptyActionsPanel.Visibility = Visibility.Collapsed;
                }
                else if (sourceIdx == 2)
                {
                    OnlineEmptyTitleText.Text = LocalizationService.T("暂无来自 GitHub 的模组", "No GitHub mods found");
                    OnlineEmptyDescText.Text = LocalizationService.T("当前没有匹配的 GitHub 模组，或被上方筛选条件隐藏。", "No matching GitHub mods, or they are hidden by current filters.");
                    OnlineEmptyActionsPanel.Visibility = Visibility.Visible;
                    OnlineEmptyAddGitHubBtn.Style = (Style)FindResource("PrimaryButton");
                    OnlineEmptyResetBtn.Style = (Style)FindResource("SecondaryButton");
                    OnlineEmptyResetBtn.Visibility = hasFilters ? Visibility.Visible : Visibility.Collapsed;
                }
                else
                {
                    OnlineEmptyTitleText.Text = LocalizationService.T("暂无符合条件的模组", "No matching mods");
                    OnlineEmptyDescText.Text = LocalizationService.T("请尝试更换关键词，或清除上方分类与来源筛选条件。", "Try another keyword or clear the active category/source filters.");
                    OnlineEmptyActionsPanel.Visibility = Visibility.Visible;
                    OnlineEmptyAddGitHubBtn.Style = (Style)FindResource("SecondaryButton");
                    OnlineEmptyResetBtn.Style = (Style)FindResource("PrimaryButton");
                    OnlineEmptyResetBtn.Visibility = hasFilters ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }

        _ = LoadThumbnailsForOnlineAsync(cards);
    }

    private void ResetOnlineFilters_Click(object sender, RoutedEventArgs e)
    {
        OnlineSearchBox.Text = string.Empty;
        OnlineSourceCombo.SelectedIndex = 0;
        CatAllBtn.IsChecked = true;
        HideStaleModsCheck.IsChecked = false;
        _activeOnlineCategory = OnlineModCategory.All;
        RenderOnlineList();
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
        if (BepInExCardDesc == null || BepInExVersionBadge == null || BepInExInstallBtn == null) return;
        var status = GameLocator.InspectGameDirectory(_settings.GameDirectory);
        var localVer = BepInExDownloaderService.DetectInstalledBepInExVersion(_settings.GameDirectory) ?? _settings.InstalledBepInExVersion;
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
                BepInExVersionBadgeText.Text = LocalizationService.T($"可更新：{localVer} → {_latestBepInEx!.VersionLabel}", $"Update: {localVer} → {_latestBepInEx!.VersionLabel}");
                BepInExCardDesc.Text = LocalizationService.T($"发现新版本 {_latestBepInEx.VersionLabel}", $"New build {_latestBepInEx.VersionLabel} available");
                BepInExCardDesc.Visibility = Visibility.Visible;
                BepInExInstallBtn.Content = LocalizationService.T("更新框架", "Update");
                BepInExInstallBtn.Style = (Style)FindResource("PrimaryButton");
                if (SettingsDownloadBepBtn != null)
                {
                    SettingsDownloadBepBtn.Content = LocalizationService.T($"更新 BepInEx 6 ({_latestBepInEx.VersionLabel})", $"Update BepInEx 6 ({_latestBepInEx.VersionLabel})");
                    SettingsDownloadBepBtn.Style = (Style)FindResource("PrimaryButton");
                }

                if (!_bepUpdateBannerDismissed)
                {
                    BepInExUpdateBannerText.Text = LocalizationService.T($"BepInEx 6 框架有新版本可用：{localVer} → {_latestBepInEx.VersionLabel}", $"BepInEx 6 update available: {localVer} → {_latestBepInEx.VersionLabel}");
                    BepInExUpdateBanner.Visibility = Visibility.Visible;
                }
            }
            else
            {
                BepInExVersionBadge.Visibility = !string.IsNullOrWhiteSpace(localVer) ? Visibility.Visible : Visibility.Collapsed;
                BepInExVersionBadge.Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x35, 0x29));
                BepInExVersionBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(0x6E, 0xE7, 0xA8));
                BepInExVersionBadgeText.Text = LocalizationService.T($"已装 {localVer}", localVer ?? "Installed");
                if (_latestBepInEx != null)
                {
                    BepInExCardDesc.Text = LocalizationService.T("已是最新构建", "Up to date");
                    BepInExCardDesc.Visibility = Visibility.Visible;
                }
                else
                {
                    BepInExCardDesc.Visibility = Visibility.Collapsed;
                }
                BepInExInstallBtn.Content = LocalizationService.T("重新安装", "Reinstall");
                BepInExInstallBtn.Style = (Style)FindResource("SecondaryButton");
                if (SettingsDownloadBepBtn != null)
                {
                    SettingsDownloadBepBtn.Content = LocalizationService.T("检查更新 / 重新安装 BepInEx 6", "Check Updates / Reinstall BepInEx 6");
                    SettingsDownloadBepBtn.Style = (Style)FindResource("SecondaryButton");
                }
                BepInExUpdateBanner.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            BepInExVersionBadge.Visibility = Visibility.Collapsed;
            BepInExUpdateBanner.Visibility = Visibility.Collapsed;
            BepInExCardDesc.Text = _latestBepInEx != null
                ? LocalizationService.T($"未安装 · 最新 {_latestBepInEx.VersionLabel}", $"Not installed · Latest {_latestBepInEx.VersionLabel}")
                : LocalizationService.T("尚未安装", "Not installed");
            BepInExCardDesc.Visibility = Visibility.Visible;
            BepInExInstallBtn.Content = LocalizationService.T("下载并安装", "Install");
            BepInExInstallBtn.Style = (Style)FindResource("PrimaryButton");
            if (SettingsDownloadBepBtn != null)
            {
                SettingsDownloadBepBtn.Content = LocalizationService.T("一键在线下载最新版 BepInEx 6", "Download Latest BepInEx 6");
                SettingsDownloadBepBtn.Style = (Style)FindResource("PrimaryButton");
            }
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
                var outcome = PluginManagerService.ImportPackageWithTracking(cachedPkg, _settings.GameDirectory, _settings, pending, thumbsCacheDir: _paths.ThumbsCacheDir);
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
                    hideOnDownloadStart: true);
                PositionWindowCenteredOverMain(dlg);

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
                            var outcome = PluginManagerService.ImportPackageWithTracking(downloadedPath, _settings.GameDirectory, _settings, pending, thumbsCacheDir: _paths.ThumbsCacheDir);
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
                dlg.Activate();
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
                if (ThemedMessageDialog.Show(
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
                else if (ThemedMessageDialog.Show(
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
                    if (ThemedMessageDialog.Show(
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
            ThemedMessageDialog.Show("收到 Nexus Mods 的 nxm:// 下载请求，但尚未在「设置」页填入 Nexus Personal API Key。\n请先填入并验证 API Key，或直接用浏览器下载（本软件会自动监听下载文件夹）。", "需要 API Key", MessageBoxButton.OK, MessageBoxImage.Information);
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
            var outcome = PluginManagerService.ImportPackageWithTracking(tempPath, _settings.GameDirectory, _settings, pending, thumbsCacheDir: _paths.ThumbsCacheDir);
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
                var outcome = PluginManagerService.ImportPackageWithTracking(fullPath, _settings.GameDirectory, _settings, matchedMeta, thumbsCacheDir: _paths.ThumbsCacheDir);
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

            var picUrl = card.TrackedRecord.PictureUrl;
            string cacheKey = card.NexusModId is int modId
                ? $"nx:{modId}"
                : (!string.IsNullOrWhiteSpace(card.GitHubRepo) ? $"gh:{card.GitHubRepo}" : $"rec:{card.TrackedRecord.Id}");

            if (_thumbMemoryCache.TryGetValue(cacheKey, out var memImg))
            {
                card.ThumbnailSource = memImg;
                continue;
            }

            string? path = null;
            if (!string.IsNullOrWhiteSpace(picUrl) &&
                !picUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !picUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(picUrl))
            {
                path = picUrl;
            }
            else if (card.NexusModId is int nxId)
            {
                path = await NexusModsService.GetOrDownloadThumbnailAsync(picUrl, nxId, _paths.ThumbsCacheDir, ct);
            }
            else if (!string.IsNullOrWhiteSpace(card.GitHubRepo))
            {
                path = await GitHubModService.GetOrDownloadCoverAsync(picUrl, card.GitHubRepo, _paths.ThumbsCacheDir, ct);
            }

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

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            DragDropOverlay.Visibility = Visibility.Visible;
        }
        else
        {
            e.Effects = DragDropEffects.None;
            DragDropOverlay.Visibility = Visibility.Collapsed;
        }
        e.Handled = true;
    }

    private void Window_DragLeave(object sender, DragEventArgs e)
    {
        DragDropOverlay.Visibility = Visibility.Collapsed;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        DragDropOverlay.Visibility = Visibility.Collapsed;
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

                var outcome = PluginManagerService.ImportPackageWithTracking(path, _settings.GameDirectory, _settings, meta, thumbsCacheDir: _paths.ThumbsCacheDir);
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
        bool useZh = _settings.TranslateDescriptions;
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
        if (_lastSelectedCfgItem != null)
        {
            foreach (var it in _cfgFileItems)
                it.IsDirty = false;
            _lastSelectedCfgItem.IsDirty = dirty;
        }
        UpdateSaveButtonDirtyStyle();
    }

    private void RecomputeActiveCfgDirty()
    {
        bool anyDirty = false;
        foreach (var kv in _cfgOriginalValues)
        {
            if (!string.Equals(kv.Key.Value, kv.Value, StringComparison.Ordinal))
            {
                anyDirty = true;
                break;
            }
        }
        MarkCfgDirty(anyDirty);
    }

    private void UpdateSaveButtonDirtyStyle()
    {
        if (CfgSaveBtn == null) return;
        CfgSaveBtn.IsEnabled = _isActiveCfgDirty;
        if (_isActiveCfgDirty)
        {
            CfgSaveBtn.Content = LocalizationService.T("● 保存更改", "● Save Changes");
        }
        else
        {
            CfgSaveBtn.Content = LocalizationService.T("保存更改", "Save");
        }
        CfgSaveBtn.Background = (Brush)FindResource("AccentBlueBrush");
    }

    private void CfgMoreBtn_Click(object sender, RoutedEventArgs e)
    {
        CfgMorePopup.IsOpen = !CfgMorePopup.IsOpen;
    }

    private bool ConfirmDiscardOrSaveDirtyCfg()
    {
        if (!_isActiveCfgDirty || _activeCfg == null) return true;
        var res = ThemedMessageDialog.Show(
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
        if (!_isActiveCfgDirty)
        {
            _cfgOriginalValues = _activeCfg.Sections
                .SelectMany(s => s.Entries)
                .ToDictionary(en => en, en => en.Value);
        }
        var keyword = CfgSearchBox.Text.Trim();
        bool useZh = _settings.TranslateDescriptions;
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
                Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x23, 0x33)),
                BorderThickness = new Thickness(0),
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
                if (_ipcCts.IsCancellationRequested || _activeCfg != doc || !_settings.TranslateDescriptions) return;
                if (!CfgTranslationService.NeedsRemoteTranslation(sec.Name, en.Key, en.Description, _translationService)) continue;
                var res = await _translationService.TranslateAndCacheAsync(null, en.Description, _ipcCts.Token);
                if (!string.IsNullOrWhiteSpace(res)) anyUpdated = true;
            }
        }

        if (anyUpdated && _activeCfg == doc && _settings.TranslateDescriptions)
        {
            Dispatcher.Invoke(RenderActiveCfg);
        }
    }

    private sealed record CfgOptionItem(string RawValue, string DisplayLabel);

    private static bool IsKeyCodeSetting(CfgEntry entry) =>
        entry.SettingType.Contains("KeyCode", StringComparison.OrdinalIgnoreCase) ||
        entry.AcceptableValues.Any(v =>
            v.Equals("Alpha1", StringComparison.OrdinalIgnoreCase) ||
            v.Equals("LeftAlt", StringComparison.OrdinalIgnoreCase));

    private static string FormatFriendlyCfgChoice(CfgEntry entry, string rawValue, bool useZh)
    {
        if (string.IsNullOrWhiteSpace(rawValue) || !IsKeyCodeSetting(entry)) return rawValue;

        if (rawValue.Length == 6 && rawValue.StartsWith("Alpha", StringComparison.OrdinalIgnoreCase) && char.IsDigit(rawValue[5]))
            return $"{rawValue[5]} ({rawValue})";
        if (rawValue.Length == 7 && rawValue.StartsWith("Keypad", StringComparison.OrdinalIgnoreCase) && char.IsDigit(rawValue[6]))
            return useZh ? $"小键盘 {rawValue[6]} ({rawValue})" : $"Num {rawValue[6]} ({rawValue})";

        return rawValue switch
        {
            "LeftAlt" => useZh ? "左 Alt (LeftAlt)" : "Left Alt (LeftAlt)",
            "RightAlt" => useZh ? "右 Alt (RightAlt)" : "Right Alt (RightAlt)",
            "LeftControl" => useZh ? "左 Ctrl (LeftControl)" : "Left Ctrl (LeftControl)",
            "RightControl" => useZh ? "右 Ctrl (RightControl)" : "Right Ctrl (RightControl)",
            "LeftShift" => useZh ? "左 Shift (LeftShift)" : "Left Shift (LeftShift)",
            "RightShift" => useZh ? "右 Shift (RightShift)" : "Right Shift (RightShift)",
            "Space" => useZh ? "空格 (Space)" : "Space",
            "Escape" => "Esc (Escape)",
            "Return" => useZh ? "回车 (Return)" : "Enter (Return)",
            "BackQuote" => "~ / ` (BackQuote)",
            "None" => useZh ? "无 (None)" : "None",
            "Mouse0" => useZh ? "鼠标左键 (Mouse0)" : "Left Mouse (Mouse0)",
            "Mouse1" => useZh ? "鼠标右键 (Mouse1)" : "Right Mouse (Mouse1)",
            "Mouse2" => useZh ? "鼠标中键 (Mouse2)" : "Middle Mouse (Mouse2)",
            _ => rawValue
        };
    }

    private UIElement BuildCfgEntryRow(string sectionName, CfgEntry entry, bool useZh)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x19, 0x24)),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(12, 10, 10, 10),
            Margin = new Thickness(0, 0, 0, 6)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });

        var left = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        var dirtyDot = new System.Windows.Shapes.Ellipse
        {
            Width = 6,
            Height = 6,
            Fill = (Brush)FindResource("AccentBlueBrush"),
            Margin = new Thickness(0, 0, 7, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };
        titleRow.Children.Add(dirtyDot);
        titleRow.Children.Add(new TextBlock
        {
            Text = CfgTranslationService.GetKeyDisplay(sectionName, entry.Key, useZh),
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap
        });
        left.Children.Add(titleRow);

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
                : FormatFriendlyCfgChoice(entry, entry.DefaultValue, useZh);
            meta.Add($"{LocalizationService.T("默认", "Default")}: {friendlyDef}");
        }
        if (entry.HasRange) meta.Add($"{LocalizationService.T("范围", "Range")}: {entry.RangeMin} ~ {entry.RangeMax}");
        if (meta.Count > 0)
            left.Children.Add(new TextBlock { Text = string.Join("  ·  ", meta), FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x6C, 0x7A, 0x91)), Margin = new Thickness(0, 3, 0, 0) });
        Grid.SetColumn(left, 0);
        grid.Children.Add(left);

        var resetBtn = new Button
        {
            Style = (Style)FindResource("IconGhostButton"),
            Width = 26,
            Height = 26,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = !string.IsNullOrEmpty(entry.DefaultValue)
                ? LocalizationService.T($"恢复默认：{FormatFriendlyCfgChoice(entry, entry.DefaultValue, useZh)}", $"Reset to default: {FormatFriendlyCfgChoice(entry, entry.DefaultValue, useZh)}")
                : string.Empty,
            Content = new System.Windows.Shapes.Path
            {
                Data = (Geometry)FindResource("IconResetGeo"),
                Width = 14,
                Height = 14,
                Stretch = Stretch.Uniform,
                Fill = new SolidColorBrush(Color.FromRgb(0x9A, 0xA6, 0xBA))
            }
        };

        void UpdateRowIndicators()
        {
            bool isModifiedFromFile = _cfgOriginalValues.TryGetValue(entry, out var orig) &&
                                      !string.Equals(entry.Value, orig, StringComparison.Ordinal);
            dirtyDot.Visibility = isModifiedFromFile ? Visibility.Visible : Visibility.Collapsed;

            bool differsFromDefault = !string.IsNullOrEmpty(entry.DefaultValue) &&
                                      !string.Equals(entry.Value, entry.DefaultValue, StringComparison.OrdinalIgnoreCase);
            resetBtn.Visibility = differsFromDefault ? Visibility.Visible : Visibility.Collapsed;
        }

        void NotifyValueChanged()
        {
            UpdateRowIndicators();
            if (!_suppressCfgEvents) RecomputeActiveCfgDirty();
        }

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
            toggle.Checked += (_, _) => { entry.Value = "true"; stateText.Text = onLabel; stateText.Foreground = SwitchOnTextBrush; NotifyValueChanged(); };
            toggle.Unchecked += (_, _) => { entry.Value = "false"; stateText.Text = offLabel; stateText.Foreground = SwitchOffTextBrush; NotifyValueChanged(); };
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
            var options = entry.AcceptableValues
                .Select(v => new CfgOptionItem(v, FormatFriendlyCfgChoice(entry, v, useZh)))
                .ToList();
            var matchedOpt = options.FirstOrDefault(o => o.RawValue.Equals(entry.Value, StringComparison.OrdinalIgnoreCase));
            var combo = new ComboBox
            {
                ItemsSource = options,
                DisplayMemberPath = nameof(CfgOptionItem.DisplayLabel),
                SelectedValuePath = nameof(CfgOptionItem.RawValue),
                SelectedValue = matchedOpt?.RawValue,
                VerticalAlignment = VerticalAlignment.Center
            };
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedValue is string val)
                {
                    entry.Value = val;
                    NotifyValueChanged();
                }
            };
            applyValue = v => combo.SelectedValue = options.FirstOrDefault(o => o.RawValue.Equals(v, StringComparison.OrdinalIgnoreCase))?.RawValue;
            editor = combo;
        }
        else
        {
            var tb = new TextBox { Text = entry.Value, Height = 32, Padding = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            if (entry.HasAcceptableValues)
            {
                tb.ToolTip = LocalizationService.T("可选值（逗号分隔多选）：", "Allowed values (comma-separated): ") + string.Join(", ", entry.AcceptableValues);
            }
            tb.TextChanged += (_, _) => { entry.Value = tb.Text; NotifyValueChanged(); };
            applyValue = v => tb.Text = v;
            editor = tb;
        }

        Grid.SetColumn(resetBtn, 1);
        grid.Children.Add(resetBtn);

        Grid.SetColumn(editor, 2);
        grid.Children.Add(editor);

        resetBtn.Click += (_, _) =>
        {
            if (string.IsNullOrEmpty(entry.DefaultValue)) return;
            entry.Value = entry.DefaultValue;
            applyValue?.Invoke(entry.DefaultValue);
            UpdateRowIndicators();
            if (!_suppressCfgEvents) RecomputeActiveCfgDirty();
        };

        UpdateRowIndicators();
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
            _cfgOriginalValues = _activeCfg.Sections
                .SelectMany(s => s.Entries)
                .ToDictionary(en => en, en => en.Value);
            MarkCfgDirty(false);
            RenderActiveCfg();
            ShowToast(LocalizationService.T($"已保存：{_activeCfg.FileName}", $"Saved: {_activeCfg.FileName}"));
            SetStatus(LocalizationService.T($"已保存：{_activeCfg.FileName}", $"Saved: {_activeCfg.FileName}"));
        }
        catch (Exception ex) { ShowError(LocalizationService.T("保存配置失败", "Failed to save config"), ex); }
    }

    private void ResetAllCfg_Click(object sender, RoutedEventArgs e)
    {
        CfgMorePopup.IsOpen = false;
        if (_activeCfg == null) return;
        if (ThemedMessageDialog.Show(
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
        if (changed > 0) RecomputeActiveCfgDirty();
        RenderActiveCfg();
        SetStatus(LocalizationService.T($"已将 {changed} 项恢复为默认值（请点“保存更改”）", $"Reset {changed} entries to default (click Save)"));
    }

    private void DeleteCfg_Click(object sender, RoutedEventArgs e)
    {
        CfgMorePopup.IsOpen = false;
        if (_activeCfg == null || !File.Exists(_activeCfg.FilePath)) return;
        var fileName = _activeCfg.FileName;
        var fullPath = _activeCfg.FilePath;
        if (ThemedMessageDialog.Show(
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
        CfgMorePopup.IsOpen = false;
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

    private void LogWrapCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (LogListBox == null) return;
        bool wrap = LogWrapCheck?.IsChecked == true;
        ScrollViewer.SetHorizontalScrollBarVisibility(LogListBox, wrap ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto);
        ApplyLogFilter();
    }

    private void LogScrollBottom_Click(object sender, RoutedEventArgs e)
    {
        if (LogListBox != null && LogListBox.Items.Count > 0)
        {
            LogListBox.ScrollIntoView(LogListBox.Items[^1]);
        }
    }

    private void LogErrorPill_Click(object sender, RoutedEventArgs e)
    {
        LogLevelCombo.SelectedIndex = LogLevelCombo.SelectedIndex == 2 ? 0 : 2;
    }

    private void LogWarnPill_Click(object sender, RoutedEventArgs e)
    {
        LogLevelCombo.SelectedIndex = LogLevelCombo.SelectedIndex == 1 ? 0 : 1;
    }

    private void RefreshLogs()
    {
        string? logPath = LogSourceCombo.SelectedIndex == 1
            ? LogService.GetUnityPlayerLogPath()
            : LogService.GetBepInExLogPath(_settings.GameDirectory);

        if (string.IsNullOrEmpty(logPath) || !File.Exists(logPath))
        {
            LogSourceCombo.ToolTip = LocalizationService.T("未找到日志文件", "Log file not found");
            _allLogLines = new List<LogLine>();
            LogListBox.ItemsSource = null;
            LogCountText.Text = LocalizationService.T("0 行", "0 lines");
            UpdateLogStatusPills(0, 0);
            return;
        }

        try
        {
            LogSourceCombo.ToolTip = logPath;
            _allLogLines = LogService.ReadLog(logPath);
            ApplyLogFilter();
            SetStatus($"已加载日志：{_allLogLines.Count} 行");
        }
        catch (Exception ex) { ShowError("读取日志失败", ex); }
    }

    private void UpdateLogStatusPills(int errCount, int warnCount)
    {
        if (LogErrorPillBtn == null || LogWarnPillBtn == null) return;
        int levelIdx = LogLevelCombo?.SelectedIndex ?? 0;

        LogErrorPillBtn.Content = $"Error ({errCount})";
        bool errActive = levelIdx == 2;
        if (errActive)
        {
            LogErrorPillBtn.Background = new SolidColorBrush(Color.FromRgb(0x4A, 0x1F, 0x24));
            LogErrorPillBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0x53, 0x53));
            LogErrorPillBtn.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC2, 0xC2));
        }
        else if (errCount > 0)
        {
            LogErrorPillBtn.Background = new SolidColorBrush(Color.FromRgb(0x2D, 0x19, 0x1C));
            LogErrorPillBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(0x7A, 0x35, 0x3B));
            LogErrorPillBtn.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0x99));
        }
        else
        {
            LogErrorPillBtn.Background = (Brush)FindResource("BgHoverBrush");
            LogErrorPillBtn.BorderBrush = (Brush)FindResource("BorderBrushDark");
            LogErrorPillBtn.Foreground = (Brush)FindResource("TextMutedBrush");
        }

        LogWarnPillBtn.Content = $"Warn ({warnCount})";
        bool warnActive = levelIdx == 1;
        if (warnActive)
        {
            LogWarnPillBtn.Background = new SolidColorBrush(Color.FromRgb(0x45, 0x34, 0x14));
            LogWarnPillBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0xA9, 0x3B));
            LogWarnPillBtn.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xE2, 0x9A));
        }
        else if (warnCount > 0)
        {
            LogWarnPillBtn.Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x23, 0x14));
            LogWarnPillBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(0x75, 0x59, 0x26));
            LogWarnPillBtn.Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xC8, 0x70));
        }
        else
        {
            LogWarnPillBtn.Background = (Brush)FindResource("BgHoverBrush");
            LogWarnPillBtn.BorderBrush = (Brush)FindResource("BorderBrushDark");
            LogWarnPillBtn.Foreground = (Brush)FindResource("TextMutedBrush");
        }
    }

    private void ApplyLogFilter()
    {
        var levelIndex = LogLevelCombo.SelectedIndex;
        var keyword = LogKeywordBox.Text.Trim();
        bool wrap = LogWrapCheck?.IsChecked == true;
        int errCount = _allLogLines.Count(l => l.Level is LogLevel.Error or LogLevel.Fatal);
        int warnCount = _allLogLines.Count(l => l.Level == LogLevel.Warning);
        UpdateLogStatusPills(errCount, warnCount);

        var filtered = _allLogLines
            .Where(l => levelIndex switch { 1 => l.Level is LogLevel.Warning or LogLevel.Error or LogLevel.Fatal, 2 => l.Level is LogLevel.Error or LogLevel.Fatal, _ => true })
            .Where(l => string.IsNullOrEmpty(keyword) || l.Text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .Select(l => new LogViewItem
            {
                LineNumber = l.LineNumber,
                Text = l.Text,
                WrapMode = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                ColorBrush = l.Level switch { LogLevel.Fatal => LogFatalBrush, LogLevel.Error => LogErrorBrush, LogLevel.Warning => LogWarnBrush, LogLevel.Message => LogMessageBrush, LogLevel.Debug => LogDebugBrush, _ => LogInfoBrush }
            })
            .ToList();

        LogListBox.ItemsSource = filtered;
        LogCountText.Text = LocalizationService.T($"显示 {filtered.Count} / {_allLogLines.Count} 行", $"Showing {filtered.Count} / {_allLogLines.Count} lines");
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
        if (string.IsNullOrEmpty(detected)) { ThemedMessageDialog.Show("未能自动检测到 Lost Castle 2 目录，请手动浏览选择。", "自动检测", MessageBoxButton.OK, MessageBoxImage.Information); return; }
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
        if (!GameLocator.ValidateGameDirectory(dlg.FolderName)) { ThemedMessageDialog.Show("所选目录中未找到 LostCastle2.exe。", "目录无效", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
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

    private void PositionWindowCenteredOverMain(Window win)
    {
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        win.Topmost = false;
        win.ShowInTaskbar = true;

        var workArea = SystemParameters.WorkArea;
        double ownerLeft = WindowState == WindowState.Maximized ? workArea.Left : Left;
        double ownerTop = WindowState == WindowState.Maximized ? workArea.Top : Top;
        double ownerWidth = WindowState == WindowState.Maximized ? workArea.Width : ActualWidth;
        double ownerHeight = WindowState == WindowState.Maximized ? workArea.Height : ActualHeight;

        double targetLeft = ownerLeft + (ownerWidth - win.Width) / 2.0;
        double targetTop = ownerTop + (ownerHeight - win.Height) / 2.0;

        win.Left = Math.Max(workArea.Left, Math.Min(targetLeft, workArea.Right - win.Width));
        win.Top = Math.Max(workArea.Top, Math.Min(targetTop, workArea.Bottom - win.Height));
    }

    private void OpenBuiltInLogin_Click(object sender, RoutedEventArgs e)
    {
        if (_visibleWebDialog != null)
        {
            try { _visibleWebDialog.Close(); } catch { }
            _visibleWebDialog = null;
        }

        var dlg = new NexusWebDialog(
            "https://users.nexusmods.com/auth/sign_in",
            "登录 Nexus Mods 账号",
            "请在此登录一次 Nexus Mods 账号（Cookie 自动保存在软件内，登录完成后直接关闭此窗口即可）。",
            _paths.WebView2DataDir,
            autoCloseOnDownloadComplete: false);
        PositionWindowCenteredOverMain(dlg);

        dlg.ExternalFallbackRequested += () =>
        {
            if (_visibleWebDialog == dlg) _visibleWebDialog = null;
            OpenUrl("https://users.nexusmods.com/auth/sign_in");
        };

        dlg.Closed += (_, _) =>
        {
            if (_visibleWebDialog == dlg) _visibleWebDialog = null;
            SetStatus("内置登录窗口已关闭");
        };

        _visibleWebDialog = dlg;
        dlg.Show();
        dlg.Activate();
    }

    private void ClearWebViewCache_Click(object sender, RoutedEventArgs e)
    {
        if (ThemedMessageDialog.Show("确定要清除内置浏览器的登录状态与缓存吗？（可用于切换其他 Nexus 账号）", "清除登录缓存", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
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
        ThemedMessageDialog.Show(msg, valid ? "验证成功" : "验证失败", MessageBoxButton.OK, valid ? MessageBoxImage.Information : MessageBoxImage.Warning);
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
            ThemedMessageDialog.Show(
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
        if (ThemedMessageDialog.Show(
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

            ThemedMessageDialog.Show(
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

    private void HelpTab_Checked(object sender, RoutedEventArgs e)
    {
        if (HelpGroupGeneral == null) return;
        HelpGroupGeneral.Visibility = HelpTabGeneral.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        HelpGroupLaunch.Visibility = HelpTabLaunch.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        HelpGroupNotLoading.Visibility = HelpTabNotLoading.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        HelpGroupUpdates.Visibility = HelpTabUpdates.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        HelpScrollViewer?.ScrollToTop();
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
        if (CleanModCacheBtn != null) CleanModCacheBtn.IsEnabled = count > 0;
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
        if (ThemedMessageDialog.Show(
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
        _selectedOnlineCardId = card.CardId;
        _selectedInstalledKeyId = null;
        _detailData = null;
        UpdateCardSelectionStates();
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
        _selectedInstalledKeyId = card.KeyId;
        _selectedOnlineCardId = null;
        _detailData = null;
        UpdateCardSelectionStates();
        EnsureDetailDrawerVisible();
        PopulateDetailDrawerHeader();
        _ = LoadDetailDrawerRemoteAsync(
            card.NexusModId,
            string.IsNullOrWhiteSpace(card.GitHubRepo) ? null : card.GitHubRepo,
            card.DetailSummary);
    }

    private void UpdateCardSelectionStates()
    {
        foreach (var c in _installedCards)
            c.IsSelected = !string.IsNullOrEmpty(_selectedInstalledKeyId) &&
                           string.Equals(c.KeyId, _selectedInstalledKeyId, StringComparison.OrdinalIgnoreCase);

        foreach (var c in _renderedOnlineCards)
            c.IsSelected = !string.IsNullOrEmpty(_selectedOnlineCardId) &&
                           string.Equals(c.CardId, _selectedOnlineCardId, StringComparison.OrdinalIgnoreCase);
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
        _selectedInstalledKeyId = null;
        _selectedOnlineCardId = null;
        UpdateCardSelectionStates();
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
                DetailPrimaryBtn.Style = (Style)FindResource("PrimaryButton");
                DetailPrimaryBtn.IsEnabled = true;
            }
            else
            {
                DetailPrimaryBtn.Content = _detailInstalledMod.Enabled
                    ? LocalizationService.T("禁用 Mod", "Disable")
                    : LocalizationService.T("启用 Mod", "Enable");
                DetailPrimaryBtn.Style = (Style)FindResource(_detailInstalledMod.Enabled ? "SecondaryButton" : "PrimaryButton");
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
            DetailPrimaryBtn.Content = onlineCard?.ActionText ?? LocalizationService.T("安装", "Install");
            DetailPrimaryBtn.IsEnabled = onlineCard?.ActionEnabled ?? true;
            DetailPrimaryBtn.Style = (Style)FindResource(onlineCard?.IsInstalledUpToDate == true ? "InstalledStatusButton" : "PrimaryButton");
            DetailWebBtn.Visibility = Visibility.Visible;
            DetailCopyLinkBtn.Visibility = (_detailOnlineMod.IsGitHub || _detailOnlineMod.ModId > 0)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        DetailTitleText.Text = name;
        DetailInitialLetter.Text = string.IsNullOrWhiteSpace(name) ? "M" : name.Trim()[0].ToString().ToUpperInvariant();
        DetailThumbImage.Source = thumb;

        DetailMetaPanel.Children.Clear();
        if (!string.IsNullOrWhiteSpace(author))
        {
            DetailMetaPanel.Children.Add(new TextBlock
            {
                Text = author,
                FontSize = 11.5,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(0, 0, 10, 1)
            });
        }
        var vdParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(version)) vdParts.Add(version);
        if (updated != default) vdParts.Add(updated.ToString("yyyy-MM-dd"));
        if (vdParts.Count > 0)
        {
            DetailMetaPanel.Children.Add(new TextBlock
            {
                Text = string.Join(" · ", vdParts),
                FontSize = 11.5,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(0, 0, 0, 1)
            });
        }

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

        var cleanSummary = (_settings.TranslateDescriptions || LocalizationService.IsEnglish)
            ? ModTranslationService.ExtractSingleLanguageSummary(summary, preferChinese: !LocalizationService.IsEnglish)
            : summary;

        if (!string.IsNullOrWhiteSpace(cleanSummary))
        {
            DetailSummaryText.Text = cleanSummary;
            DetailSummaryCard.Visibility = Visibility.Visible;
        }
        else
        {
            DetailSummaryCard.Visibility = Visibility.Collapsed;
        }

        DetailReadmeRichBox.Document = BuildMarkdownFlowDocument(cleanSummary);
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
            var rawMd = !string.IsNullOrWhiteSpace(_detailData?.RawMarkdown)
                ? _detailData!.RawMarkdown
                : _detailData?.FullDescription;
            var content = !string.IsNullOrWhiteSpace(rawMd)
                ? rawMd
                : (DetailSummaryCard.Visibility == Visibility.Visible
                    ? LocalizationService.T("（暂无更多远程介绍）", "(No additional remote description)")
                    : LocalizationService.T("（暂无简介）", "(No description)"));
            DetailReadmeRichBox.Document = BuildMarkdownFlowDocument(content);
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
                    Style = (Style)FindResource(dep.IsOptionalOrExternal ? "SecondaryButton" : "PrimaryButton"),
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

    // ==================== HOVER DESCRIPTION TOOLTIP ENRICHMENT ====================

    private string BuildHoverDescription(string? baseSummary, ModDetailData? cachedDetail)
    {
        var summary = (baseSummary ?? string.Empty).Trim();
        if (cachedDetail == null || !cachedDetail.LoadedFromRemote || string.IsNullOrWhiteSpace(cachedDetail.FullDescription))
        {
            return string.IsNullOrWhiteSpace(summary)
                ? LocalizationService.T("（暂无简介）", "(No description)")
                : summary;
        }

        var cleanFull = NormalizeHoverText(cachedDetail.FullDescription, 520);
        if (string.IsNullOrWhiteSpace(cleanFull))
        {
            return summary;
        }

        if (_settings.TranslateDescriptions &&
            ModTranslationService.IsMostlyChinese(summary) &&
            !ModTranslationService.IsMostlyChinese(cleanFull))
        {
            var preview = NormalizeHoverText(cachedDetail.FullDescription, 260);
            if (!string.IsNullOrWhiteSpace(summary) && !cleanFull.Contains(summary, StringComparison.OrdinalIgnoreCase))
            {
                return $"{summary}\n\n{preview}";
            }
        }

        if (!string.IsNullOrWhiteSpace(summary) && cleanFull.Length < summary.Length)
        {
            return summary;
        }

        return cleanFull;
    }

    private static string NormalizeHoverText(string raw, int maxChars)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var lines = raw.Replace("\r\n", "\n").Split('\n')
            .Select(l => l.Trim())
            .Where(l => !string.IsNullOrWhiteSpace(l) &&
                        !l.StartsWith("![", StringComparison.Ordinal) &&
                        !l.StartsWith("---", StringComparison.Ordinal) &&
                        !l.StartsWith("```", StringComparison.Ordinal))
            .Select(l => l.TrimStart('#', '>', '-', '*', ' '))
            .Where(l => !string.IsNullOrWhiteSpace(l));

        var joined = string.Join("\n", lines).Trim();
        if (joined.Length <= maxChars) return joined;
        return joined[..maxChars].TrimEnd() + "…";
    }

    private void InstalledCard_ToolTipOpening(object sender, ToolTipEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not InstalledCardItem card) return;
        string cacheKey = !string.IsNullOrWhiteSpace(card.GitHubRepo)
            ? $"gh:{card.GitHubRepo}"
            : (card.NexusModId.HasValue ? $"nx:{card.NexusModId.Value}" : string.Empty);
        if (string.IsNullOrEmpty(cacheKey)) return;

        var cached = ModDetailService.TryGetCached(cacheKey);
        if (cached != null)
        {
            card.HoverDescription = BuildHoverDescription(card.DetailSummary, cached);
            return;
        }

        if (!_hoverDetailFetching.Add(cacheKey)) return;
        _ = FetchHoverDetailForInstalledAsync(card, cacheKey);
    }

    private async Task FetchHoverDetailForInstalledAsync(InstalledCardItem card, string cacheKey)
    {
        try
        {
            var data = await ModDetailService.FetchDetailAsync(
                card.NexusModId,
                string.IsNullOrWhiteSpace(card.GitHubRepo) ? null : card.GitHubRepo,
                card.DetailSummary,
                _ipcCts.Token);
            if (!data.LoadedFromRemote) return;
            await Dispatcher.InvokeAsync(() =>
            {
                card.HoverDescription = BuildHoverDescription(card.DetailSummary, data);
            });
        }
        catch { }
        finally
        {
            _hoverDetailFetching.Remove(cacheKey);
        }
    }

    private void OnlineCard_ToolTipOpening(object sender, ToolTipEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not OnlineCardItem card) return;
        string cacheKey = card.CardId;
        if (string.IsNullOrEmpty(cacheKey)) return;

        var cached = ModDetailService.TryGetCached(cacheKey);
        if (cached != null)
        {
            card.HoverDescription = BuildHoverDescription(card.DisplaySummary, cached);
            return;
        }

        if (!_hoverDetailFetching.Add(cacheKey)) return;
        _ = FetchHoverDetailForOnlineAsync(card, cacheKey);
    }

    private async Task FetchHoverDetailForOnlineAsync(OnlineCardItem card, string cacheKey)
    {
        try
        {
            var data = await ModDetailService.FetchDetailAsync(
                card.Info.IsGitHub ? null : card.Info.ModId,
                card.Info.IsGitHub ? card.Info.GitHubRepo : null,
                card.DisplaySummary,
                _ipcCts.Token);
            if (!data.LoadedFromRemote) return;
            await Dispatcher.InvokeAsync(() =>
            {
                card.HoverDescription = BuildHoverDescription(card.DisplaySummary, data);
            });
        }
        catch { }
        finally
        {
            _hoverDetailFetching.Remove(cacheKey);
        }
    }

    private void DetailReadmeRichBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not UIElement el) return;
        e.Handled = true;
        var wheelEvent = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = el
        };
        if (VisualTreeHelper.GetParent(el) is UIElement parent)
            parent.RaiseEvent(wheelEvent);
    }

    private static readonly HashSet<string> CommonSectionTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        "模组介绍", "功能介绍", "功能特点", "安装说明", "安装方法", "使用方法", "使用说明",
        "配置说明", "注意事项", "兼容性", "常见问题", "更新说明", "更新日志", "开源协议",
        "Features", "Installation", "Usage", "Configuration", "Notes", "Compatibility",
        "Changelog", "Requirements", "FAQ", "License"
    };

    private static readonly Regex StandaloneBoldHeadingRegex = new(
        @"^\*\*([^*\r\n]{2,60})\*\*$",
        RegexOptions.Compiled);

    private static readonly Regex AutoPathChipRegex = new(
        @"(BepInEx\\[^\s，。、；：）\)]+|BepInEx/[^\s，。、；：）\)]+|\b[\w.-]+\.(?:exe|dll|cfg|json|zip|rar|7z)\b)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ProtectedInlineSpanRegex = new(
        @"(`[^`]+`|\[[^\]]+\]\(https?://[^)\s]+\))",
        RegexOptions.Compiled);

    private static string AutoWrapInlineCodePaths(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var sb = new System.Text.StringBuilder(text.Length + 16);
        int last = 0;
        foreach (Match m in ProtectedInlineSpanRegex.Matches(text))
        {
            if (m.Index > last)
            {
                sb.Append(AutoPathChipRegex.Replace(text[last..m.Index], "`$1`"));
            }
            sb.Append(m.Value);
            last = m.Index + m.Length;
        }
        if (last < text.Length)
        {
            sb.Append(AutoPathChipRegex.Replace(text[last..], "`$1`"));
        }
        return sb.ToString();
    }

    private static bool LooksLikePlainHeading(string trimmed, bool isFirstNonEmpty, string? nextNonEmpty)
    {
        if (string.IsNullOrWhiteSpace(trimmed)) return false;
        if (Regex.IsMatch(trimmed, @"[。.!?！？；;：:]$")) return false;
        if (CommonSectionTitles.Contains(trimmed)) return true;
        if (isFirstNonEmpty && trimmed.Length <= 42 && !string.IsNullOrWhiteSpace(nextNonEmpty)) return true;
        return false;
    }

    private FlowDocument BuildMarkdownFlowDocument(string? markdown)
    {
        var doc = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
            FontSize = 12.2,
            Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xD3, 0xE5)),
            LineHeight = 19.5
        };

        if (string.IsNullOrWhiteSpace(markdown)) return doc;

        var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        bool inCodeBlock = false;
        bool seenNonEmpty = false;
        var codeBuf = new List<string>();
        List? activeList = null;

        string? PeekNextNonEmpty(int fromIndex)
        {
            for (int j = fromIndex + 1; j < lines.Length; j++)
            {
                var t = lines[j].Trim();
                if (!string.IsNullOrWhiteSpace(t)) return t;
            }
            return null;
        }

        void FlushList() => activeList = null;
        void FlushCode()
        {
            if (codeBuf.Count == 0) return;
            var p = new Paragraph
            {
                Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x13, 0x1C)),
                Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xD4, 0xFF)),
                FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
                FontSize = 11.4,
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 4, 0, 8),
                LineHeight = 17
            };
            p.Inlines.Add(new Run(string.Join("\n", codeBuf)));
            doc.Blocks.Add(p);
            codeBuf.Clear();
        }

        for (int i = 0; i < lines.Length; i++)
        {
            var rawLine = lines[i];
            var trimmed = rawLine.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                FlushList();
                if (inCodeBlock) FlushCode();
                inCodeBlock = !inCodeBlock;
                continue;
            }
            if (inCodeBlock)
            {
                codeBuf.Add(rawLine);
                continue;
            }
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                if (activeList != null)
                {
                    var nextLine = PeekNextNonEmpty(i);
                    if (nextLine != null &&
                        ((activeList.MarkerStyle == TextMarkerStyle.Decimal && Regex.IsMatch(nextLine, @"^\d+\.\s+")) ||
                         (activeList.MarkerStyle == TextMarkerStyle.Disc && Regex.IsMatch(nextLine, @"^(?:[-*•])\s+"))))
                    {
                        continue;
                    }
                }
                FlushList();
                continue;
            }

            bool isFirstNonEmpty = !seenNonEmpty;
            seenNonEmpty = true;

            var boldHeadingMatch = StandaloneBoldHeadingRegex.Match(trimmed);
            bool isExplicitHeading = Regex.IsMatch(trimmed, @"^#{1,6}\s+") || trimmed.StartsWith("▌ ", StringComparison.Ordinal);
            bool isPlainHeading = !isExplicitHeading && !boldHeadingMatch.Success &&
                                  !Regex.IsMatch(trimmed, @"^(?:[-*•]|\d+\.)\s+") &&
                                  LooksLikePlainHeading(trimmed, isFirstNonEmpty, PeekNextNonEmpty(i));

            if (isExplicitHeading || boldHeadingMatch.Success || isPlainHeading)
            {
                FlushList();
                int level = 2;
                string titleText = trimmed;
                if (trimmed.StartsWith("▌ ", StringComparison.Ordinal))
                {
                    titleText = trimmed[2..].Trim();
                }
                else if (isExplicitHeading)
                {
                    var hm = Regex.Match(trimmed, @"^(#{1,6})\s+(.*)$");
                    level = hm.Groups[1].Value.Length;
                    titleText = hm.Groups[2].Value.Trim();
                }
                else if (boldHeadingMatch.Success)
                {
                    level = 3;
                    titleText = boldHeadingMatch.Groups[1].Value.Trim();
                }
                else
                {
                    level = isFirstNonEmpty && !CommonSectionTitles.Contains(trimmed) ? 2 : 3;
                }

                var hp = new Paragraph
                {
                    FontSize = level <= 1 ? 14.5 : (level == 2 ? 13.5 : 12.8),
                    FontWeight = FontWeights.SemiBold,
                    Foreground = level <= 2
                        ? new SolidColorBrush(Color.FromRgb(0xE8, 0xF0, 0xFE))
                        : new SolidColorBrush(Color.FromRgb(0xAE, 0xC9, 0xF5)),
                    Margin = new Thickness(0, doc.Blocks.Count == 0 ? 0 : 10, 0, 4),
                    LineHeight = 20
                };
                AppendInlineMarkdown(hp.Inlines, AutoWrapInlineCodePaths(titleText));
                doc.Blocks.Add(hp);
                continue;
            }

            var bulletMatch = Regex.Match(trimmed, @"^(?:[-*•])\s+(.*)$");
            if (bulletMatch.Success)
            {
                if (activeList == null || activeList.MarkerStyle != TextMarkerStyle.Disc)
                {
                    activeList = new List
                    {
                        MarkerStyle = TextMarkerStyle.Disc,
                        Margin = new Thickness(16, 2, 0, 6),
                        Padding = new Thickness(0)
                    };
                    doc.Blocks.Add(activeList);
                }
                var lp = new Paragraph { Margin = new Thickness(0, 1, 0, 2), LineHeight = 19 };
                AppendInlineMarkdown(lp.Inlines, AutoWrapInlineCodePaths(bulletMatch.Groups[1].Value));
                activeList.ListItems.Add(new ListItem(lp));
                continue;
            }

            var numMatch = Regex.Match(trimmed, @"^(\d+)\.\s+(.*)$");
            if (numMatch.Success)
            {
                if (activeList == null || activeList.MarkerStyle != TextMarkerStyle.Decimal)
                {
                    int startIdx = int.TryParse(numMatch.Groups[1].Value, out var parsedNum) && parsedNum > 0
                        ? parsedNum
                        : 1;
                    activeList = new List
                    {
                        MarkerStyle = TextMarkerStyle.Decimal,
                        StartIndex = startIdx,
                        Margin = new Thickness(18, 2, 0, 6),
                        Padding = new Thickness(0)
                    };
                    doc.Blocks.Add(activeList);
                }
                var lp = new Paragraph { Margin = new Thickness(0, 1, 0, 2), LineHeight = 19 };
                AppendInlineMarkdown(lp.Inlines, AutoWrapInlineCodePaths(numMatch.Groups[2].Value));
                activeList.ListItems.Add(new ListItem(lp));
                continue;
            }

            FlushList();
            var para = new Paragraph { Margin = new Thickness(0, 0, 0, 6), LineHeight = 19.5 };
            AppendInlineMarkdown(para.Inlines, AutoWrapInlineCodePaths(trimmed));
            doc.Blocks.Add(para);
        }

        if (inCodeBlock) FlushCode();
        return doc;
    }

    private static readonly Regex InlineMdRegex = new(
        @"(`[^`]+`|\*\*[^*]+\*\*|\[[^\]]+\]\(https?://[^)\s]+\))",
        RegexOptions.Compiled);

    private void AppendInlineMarkdown(InlineCollection inlines, string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        int lastIdx = 0;
        foreach (Match m in InlineMdRegex.Matches(text))
        {
            if (m.Index > lastIdx)
                inlines.Add(new Run(text[lastIdx..m.Index]));

            var tok = m.Value;
            if (tok.StartsWith('`') && tok.EndsWith('`') && tok.Length >= 2)
            {
                var codeText = tok[1..^1].Trim().Replace(' ', '\u00A0');
                var codeRun = new Run($"\u00A0{codeText}\u00A0")
                {
                    FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
                    FontSize = 11.4,
                    Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x2A, 0x3F)),
                    Foreground = new SolidColorBrush(Color.FromRgb(0x9D, 0xC0, 0xFF))
                };
                inlines.Add(codeRun);
            }
            else if (tok.StartsWith("**", StringComparison.Ordinal) && tok.EndsWith("**", StringComparison.Ordinal) && tok.Length >= 4)
            {
                inlines.Add(new Run(tok[2..^2])
                {
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xEC, 0xF5))
                });
            }
            else
            {
                var lm = Regex.Match(tok, @"^\[([^\]]+)\]\((https?://[^)\s]+)\)$");
                if (lm.Success)
                {
                    var url = lm.Groups[2].Value;
                    var hl = new Hyperlink(new Run(lm.Groups[1].Value))
                    {
                        Foreground = new SolidColorBrush(Color.FromRgb(0x6E, 0xA8, 0xFE)),
                        TextDecorations = null,
                        Cursor = Cursors.Hand
                    };
                    hl.Click += (_, _) =>
                    {
                        try { OpenUrl(url); } catch { }
                    };
                    inlines.Add(hl);
                }
                else
                {
                    inlines.Add(new Run(tok));
                }
            }

            lastIdx = m.Index + m.Length;
        }
        if (lastIdx < text.Length)
            inlines.Add(new Run(text[lastIdx..]));
    }

    private void SetFormattedHelpText(TextBlock tb, string text)
    {
        if (tb == null) return;
        tb.Inlines.Clear();
        var lines = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) tb.Inlines.Add(new LineBreak());
            AppendInlineMarkdown(tb.Inlines, lines[i]);
        }
    }

    private void SetFormattedContent(ContentControl control, string text)
    {
        if (control == null) return;
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap };
        SetFormattedHelpText(tb, text);
        control.Content = tb;
    }

    // ==================== HELPERS ====================

    private static void OpenFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!Directory.Exists(path)) { ThemedMessageDialog.Show($"目录不存在：{path}", "提示", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    private static void OpenUrl(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    private void ShowError(string title, Exception ex)
    {
        SetStatus($"{title}：{ex.Message}");
        ThemedMessageDialog.Show(ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
