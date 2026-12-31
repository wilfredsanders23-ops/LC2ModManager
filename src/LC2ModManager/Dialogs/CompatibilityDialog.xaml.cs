using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LC2ModManager.Models;
using LC2ModManager.Services;

namespace LC2ModManager.Dialogs;

public sealed class AffectedModMiniCard
{
    public string RawText { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string VersionLabel { get; init; } = string.Empty;
    public Visibility VersionVisibility => string.IsNullOrWhiteSpace(VersionLabel) ? Visibility.Collapsed : Visibility.Visible;
    public string InitialLetter => string.IsNullOrWhiteSpace(Name) ? "M" : Name.Trim()[0].ToString().ToUpperInvariant();
    public ImageSource? ThumbnailSource { get; init; }
    public InstalledCardItem? MatchedInstalledCard { get; init; }
    public int? NexusModId { get; init; }
    public string? GitHubRepo { get; init; }
    public string JumpToolTip => MatchedInstalledCard != null
        ? LocalizationService.T("点击跳转至「已安装 Mod」并展开详情", "Click to locate in Installed Mods and open details")
        : LocalizationService.T("点击跳转至「在线商店」搜索该 Mod", "Click to search this mod in Online Store");
}

public sealed class CompatibilityIssueViewItem
{
    private static readonly Brush ErrorAccent = new SolidColorBrush(Color.FromRgb(0xE5, 0x53, 0x53));
    private static readonly Brush ErrorBg = new SolidColorBrush(Color.FromRgb(0x38, 0x1E, 0x22));
    private static readonly Brush WarnAccent = new SolidColorBrush(Color.FromRgb(0xE5, 0xA9, 0x3B));
    private static readonly Brush WarnBg = new SolidColorBrush(Color.FromRgb(0x3A, 0x2F, 0x15));
    private static readonly Brush InfoAccent = new SolidColorBrush(Color.FromRgb(0x4F, 0x8C, 0xFF));
    private static readonly Brush InfoBg = new SolidColorBrush(Color.FromRgb(0x1B, 0x2A, 0x42));

    public CompatibilityIssue SourceIssue { get; init; } = new();
    public List<AffectedModMiniCard> AffectedModCards { get; init; } = new();
    public Visibility AffectedModsVisibility => AffectedModCards.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string Category => SourceIssue.Category;
    public string Title => SourceIssue.Title;
    public string Detail => SourceIssue.Detail;
    public string SuggestionLine => string.IsNullOrWhiteSpace(SourceIssue.Suggestion)
        ? string.Empty
        : $"{LocalizationService.T("建议：", "Suggestion: ")}{SourceIssue.Suggestion}";
    public Visibility SuggestionVisibility => string.IsNullOrWhiteSpace(SourceIssue.Suggestion) ? Visibility.Collapsed : Visibility.Visible;
    public string SeverityLabel => SourceIssue.Severity switch
    {
        CompatibilitySeverity.Error => LocalizationService.T("严重", "Error"),
        CompatibilitySeverity.Warning => LocalizationService.T("警告", "Warning"),
        _ => LocalizationService.T("提示", "Info")
    };
    public Brush AccentBrush => SourceIssue.Severity switch
    {
        CompatibilitySeverity.Error => ErrorAccent,
        CompatibilitySeverity.Warning => WarnAccent,
        _ => InfoAccent
    };
    public Brush SeverityBgBrush => SourceIssue.Severity switch
    {
        CompatibilitySeverity.Error => ErrorBg,
        CompatibilitySeverity.Warning => WarnBg,
        _ => InfoBg
    };
    public Visibility ActionVisibility => SourceIssue.QuickActionKind != CompatibilityQuickActionKind.None &&
                                          !string.IsNullOrWhiteSpace(SourceIssue.QuickActionLabel)
        ? Visibility.Visible
        : Visibility.Collapsed;
    public string ActionLabel => SourceIssue.QuickActionLabel;
}

public partial class CompatibilityDialog : Window
{
    private static readonly Regex ModIdSuffixRegex = new(@"\(#(\d+)\)\s*$", RegexOptions.Compiled);

