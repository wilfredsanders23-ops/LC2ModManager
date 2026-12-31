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

        SaveFileBtn.Visibility = isExport ? Visibility.Visible : Visibility.Collapsed;
        CopyBtn.Visibility = isExport ? Visibility.Visible : Visibility.Collapsed;
        LoadFileBtn.Visibility = isExport ? Visibility.Collapsed : Visibility.Visible;
        OkBtn.Content = isExport ? "关闭" : "导入";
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
            MessageBox.Show($"已保存至：{dlg.FileName}", "导出成功", MessageBoxButton.OK, MessageBoxImage.Information);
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
        MessageBox.Show("分享码已复制到剪贴板，可以直接发给好友。", "已复制", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!_isExport && string.IsNullOrWhiteSpace(CodeBox.Text))
        {
            MessageBox.Show("请粘贴分享码或选择 JSON 文件。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
