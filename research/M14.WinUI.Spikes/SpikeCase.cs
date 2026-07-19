using Microsoft.UI.Xaml;

namespace M14.WinUI.Spikes;

internal interface ISpikeCase
{
    string Id { get; }

    Task RunAsync(SpikeContext context, CancellationToken cancellationToken);
}

internal sealed record SpikeContext(
    Window Window,
    FrameworkElement Root,
    WindowRegistry Windows,
    string DeploymentMode);

internal static class SpikeAssert
{
    public static void True(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
