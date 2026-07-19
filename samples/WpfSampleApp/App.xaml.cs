using System.Windows;
using System.Windows.Threading;
using XamlMcp.Wpf;

namespace WpfSampleApp;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        this.AttachXamlMcp();
        base.OnStartup(e);

        if (e.Args.Contains("--hidden", StringComparer.Ordinal))
        {
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                MainWindow.Left = -32_000;
                MainWindow.Top = -32_000;
                MainWindow.ShowInTaskbar = false;
                MainWindow.ShowActivated = false;
            });
        }
    }
}