    private readonly Func<CompatibilityReport> _recheckCallback;
    private readonly Func<CompatibilityIssue, bool> _quickActionCallback;
    private readonly Func<IReadOnlyList<InstalledCardItem>>? _installedCardsProvider;

    public AffectedModMiniCard? PendingJumpCard { get; private set; }

    public CompatibilityDialog(
        CompatibilityReport initialReport,
        Func<CompatibilityReport> recheckCallback,
        Func<CompatibilityIssue, bool> quickActionCallback,
        Func<IReadOnlyList<InstalledCardItem>>? installedCardsProvider = null)
    {
        InitializeComponent();
        DarkTitleBarHelper.EnableDarkTitleBar(this);
        _recheckCallback = recheckCallback;
        _quickActionCallback = quickActionCallback;
        _installedCardsProvider = installedCardsProvider;

        Title = LocalizationService.T("兼容性检测", "Compatibility Check");
        HeaderTitleText.Text = LocalizationService.T("Mod 兼容性检测报告", "Mod Compatibility Report");
        CleanBannerText.Text = LocalizationService.T(
            "✅ 当前启用的 Mod 组合未发现冲突或严重兼容性问题！",
            "✅ No conflicts or critical compatibility issues found!");
        NoItemsHint.Text = LocalizationService.T("当前没有需要关注的检测项。", "Nothing to report.");
        FooterTipText.Text = LocalizationService.T(
            "提示：点击模组卡片可直接跳转定位；开关模组或切换方案后可点击「重新检测」实时更新结果。",
            "Tip: Click a mod card to jump to it; click 'Recheck' after toggling mods or switching profiles.");
        RecheckBtn.Content = LocalizationService.T("重新检测", "Recheck");
        CloseBtn.Content = LocalizationService.T("关闭", "Close");

        RenderReport(initialReport);
    }

    private void RenderReport(CompatibilityReport report)
    {
        var installedCards = _installedCardsProvider?.Invoke() ?? Array.Empty<InstalledCardItem>();
        int enabledMods = installedCards.Count(c => c.Enabled);
        SubtitleText.Text = enabledMods > 0
            ? LocalizationService.T(
                $"已扫描 {enabledMods} 个启用模组（共 {report.TotalEnabledPlugins} 个插件 DLL） · 检测时间 {report.CheckedAt:HH:mm:ss}",
                $"Scanned {enabledMods} enabled mods ({report.TotalEnabledPlugins} plugin DLLs) · Checked {report.CheckedAt:HH:mm:ss}")
            : LocalizationService.T(
                $"已扫描 {report.TotalEnabledPlugins} 个启用插件 DLL · 检测时间 {report.CheckedAt:HH:mm:ss}",
                $"Scanned {report.TotalEnabledPlugins} enabled plugin DLLs · Checked {report.CheckedAt:HH:mm:ss}");

        ApplyStatusPillStyle(
            ErrorPillBorder, ErrorPillText,
            LocalizationService.T($"严重冲突 {report.ErrorCount}", $"Errors {report.ErrorCount}"),
            report.ErrorCount > 0,
            Color.FromRgb(0x38, 0x1E, 0x22), Color.FromRgb(0xE5, 0x53, 0x53), Color.FromRgb(0xFF, 0x9E, 0x9E));
        ApplyStatusPillStyle(
            WarnPillBorder, WarnPillText,
            LocalizationService.T($"警告提醒 {report.WarningCount}", $"Warnings {report.WarningCount}"),
            report.WarningCount > 0,
            Color.FromRgb(0x3A, 0x2F, 0x15), Color.FromRgb(0xE5, 0xA9, 0x3B), Color.FromRgb(0xFF, 0xD8, 0x7A));
        ApplyStatusPillStyle(
            InfoPillBorder, InfoPillText,
            LocalizationService.T($"联机/提示 {report.InfoCount}", $"Info {report.InfoCount}"),
            report.InfoCount > 0,
            Color.FromRgb(0x1B, 0x2A, 0x42), Color.FromRgb(0x4F, 0x8C, 0xFF), Color.FromRgb(0xA9, 0xC8, 0xFF));

        CleanBanner.Visibility = report.IsClean ? Visibility.Visible : Visibility.Collapsed;

        var items = report.Issues.Select(i => new CompatibilityIssueViewItem
        {
            SourceIssue = i,
            AffectedModCards = BuildMiniCards(i.AffectedMods, installedCards)
        }).ToList();

        IssuesListControl.ItemsSource = items;
        NoItemsHint.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Height = items.Count <= 1 ? 500 : 600;
    }

