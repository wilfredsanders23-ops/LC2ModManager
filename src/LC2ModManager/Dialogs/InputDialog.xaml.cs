using System.Windows;
using LC2ModManager.Services;

namespace LC2ModManager.Dialogs;

public partial class InputDialog : Window
{
    public string ResultText => InputBox.Text.Trim();

    public InputDialog(string title, string prompt, string defaultValue = "", string placeholder = "", string? confirmText = null)
    {
        InitializeComponent();
        DarkTitleBarHelper.EnableDarkTitleBar(this);
        Title = title;
        PromptText.Text = prompt;
        InputBox.Text = defaultValue;
        InputBox.Tag = placeholder;
        CancelBtn.Content = LocalizationService.T("取消", "Cancel");
        OkBtn.Content = string.IsNullOrWhiteSpace(confirmText) ? LocalizationService.T("确定", "OK") : confirmText;
        UpdateOkEnabled();
        Loaded += (_, _) =>
        {
            InputBox.Focus();
            InputBox.SelectAll();
        };
    }

    private void InputBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        UpdateOkEnabled();
    }

    private void UpdateOkEnabled()
    {
        if (OkBtn != null)
        {
            OkBtn.IsEnabled = !string.IsNullOrWhiteSpace(InputBox.Text);
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(InputBox.Text))
        {
            ThemedMessageDialog.Show("名称不能为空。", Title, MessageBoxButton.OK, MessageBoxImage.Warning, this);
            return;
        }
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
