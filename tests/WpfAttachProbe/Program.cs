using System.IO;
using System.Windows;
using System.Windows.Threading;
using XamlMcp.Wpf;

namespace WpfAttachProbe;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        var application = new Application();
        var result = 0;
        application.Startup += (_, _) =>
        {
            try
            {
                var directory = Environment.GetEnvironmentVariable("XAML_MCP_DIR")
                    ?? throw new InvalidOperationException("XAML_MCP_DIR is required.");
                var discoveryPath = Path.Combine(directory, $"{Environment.ProcessId}.json");
                application.AttachXamlMcp();
                var first = File.ReadAllText(discoveryPath);
                application.AttachXamlMcp();
                if (!string.Equals(first, File.ReadAllText(discoveryPath), StringComparison.Ordinal))
                {
                    result = 2;
                }
            }
            catch
            {
                result = 1;
            }
            finally
            {
                _ = application.Dispatcher.BeginInvoke(
                    new Action(application.Shutdown),
                    DispatcherPriority.ApplicationIdle);
            }
        };
        application.Run();
        return result;
    }
}
