using System.Windows;
using System.Windows.Threading;
using LC2ModManager.Services;

namespace LC2ModManager;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var nxmArg = e.Args.FirstOrDefault(a => a.StartsWith("nxm://", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(nxmArg))
        {
            // Forward to already-running instance if present
            if (NxmProtocolService.TryForwardNxmToRunningInstance(nxmArg))
            {
                Shutdown();
                return;
            }
        }

        var window = new MainWindow(nxmArg);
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
