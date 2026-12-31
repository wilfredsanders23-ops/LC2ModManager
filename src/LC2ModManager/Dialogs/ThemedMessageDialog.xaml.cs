using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LC2ModManager.Services;

namespace LC2ModManager.Dialogs;

public partial class ThemedMessageDialog : Window
{
    public MessageBoxResult Result { get; private set; } = MessageBoxResult.None;

    private static readonly Brush InfoBg = Freeze(Color.FromRgb(0x18, 0x28, 0x42));
    private static readonly Brush InfoBorder = Freeze(Color.FromRgb(0x36, 0x5A, 0x99));
    private static readonly Brush InfoFg = Freeze(Color.FromRgb(0x7E, 0xB2, 0xFF));

    private static readonly Brush WarnBg = Freeze(Color.FromRgb(0x38, 0x2B, 0x13));
    private static readonly Brush WarnBorder = Freeze(Color.FromRgb(0xA6, 0x7A, 0x2A));
    private static readonly Brush WarnFg = Freeze(Color.FromRgb(0xFF, 0xCE, 0x6B));

    private static readonly Brush ErrorBg = Freeze(Color.FromRgb(0x38, 0x1B, 0x1E));
    private static readonly Brush ErrorBorder = Freeze(Color.FromRgb(0xA3, 0x3A, 0x3A));
    private static readonly Brush ErrorFg = Freeze(Color.FromRgb(0xFF, 0x85, 0x85));

    private static Brush Freeze(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public ThemedMessageDialog(
        string message,
        string title,
        MessageBoxButton buttons,
        MessageBoxImage image)
    {
        InitializeComponent();
        DarkTitleBarHelper.EnableDarkTitleBar(this);

        Title = string.IsNullOrWhiteSpace(title)
            ? LocalizationService.T("提示", "Notice")
            : title;
        MessageText.Text = message ?? string.Empty;

        ApplyIcon(image);
        BuildButtons(buttons, image, Title);
    }

    private void ApplyIcon(MessageBoxImage image)
    {
        switch (image)
        {
            case MessageBoxImage.Error:
                IconBadge.Visibility = Visibility.Visible;
                IconBadge.Background = ErrorBg;
                IconBadge.BorderBrush = ErrorBorder;
                IconPath.Fill = ErrorFg;
                IconPath.Data = (Geometry)FindResource("IconErrorGeo");
                break;

            case MessageBoxImage.Warning:
                IconBadge.Visibility = Visibility.Visible;
                IconBadge.Background = WarnBg;
                IconBadge.BorderBrush = WarnBorder;
                IconPath.Fill = WarnFg;
                IconPath.Data = (Geometry)FindResource("IconAlertGeo");
                break;

            case MessageBoxImage.Question:
                IconBadge.Visibility = Visibility.Visible;
                IconBadge.Background = InfoBg;
                IconBadge.BorderBrush = InfoBorder;
                IconPath.Fill = InfoFg;
                IconPath.Data = (Geometry)FindResource("IconQuestionGeo");
                break;

            case MessageBoxImage.Information:
                IconBadge.Visibility = Visibility.Visible;
                IconBadge.Background = InfoBg;
                IconBadge.BorderBrush = InfoBorder;
                IconPath.Fill = InfoFg;
                IconPath.Data = (Geometry)FindResource("IconInfoGeo");
                break;

            default:
                IconBadge.Visibility = Visibility.Collapsed;
                break;
        }
    }

    private static bool IsDestructiveTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;
        return title.Contains("删除", StringComparison.OrdinalIgnoreCase) ||
               title.Contains("卸载", StringComparison.OrdinalIgnoreCase) ||
               title.Contains("清除", StringComparison.OrdinalIgnoreCase) ||
               title.Contains("恢复", StringComparison.OrdinalIgnoreCase) ||
               title.Contains("Delete", StringComparison.OrdinalIgnoreCase) ||
               title.Contains("Uninstall", StringComparison.OrdinalIgnoreCase) ||
               title.Contains("Clear", StringComparison.OrdinalIgnoreCase) ||
               title.Contains("Restore", StringComparison.OrdinalIgnoreCase);
    }

