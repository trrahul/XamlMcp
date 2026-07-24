using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using XamlMcp.Wpf;

namespace WpfAttachProbe;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        var application = new Application();
        var status = new TextBlock { Name = "statusLabel", Text = "ready" };
        var run = new Button { Name = "runButton", Content = "Run" };
        run.Click += (_, _) =>
        {
            if (string.Equals(status.Text, "close", StringComparison.Ordinal))
            {
                application.Shutdown();
            }
            else
            {
                status.Text = "ran";
            }
        };
        var window = new Window
        {
            Title = "WPF package consumer",
            Width = 360,
            Height = 180,
            Content = new StackPanel
            {
                Children = { status, run },
            },
        };
        var result = 0;
        application.Startup += (_, _) =>
        {
            try
            {
                var directory = Environment.GetEnvironmentVariable("XAML_MCP_DIR")
                    ?? throw new InvalidOperationException("XAML_MCP_DIR is required.");
                var discoveryPath = Path.Combine(directory, $"{Environment.ProcessId}.json");
                application.AttachXamlMcp();
#if DEBUG
                var first = File.ReadAllText(discoveryPath);
                application.AttachXamlMcp();
                if (!string.Equals(first, File.ReadAllText(discoveryPath), StringComparison.Ordinal))
                {
                    result = 2;
                }
#else
                if (File.Exists(discoveryPath))
                {
                    result = 3;
                }
#endif
            }
            catch
            {
                result = 1;
            }
            finally
            {
                if (Environment.GetEnvironmentVariable("XAMLMCP_PACKAGE_CONSUMER") != "1")
                {
                    _ = application.Dispatcher.BeginInvoke(
                        new Action(application.Shutdown),
                        DispatcherPriority.ApplicationIdle);
                }
            }
        };
        application.Run(window);
        return result;
    }
}
