using System.Windows;
using System.Windows.Threading;
using LC2ModManager.Services;

namespace LC2ModManager;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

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

    private void Application_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"程序遇到未处理的异常：\n{e.Exception.Message}",
            "LC2 Mod Manager - 错误",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