    private void BuildButtons(MessageBoxButton buttons, MessageBoxImage image, string title)
    {
        ButtonPanel.Children.Clear();
        bool destructive = image == MessageBoxImage.Warning || IsDestructiveTitle(title);

        switch (buttons)
        {
            case MessageBoxButton.OK:
                Result = MessageBoxResult.OK;
                AddButton(LocalizationService.T("确定", "OK"), "PrimaryButton", MessageBoxResult.OK, isDefault: true, isCancel: true);
                break;

            case MessageBoxButton.OKCancel:
                Result = MessageBoxResult.Cancel;
                AddButton(LocalizationService.T("取消", "Cancel"), "SecondaryButton", MessageBoxResult.Cancel, isDefault: false, isCancel: true, marginRight: 8);
                AddButton(LocalizationService.T("确定", "OK"), destructive ? "DangerButton" : "PrimaryButton", MessageBoxResult.OK, isDefault: !destructive, isCancel: false);
                break;

            case MessageBoxButton.YesNo:
                Result = MessageBoxResult.No;
                if (destructive)
                {
                    AddButton(LocalizationService.T("否", "No"), "SecondaryButton", MessageBoxResult.No, isDefault: true, isCancel: true, marginRight: 8);
                    AddButton(LocalizationService.T("是", "Yes"), "DangerButton", MessageBoxResult.Yes, isDefault: false, isCancel: false);
                }
                else
                {
                    AddButton(LocalizationService.T("否", "No"), "SecondaryButton", MessageBoxResult.No, isDefault: false, isCancel: true, marginRight: 8);
                    AddButton(LocalizationService.T("是", "Yes"), "PrimaryButton", MessageBoxResult.Yes, isDefault: true, isCancel: false);
                }
                break;

            case MessageBoxButton.YesNoCancel:
                Result = MessageBoxResult.Cancel;
                AddButton(LocalizationService.T("取消", "Cancel"), "SecondaryButton", MessageBoxResult.Cancel, isDefault: false, isCancel: true, marginRight: 8);
                AddButton(LocalizationService.T("否", "No"), "SecondaryButton", MessageBoxResult.No, isDefault: false, isCancel: false, marginRight: 8);
                AddButton(LocalizationService.T("是", "Yes"), "PrimaryButton", MessageBoxResult.Yes, isDefault: true, isCancel: false);
                break;
        }
    }

    private void AddButton(string content, string styleKey, MessageBoxResult result, bool isDefault, bool isCancel, double marginRight = 0)
    {
        var btn = new Button
        {
            Content = content,
            Style = (Style)FindResource(styleKey),
            MinWidth = 78,
            Padding = new Thickness(16, 7, 16, 7),
            Margin = new Thickness(0, 0, marginRight, 0),
            IsDefault = isDefault,
            IsCancel = isCancel
        };
        btn.Click += (_, _) =>
        {
            Result = result;
            DialogResult = true;
            Close();
        };
        ButtonPanel.Children.Add(btn);
    }

    public static MessageBoxResult Show(
        string message,
        string title = "提示",
        MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None,
        Window? owner = null)
    {
        var dlg = new ThemedMessageDialog(message, title, buttons, image);
        var resolvedOwner = ResolveOwner(owner);
        if (resolvedOwner != null && !ReferenceEquals(resolvedOwner, dlg))
        {
            dlg.Owner = resolvedOwner;
            dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dlg.ShowDialog();
        return dlg.Result;
    }

    private static Window? ResolveOwner(Window? explicitOwner)
    {
        if (explicitOwner != null && explicitOwner.IsVisible && explicitOwner.IsLoaded)
            return explicitOwner;

        var app = Application.Current;
        if (app == null) return null;

        foreach (Window w in app.Windows)
        {
            if (w.IsActive && w.IsVisible && w.IsLoaded)
                return w;
        }

        return app.MainWindow is { IsVisible: true, IsLoaded: true } mw ? mw : null;
    }
}
