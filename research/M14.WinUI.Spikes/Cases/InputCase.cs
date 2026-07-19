using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace M14.WinUI.Spikes.Cases;

internal sealed class InputCase : ISpikeCase
{
    public string Id => "input";

    public async Task RunAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var window = (MainWindow)context.Window;
        var button = window.InputButtonElement;
        var textBox = window.InputTextBoxElement;
        var pointerPressed = false;
        var pointerMoved = false;
        var wheelDelivered = false;
        var keyDelivered = false;
        var clicked = false;

        PointerEventHandler pressed = (_, _) => pointerPressed = true;
        PointerEventHandler moved = (_, _) => pointerMoved = true;
        PointerEventHandler wheel = (_, _) => wheelDelivered = true;
        Microsoft.UI.Xaml.RoutedEventHandler click = (_, _) => clicked = true;
        KeyEventHandler key = (_, _) => keyDelivered = true;
        button.PointerPressed += pressed;
        button.PointerMoved += moved;
        button.PointerWheelChanged += wheel;
        button.Click += click;
        textBox.KeyDown += key;

        try
        {
            var origin = button.TransformToVisual(context.Root).TransformPoint(new Point());
            var hit = VisualTreeHelper.FindElementsInHostCoordinates(
                new Point(origin.X + button.ActualWidth / 2, origin.Y + button.ActualHeight / 2),
                context.Root).ToArray();
            SpikeAssert.True(hit.Contains(button), "Public hit testing did not identify the target button.");

            AssertNoPublicConstructor<PointerRoutedEventArgs>();
            AssertNoPublicConstructor<KeyRoutedEventArgs>();
            SpikeAssert.True(
                typeof(UIElement).GetMethod("RaiseEvent", BindingFlags.Instance | BindingFlags.Public) is null,
                "UIElement unexpectedly exposed a public generic routed-event injection method.");

            Provider<IInvokeProvider>(button, PatternInterface.Invoke).Invoke();
            await YieldToDispatcherAsync(context, cancellationToken);
            SpikeAssert.True(clicked, "Semantic invoke did not raise Button.Click.");
            SpikeAssert.True(!pointerPressed && !pointerMoved, "Semantic invoke fabricated pointer routed events.");
            SpikeAssert.True(button.FocusState != FocusState.Pointer, "Semantic invoke fabricated pointer focus.");
            SpikeAssert.True(
                button.PointerCaptures is null || button.PointerCaptures.Count == 0,
                "Semantic invoke fabricated pointer capture.");

            textBox.Text = "property-type";
            await YieldToDispatcherAsync(context, cancellationToken);
            SpikeAssert.True(textBox.Text == "property-type", "Property edit did not update TextBox.");
            SpikeAssert.True(!keyDelivered, "Property edit fabricated key routed events.");
            SpikeAssert.True(!wheelDelivered, "Semantic actions fabricated wheel routed events.");
        }
        finally
        {
            button.PointerPressed -= pressed;
            button.PointerMoved -= moved;
            button.PointerWheelChanged -= wheel;
            button.Click -= click;
            textBox.KeyDown -= key;
            textBox.Text = string.Empty;
        }
    }

    private static void AssertNoPublicConstructor<T>()
    {
        SpikeAssert.True(
            typeof(T).GetConstructors(BindingFlags.Instance | BindingFlags.Public).Length == 0,
            $"{typeof(T).Name} unexpectedly exposed a public constructor.");
    }

    private static T Provider<T>(FrameworkElement element, PatternInterface pattern)
        where T : class
    {
        var peer = FrameworkElementAutomationPeer.FromElement(element) ??
            FrameworkElementAutomationPeer.CreatePeerForElement(element) ??
            throw new InvalidOperationException($"No automation peer for {element.GetType().Name}.");
        return peer.GetPattern(pattern) as T ?? peer as T ??
            throw new InvalidOperationException($"{element.GetType().Name} did not expose {pattern}.");
    }

    private static Task YieldToDispatcherAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        if (!context.Window.DispatcherQueue.TryEnqueue(() => completion.TrySetResult()))
        {
            throw new InvalidOperationException("DispatcherQueue rejected input synchronization work.");
        }

        return completion.Task;
    }
}
