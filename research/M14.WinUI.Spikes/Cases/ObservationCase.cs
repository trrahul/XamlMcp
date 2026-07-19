using System.Security.Cryptography;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace M14.WinUI.Spikes.Cases;

internal sealed class ObservationCase : ISpikeCase
{
    private const int DefaultSettleMs = 250;
    private const int MaxSettleMs = 5000;

    public string Id => "observation";

    public async Task RunAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var root = (Grid)context.Root;
        var before = Fingerprint(root);
        var transient = new Border { Name = "ObservedTransient", Width = 12, Height = 12 };
        root.Children.Add(transient);
        var afterAdd = Fingerprint(root);
        SpikeAssert.True(!before.ContainsKey("ObservedTransient") && afterAdd.ContainsKey("ObservedTransient"),
            "Fingerprint did not report an added node.");

        transient.Opacity = 0.4;
        var afterProperty = Fingerprint(root);
        SpikeAssert.True(Math.Abs(afterProperty["ObservedTransient"].Opacity - 0.4) < 0.001,
            "Fingerprint did not report an effective property change.");

        var renderBefore = await RenderHashAsync(transient, cancellationToken);
        transient.Background = new SolidColorBrush(Microsoft.UI.Colors.Orange);
        await YieldToDispatcherAsync(context, cancellationToken);
        var renderAfter = await RenderHashAsync(transient, cancellationToken);
        SpikeAssert.True(renderBefore != renderAfter, "Pixel hash missed a render-only brush change.");

        root.Children.Remove(transient);
        SpikeAssert.True(!Fingerprint(root).ContainsKey("ObservedTransient"),
            "Fingerprint did not report a removed node.");

        var topLevelJournal = new List<string>();
        var popup = new Popup
        {
            XamlRoot = root.XamlRoot,
            Child = new Border { Name = "ObservedPopup", Width = 20, Height = 20 },
        };
        popup.Opened += (_, _) => topLevelJournal.Add("popup-opened");
        popup.Closed += (_, _) => topLevelJournal.Add("popup-closed");
        popup.IsOpen = true;
        await WaitUntilAsync(() => topLevelJournal.Contains("popup-opened"), cancellationToken);
        popup.IsOpen = false;
        await WaitUntilAsync(() => topLevelJournal.Contains("popup-closed"), cancellationToken);
        SpikeAssert.True(topLevelJournal.SequenceEqual(["popup-opened", "popup-closed"]),
            "Popup journal lost an open/close pair with the same final tree.");

        var windowJournal = new List<string>();
        var secondaryRoot = new Grid { Name = "ObservedWindow" };
        var secondary = new Window { Content = secondaryRoot, Title = "observed window" };
        secondaryRoot.Loaded += (_, _) => windowJournal.Add("window-shown");
        secondary.Activated += (_, _) => windowJournal.Add("window-activated");
        secondary.Closed += (_, _) => windowJournal.Add("window-closed");
        context.Windows.Register(secondary);
        secondary.Activate();
        await WaitUntilAsync(() => secondaryRoot.IsLoaded, cancellationToken);
        secondary.Close();
        SpikeAssert.True(windowJournal.Contains("window-shown") && windowJournal.Contains("window-activated") &&
            windowJournal.Contains("window-closed"), "Window journal missed a lifecycle event.");

        var animated = new Border { Name = "ContinualAnimation", Width = 10, Height = 10, Opacity = 1 };
        root.Children.Add(animated);
        var animation = new DoubleAnimation
        {
            From = 0,
            To = 1,
            Duration = TimeSpan.FromMilliseconds(120),
            RepeatBehavior = RepeatBehavior.Forever,
            EnableDependentAnimation = true,
        };
        Storyboard.SetTarget(animation, animated);
        Storyboard.SetTargetProperty(animation, "Opacity");
        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        storyboard.Begin();
        await Task.Delay(30, cancellationToken);
        var animationFirst = animated.Opacity;
        await Task.Delay(60, cancellationToken);
        var animationSecond = animated.Opacity;
        SpikeAssert.True(animationFirst != animationSecond, "Continual animation did not change during the bounded settle window.");
        storyboard.Stop();
        root.Children.Remove(animated);

        SpikeAssert.True(EffectiveSettleMs(null) == DefaultSettleMs, "Default settle duration changed.");
        SpikeAssert.True(EffectiveSettleMs(-1) == 0, "Negative settle duration was not clamped to zero.");
        SpikeAssert.True(EffectiveSettleMs(6000) == MaxSettleMs, "Settle maximum was not bounded.");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var cancellationObserved = false;
        try
        {
            await Task.Delay(DefaultSettleMs, cancelled.Token);
        }
        catch (OperationCanceledException)
        {
            cancellationObserved = true;
        }
        SpikeAssert.True(cancellationObserved, "Settle delay ignored caller cancellation.");
        SpikeAssert.True(context.Windows.Roots.Count == 1, "Closed observation window remained registered.");
    }

    private static int EffectiveSettleMs(int? requested) => Math.Clamp(requested ?? DefaultSettleMs, 0, MaxSettleMs);

    private static Dictionary<string, NodeFingerprint> Fingerprint(DependencyObject root)
    {
        var result = new Dictionary<string, NodeFingerprint>(StringComparer.Ordinal);
        Visit(root);
        return result;

        void Visit(DependencyObject node)
        {
            if (node is FrameworkElement element && !string.IsNullOrEmpty(element.Name))
            {
                result[element.Name] = new NodeFingerprint(element.GetType().Name, element.Opacity, element.Visibility);
            }
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(node); index++)
            {
                Visit(VisualTreeHelper.GetChild(node, index));
            }
        }
    }

    private static async Task<string> RenderHashAsync(UIElement element, CancellationToken cancellationToken)
    {
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(element).AsTask(cancellationToken);
        var buffer = await bitmap.GetPixelsAsync().AsTask(cancellationToken);
        var bytes = new byte[checked((int)buffer.Length)];
        using var reader = DataReader.FromBuffer(buffer);
        reader.ReadBytes(bytes);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 100 && !condition(); attempt++)
        {
            await Task.Delay(10, cancellationToken);
        }
        SpikeAssert.True(condition(), "Timed out waiting for the WinUI lifecycle condition.");
    }

    private static Task YieldToDispatcherAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        if (!context.Window.DispatcherQueue.TryEnqueue(() => completion.TrySetResult()))
        {
            throw new InvalidOperationException("DispatcherQueue rejected observation synchronization work.");
        }
        return completion.Task;
    }

    private sealed record NodeFingerprint(string Type, double Opacity, Visibility Visibility);
}
