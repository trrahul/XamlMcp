using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace M14.WinUI.Spikes.Cases;

internal sealed class StylesResourcesStatesCase : ISpikeCase
{
    public string Id => "styles-resources-states";

    public async Task RunAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var window = context.Window as MainWindow
            ?? throw new InvalidOperationException("Style fixture requires MainWindow.");
        var root = context.Root;
        var stateHost = window.StateHostElement;
        var stateLayout = window.StateLayoutElement;
        var applicationResources = Application.Current.Resources;
        applicationResources["ScopeValue"] = "application";
        applicationResources["AppOnlyValue"] = "app-only";

        var merged = new ResourceDictionary
        {
            ["MergedValue"] = "merged",
        };
        root.Resources.MergedDictionaries.Add(merged);

        try
        {
            SpikeAssert.True(window.StatusElement.Text == "root", "StaticResource did not select the element scope.");
            SpikeAssert.True(
                TryResolveResource(root, "ScopeValue", out var scoped, out var scope) &&
                Equals(scoped, "root") && scope == "element",
                "Resource walk did not prefer the nearest element scope.");
            SpikeAssert.True(
                TryResolveResource(root, "AppOnlyValue", out var appOnly, out scope) &&
                Equals(appOnly, "app-only") && scope == "application",
                "Resource walk did not reach application resources.");
            SpikeAssert.True(
                TryResolveResource(root, "MergedValue", out var mergedValue, out scope) &&
                Equals(mergedValue, "merged") && scope == "element",
                "Resource walk did not resolve a merged dictionary.");

            var style = window.StatusElement.Style
                ?? throw new InvalidOperationException("Probe style was not applied.");
            SpikeAssert.True(style.Setters.Count == 1, "Style setter enumeration did not return one setter.");
            SpikeAssert.True(
                style.Setters[0] is Setter setter && setter.Property == UIElement.OpacityProperty,
                "Style setter did not retain its dependency-property identity.");

            var groups = VisualStateManager.GetVisualStateGroups(stateLayout);
            SpikeAssert.True(groups.Count == 1, "Visual-state group enumeration did not return ProbeStates.");
            SpikeAssert.True(groups[0].States.Count == 2, "Visual-state enumeration did not return Normal and Active.");
            SpikeAssert.True(
                VisualStateManager.GoToState(stateHost, "Active", false),
                "VisualStateManager rejected the Active state.");
            await YieldToDispatcherAsync(context, cancellationToken);
            SpikeAssert.True(groups[0].CurrentState?.Name == "Active", "Active state did not become current.");
            SpikeAssert.True(window.StatusElement.Opacity == 0.5, "Active visual-state setter was not effective.");

            SpikeAssert.True(
                typeof(FrameworkElement).GetProperty("Classes") is null,
                "WinUI unexpectedly exposes an Avalonia-style class collection.");

            stateHost.RequestedTheme = ElementTheme.Light;
            await YieldToDispatcherAsync(context, cancellationToken);
            SpikeAssert.True(window.ThemeElement.Text == "light", "Light theme dictionary was not selected.");
            stateHost.RequestedTheme = ElementTheme.Dark;
            await YieldToDispatcherAsync(context, cancellationToken);
            SpikeAssert.True(window.ThemeElement.Text == "dark", "Dark theme dictionary was not selected.");

            SpikeAssert.True(
                VisualStateManager.GoToState(stateHost, "Normal", false),
                "VisualStateManager rejected the Normal state.");
            await YieldToDispatcherAsync(context, cancellationToken);
            SpikeAssert.True(window.StatusElement.Opacity == 0.75, "Leaving Active did not restore the style setter.");
        }
        finally
        {
            stateHost.RequestedTheme = ElementTheme.Default;
            root.Resources.MergedDictionaries.Remove(merged);
            applicationResources.Remove("ScopeValue");
            applicationResources.Remove("AppOnlyValue");
        }
    }

    private static bool TryResolveResource(
        FrameworkElement start,
        object key,
        out object? value,
        out string scope)
    {
        for (FrameworkElement? current = start; current is not null; current = current.Parent as FrameworkElement)
        {
            if (current.Resources.TryGetValue(key, out value))
            {
                scope = "element";
                return true;
            }
        }

        if (Application.Current.Resources.TryGetValue(key, out value))
        {
            scope = "application";
            return true;
        }

        value = null;
        scope = "missing";
        return false;
    }

    private static Task YieldToDispatcherAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        if (!context.Window.DispatcherQueue.TryEnqueue(() => completion.TrySetResult()))
        {
            throw new InvalidOperationException("DispatcherQueue rejected state synchronization work.");
        }

        return completion.Task;
    }
}
