using System.Windows;
using System.Windows.Threading;
using LC2ModManager.Services;

namespace LC2ModManager;

public partial class App : Application
{
    private string? _uiDumpOutputDir;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _uiDumpOutputDir = ParseUiDumpArg(e.Args);
        if (!string.IsNullOrWhiteSpace(_uiDumpOutputDir))
        {
            var dumpWindow = new MainWindow(initialUri: null, uiDumpOutputDir: _uiDumpOutputDir)
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -32000,
                Top = -32000,
                Width = 1240,
                Height = 780
            };
            MainWindow = dumpWindow;
            dumpWindow.Show();
            return;
        }

        var uriArg = e.Args.FirstOrDefault(a =>
            a.StartsWith("nxm://", StringComparison.OrdinalIgnoreCase) ||
            a.StartsWith("lc2mm://", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(uriArg))
        {
            // Forward to already-running instance if present
            if (NxmProtocolService.TryForwardNxmToRunningInstance(uriArg))
            {
                Shutdown();
                return;
            }
        }

        var window = new MainWindow(uriArg);
        MainWindow = window;
        window.Show();
    }

    private static string? ParseUiDumpArg(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (string.Equals(a, "--dump-ui", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                return args[i + 1].Trim();
            }
            if (a.StartsWith("--dump-ui=", StringComparison.OrdinalIgnoreCase))
            {
                return a["--dump-ui=".Length..].Trim();
            }
        }
        return null;
    }

    private void Application_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_uiDumpOutputDir))
        {
            try
            {
                Directory.CreateDirectory(_uiDumpOutputDir);
                File.WriteAllText(
                    Path.Combine(_uiDumpOutputDir, "_dump_error.txt"),
                    e.Exception.ToString());
            }
            catch { }
            e.Handled = true;
            Shutdown(1);
            return;
        }

        try
        {
            Dialogs.ThemedMessageDialog.Show(
                $"程序遇到未处理的异常：\n{e.Exception.Message}",
                "LC2 Mod Manager - 错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            MessageBox.Show(
                $"程序遇到未处理的异常：\n{e.Exception.Message}",
                "LC2 Mod Manager - 错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        e.Handled = true;
    }
}