    private static void ApplyStatusPillStyle(
        Border border,
        TextBlock label,
        string text,
        bool isActive,
        Color activeBg,
        Color activeBorder,
        Color activeFg)
    {
        label.Text = text;
        if (isActive)
        {
            border.Background = new SolidColorBrush(activeBg);
            border.BorderBrush = new SolidColorBrush(activeBorder);
            label.Foreground = new SolidColorBrush(activeFg);
        }
        else
        {
            border.Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x21, 0x2E));
            border.BorderBrush = new SolidColorBrush(Color.FromRgb(0x2D, 0x37, 0x4B));
            label.Foreground = new SolidColorBrush(Color.FromRgb(0x7D, 0x8A, 0xA0));
        }
    }

    private static List<AffectedModMiniCard> BuildMiniCards(
        IEnumerable<string> rawAffected,
        IReadOnlyList<InstalledCardItem> installedCards)
    {
        var result = new List<AffectedModMiniCard>();
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in rawAffected)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var cleaned = raw.Trim();

            InstalledCardItem? matched = null;

            // 1. Exact name match
            matched = installedCards.FirstOrDefault(c =>
                string.Equals(c.Name, cleaned, StringComparison.OrdinalIgnoreCase));

            // 2. Match by "(#<modId>)" suffix
            if (matched == null)
            {
                var idMatch = ModIdSuffixRegex.Match(cleaned);
                if (idMatch.Success && int.TryParse(idMatch.Groups[1].Value, out int modId))
                {
                    matched = installedCards.FirstOrDefault(c => c.NexusModId == modId);
                }
            }

            // 3. Match by plugin RelativeKey or manual plugin path
            if (matched == null)
            {
                matched = installedCards.FirstOrDefault(c =>
                    (c.ManualPlugin != null && string.Equals(c.ManualPlugin.RelativeKey, cleaned, StringComparison.OrdinalIgnoreCase)) ||
                    (c.TrackedRecord != null && c.TrackedRecord.PluginKeys.Any(k => string.Equals(k, cleaned, StringComparison.OrdinalIgnoreCase))));
            }

            if (matched != null)
            {
                if (!seenNames.Add(matched.Name)) continue;
                result.Add(new AffectedModMiniCard
                {
                    RawText = cleaned,
                    Name = matched.Name,
                    VersionLabel = matched.VersionLabel,
                    ThumbnailSource = matched.ThumbnailSource,
                    MatchedInstalledCard = matched,
                    NexusModId = matched.NexusModId,
                    GitHubRepo = matched.GitHubRepo
                });
            }
            else
            {
                if (!seenNames.Add(cleaned)) continue;
                int? parsedModId = null;
                var idMatch = ModIdSuffixRegex.Match(cleaned);
                if (idMatch.Success && int.TryParse(idMatch.Groups[1].Value, out int mid))
                {
                    parsedModId = mid;
                }
                result.Add(new AffectedModMiniCard
                {
                    RawText = cleaned,
                    Name = cleaned,
                    NexusModId = parsedModId
                });
            }
        }

        return result;
    }

    private void ModMiniCard_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not AffectedModMiniCard card) return;
        PendingJumpCard = card;
        Close();
    }

    private void QuickAction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not CompatibilityIssue issue) return;
        bool shouldClose = _quickActionCallback(issue);
        if (shouldClose)
        {
            Close();
            return;
        }
        RenderReport(_recheckCallback());
    }

    private void Recheck_Click(object sender, RoutedEventArgs e)
    {
        RenderReport(_recheckCallback());
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
