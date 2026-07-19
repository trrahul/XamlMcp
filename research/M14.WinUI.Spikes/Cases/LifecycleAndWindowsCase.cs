using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace M14.WinUI.Spikes.Cases;

internal sealed class LifecycleAndWindowsCase : ISpikeCase
{
    public string Id => "lifecycle-windows";

    public async Task RunAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        SpikeAssert.True(
            typeof(Application).GetProperty("Windows") is null,
            "WinUI unexpectedly exposes an Application.Windows property.");
        SpikeAssert.True(context.Windows.Roots.Count == 1, "Primary window was not registered exactly once.");

        var secondRoot = new Grid { Name = "SecondaryRoot" };
        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        secondRoot.Loaded += (_, _) => loaded.TrySetResult();
        var secondWindow = new Window
        {
            Content = secondRoot,
            Title = "M14 secondary window",
        };

        try
        {
            context.Windows.Register(secondWindow);
            secondWindow.Activate();
            await loaded.Task.WaitAsync(cancellationToken);

            SpikeAssert.True(
                context.Windows.Roots.Count == 2,
                "Explicit registry did not retain the secondary window.");
            SpikeAssert.True(
                context.Windows.Roots.Select(root => root.XamlRoot).Distinct().Count() == 2,
                "Registered windows do not have distinct XamlRoot identities.");
        }
        finally
        {
            secondWindow.Close();
        }

        SpikeAssert.True(context.Windows.Roots.Count == 1, "Closed secondary window remained registered.");
    }
}
