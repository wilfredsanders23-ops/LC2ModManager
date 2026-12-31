using System.Windows;
using LC2ModManager.Services;

namespace LC2ModManager.Dialogs;

public partial class InputDialog : Window
{
    public string ResultText => InputBox.Text.Trim();

    public InputDialog(string title, string prompt, string defaultValue = "")
    {
        InitializeComponent();
        DarkTitleBarHelper.EnableDarkTitleBar(this);
        Title = title;
        PromptText.Text = prompt;
        InputBox.Text = defaultValue;
        Loaded += (_, _) =>
        {
            InputBox.Focus();
            InputBox.SelectAll();
        };
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(InputBox.Text))
        {
            MessageBox.Show("名称不能为空。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
