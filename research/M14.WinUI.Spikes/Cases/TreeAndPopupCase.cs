using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace M14.WinUI.Spikes.Cases;

internal sealed class TreeAndPopupCase : ISpikeCase
{
    public string Id => "tree-popup";

    public async Task RunAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var xamlRoot = context.Root.XamlRoot
            ?? throw new InvalidOperationException("Primary content has no XamlRoot.");
        SpikeAssert.True(
            VisualTreeHelper.GetChildrenCount(context.Root) > 0,
            "Primary root exposes no visual children.");
        SpikeAssert.True(
            ReferenceEquals(context.Window.Content, context.Root),
            "Window content is not the registered root.");

        var nestedPopup = new Popup
        {
            XamlRoot = xamlRoot,
            Child = new Border
            {
                Name = "NestedPopupRoot",
                Child = new TextBlock { Text = "nested popup" },
            },
        };
        var popupContent = new Grid();
        popupContent.Children.Add(new TextBlock { Text = "first popup" });
        popupContent.Children.Add(nestedPopup);
        var firstPopup = new Popup
        {
            XamlRoot = xamlRoot,
            Child = new Border
            {
                Name = "FirstPopupRoot",
                Child = popupContent,
            },
            IsOpen = true,
        };

        try
        {
            nestedPopup.IsOpen = true;
            await YieldToDispatcherAsync(context, cancellationToken);
            var open = VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot);
            SpikeAssert.True(
                open.Count == 2,
                $"Expected two popup roots but discovered {open.Count}.");
            SpikeAssert.True(open.Contains(firstPopup), "First popup is missing from XamlRoot discovery.");
            SpikeAssert.True(open.Contains(nestedPopup), "Nested popup is missing from XamlRoot discovery.");
            SpikeAssert.True(
                open.Select(popup => popup.Child).Distinct().Count() == 2,
                "Popup discovery returned duplicate content roots.");

            nestedPopup.IsOpen = false;
            await YieldToDispatcherAsync(context, cancellationToken);
            SpikeAssert.True(
                VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot).Count == 1,
                "Closed nested popup remained discoverable.");
        }
        finally
        {
            nestedPopup.IsOpen = false;
            firstPopup.IsOpen = false;
        }

        await YieldToDispatcherAsync(context, cancellationToken);
        SpikeAssert.True(
            VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot).Count == 0,
            "Closed popup roots remained discoverable.");
    }

    private static Task YieldToDispatcherAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        if (!context.Window.DispatcherQueue.TryEnqueue(() => completion.TrySetResult()))
        {
            throw new InvalidOperationException("DispatcherQueue rejected popup synchronization work.");
        }

        return completion.Task;
    }
}
