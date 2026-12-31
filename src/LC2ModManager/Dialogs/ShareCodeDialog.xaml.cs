using System.Text;
using System.Windows;
using LC2ModManager.Services;
using Microsoft.Win32;

namespace LC2ModManager.Dialogs;

public partial class ShareCodeDialog : Window
{
    private readonly bool _isExport;
    private readonly string _jsonContent;

    public string ResultText => CodeBox.Text.Trim();

    public ShareCodeDialog(string title, string prompt, bool isExport, string initialText = "", string jsonContent = "")
    {
        InitializeComponent();
        DarkTitleBarHelper.EnableDarkTitleBar(this);
        _isExport = isExport;
        _jsonContent = jsonContent;

        Title = title;
        PromptText.Text = prompt;
        CodeBox.Text = initialText;
        CodeBox.IsReadOnly = isExport;

        SaveFileBtn.Content = LocalizationService.T("保存为 JSON", "Save JSON");
        LoadFileBtn.Content = LocalizationService.T("从 JSON 读取", "Load JSON");
        CopyBtn.Content = LocalizationService.T("复制分享码", "Copy Share Code");
        CopyLinkBtn.Content = LocalizationService.T("复制一键链接", "Copy One-Click Link");
        CancelBtn.Content = LocalizationService.T("取消", "Cancel");

        SaveFileBtn.Visibility = isExport ? Visibility.Visible : Visibility.Collapsed;
        CopyBtn.Visibility = isExport ? Visibility.Visible : Visibility.Collapsed;
        CopyLinkBtn.Visibility = isExport ? Visibility.Visible : Visibility.Collapsed;
        LoadFileBtn.Visibility = isExport ? Visibility.Collapsed : Visibility.Visible;
        OkBtn.Content = isExport ? LocalizationService.T("关闭", "Close") : LocalizationService.T("导入", "Import");

        if (isExport)
        {
            CancelBtn.Visibility = Visibility.Collapsed;
            CopyBtn.Style = (Style)FindResource("PrimaryButton");
            CopyBtn.IsDefault = true;
            OkBtn.Style = (Style)FindResource("SecondaryButton");
            OkBtn.IsDefault = false;
            OkBtn.IsCancel = true;
        }
    }

    private void SaveFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "导出方案 JSON 文件",
            Filter = "JSON 文件 (*.json)|*.json",
            FileName = "lc2-preset.json"
        };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllText(dlg.FileName, _jsonContent, new UTF8Encoding(false));
            ThemedMessageDialog.Show($"已保存至：{dlg.FileName}", "导出成功", MessageBoxButton.OK, MessageBoxImage.Information, this);
        }
    }

    private void LoadFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择方案 JSON 文件",
            Filter = "JSON 文件 (*.json)|*.json"
        };
        if (dlg.ShowDialog() == true)
        {
            CodeBox.Text = File.ReadAllText(dlg.FileName, Encoding.UTF8);
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(CodeBox.Text);
        ThemedMessageDialog.Show(
            LocalizationService.T("分享码已复制到剪贴板，可以直接发给好友。", "Share code copied to clipboard."),
            LocalizationService.T("已复制", "Copied"),
            MessageBoxButton.OK,
            MessageBoxImage.Information,
            this);
    }

    private void CopyLink_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var link = Lc2ProtocolService.BuildPresetLink(CodeBox.Text);
            Clipboard.SetText(link);
            ThemedMessageDialog.Show(
                LocalizationService.T(
                    "lc2mm:// 一键方案链接已复制到剪贴板！\n\n已注册 lc2mm:// 协议的好友直接点击链接即可导入方案；未注册的好友也可以直接粘贴到「导入方案」框中使用。",
                    "lc2mm:// one-click preset link copied to clipboard!\n\nFriends with lc2mm:// registered can click it directly to import, or paste it into the Import dialog."),
                LocalizationService.T("已复制链接", "Link Copied"),
                MessageBoxButton.OK,
                MessageBoxImage.Information,
                this);
        }
        catch (Exception ex)
        {
            ThemedMessageDialog.Show(ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning, this);
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!_isExport && string.IsNullOrWhiteSpace(CodeBox.Text))
        {
            ThemedMessageDialog.Show("请粘贴分享码或选择 JSON 文件。", Title, MessageBoxButton.OK, MessageBoxImage.Warning, this);
            return;
        }
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
