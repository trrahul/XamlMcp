using System.Windows;
using XamlMcp.Wpf;

namespace WpfSampleApp;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        this.AttachXamlMcp();
        base.OnStartup(e);
    }
}
