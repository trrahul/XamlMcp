using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media.Animation;

namespace M14.WinUI.Spikes.Cases;

internal sealed class DependencyPropertiesCase : ISpikeCase
{
    public string Id => "dependency-properties";

    public async Task RunAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = context.Root as Grid
            ?? throw new InvalidOperationException("Dependency-property fixture root is not a Grid.");
        var button = new Button { Content = "property probe" };
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 222d));
        button.Style = style;
        root.Children.Add(button);

        try
        {
            var catalog = EnumerateTypeDependencyProperties(typeof(Button)).ToArray();
            SpikeAssert.True(
                catalog.Any(entry => entry.Property == FrameworkElement.WidthProperty),
                "Reflection catalog omitted FrameworkElement.WidthProperty.");
            SpikeAssert.True(
                catalog.Any(entry => entry.Property == ContentControl.ContentProperty),
                "Reflection catalog omitted ContentControl.ContentProperty.");

            SpikeAssert.True(
                ReferenceEquals(button.ReadLocalValue(FrameworkElement.WidthProperty), DependencyProperty.UnsetValue),
                "Styled Width was reported as a local value.");
            SpikeAssert.True((double)button.GetValue(FrameworkElement.WidthProperty) == 222d, "Styled Width is not effective.");
            SpikeAssert.True(
                ClassifyPublicSource(button, FrameworkElement.WidthProperty) == "non-local",
                "Styled Width did not receive the public non-local classification.");
            SpikeAssert.True(
                ClassifyPublicSource(button, FrameworkElement.WidthProperty) ==
                ClassifyPublicSource(button, UIElement.OpacityProperty),
                "Public source classification unexpectedly distinguishes style from default.");

            button.SetValue(FrameworkElement.WidthProperty, 123d);
            SpikeAssert.True(
                ClassifyPublicSource(button, FrameworkElement.WidthProperty) == "local",
                "SetValue did not produce the public local classification.");
            SpikeAssert.True((double)button.ReadLocalValue(FrameworkElement.WidthProperty) == 123d, "Local Width was not readable.");
            SpikeAssert.True((double)button.GetValue(FrameworkElement.WidthProperty) == 123d, "Local Width was not effective.");
            button.ClearValue(FrameworkElement.WidthProperty);
            SpikeAssert.True(
                ReferenceEquals(button.ReadLocalValue(FrameworkElement.WidthProperty), DependencyProperty.UnsetValue),
                "ClearValue did not restore an unset local slot.");
            SpikeAssert.True((double)button.GetValue(FrameworkElement.WidthProperty) == 222d, "ClearValue did not restore styled Width.");

            var inheritedDataContext = new BindingSource { Value = "inherited" };
            root.DataContext = inheritedDataContext;
            SpikeAssert.True(
                ReferenceEquals(button.DataContext, inheritedDataContext),
                "Child did not inherit the parent DataContext.");
            SpikeAssert.True(
                ReferenceEquals(button.ReadLocalValue(FrameworkElement.DataContextProperty), DependencyProperty.UnsetValue),
                "Inherited DataContext appeared in the local slot.");

            var bindingSource = new BindingSource { Value = "bound" };
            button.SetBinding(
                ContentControl.ContentProperty,
                new Binding
                {
                    Source = bindingSource,
                    Path = new PropertyPath(nameof(BindingSource.Value)),
                    Mode = BindingMode.OneWay,
                });
            await YieldToDispatcherAsync(context, cancellationToken);
            SpikeAssert.True(Equals(button.Content, "bound"), "Binding did not produce its effective value.");
            SpikeAssert.True(
                !ReferenceEquals(button.ReadLocalValue(ContentControl.ContentProperty), DependencyProperty.UnsetValue),
                "Binding expression did not occupy the public local slot.");

            var animation = new DoubleAnimation
            {
                To = 0.25,
                Duration = TimeSpan.FromMilliseconds(100),
                EnableDependentAnimation = true,
            };
            Storyboard.SetTarget(animation, button);
            Storyboard.SetTargetProperty(animation, "Opacity");
            var storyboard = new Storyboard();
            storyboard.Children.Add(animation);
            storyboard.Begin();
            await Task.Delay(150, cancellationToken);
            SpikeAssert.True(button.Opacity == 0.25, "Animation did not produce its effective opacity.");
            SpikeAssert.True(
                ReferenceEquals(button.ReadLocalValue(UIElement.OpacityProperty), DependencyProperty.UnsetValue),
                "Animation appeared as a local opacity value.");

            var actualWidthClr = typeof(FrameworkElement).GetProperty(nameof(FrameworkElement.ActualWidth))
                ?? throw new InvalidOperationException("ActualWidth CLR property is missing.");
            SpikeAssert.True(actualWidthClr.SetMethod is null, "ActualWidth unexpectedly has a public setter.");
            var readOnlyRejected = false;
            try
            {
                button.SetValue(FrameworkElement.ActualWidthProperty, 10d);
            }
            catch (Exception)
            {
                readOnlyRejected = true;
            }
            SpikeAssert.True(readOnlyRejected, "ActualWidth dependency property accepted an app SetValue call.");

            button.SetValue(AttachedProbeOwner.AttachedProbeProperty, "attached");
            SpikeAssert.True(
                !catalog.Any(entry => entry.Property == AttachedProbeOwner.AttachedProbeProperty),
                "A type-local catalog unexpectedly discovered an unrelated attached property owner.");
            SpikeAssert.True(
                typeof(DependencyObject).GetMethod("GetLocalValueEnumerator", BindingFlags.Instance | BindingFlags.Public) is null,
                "WinUI unexpectedly exposes a public local-value enumerator.");
        }
        finally
        {
            root.ClearValue(FrameworkElement.DataContextProperty);
            root.Children.Remove(button);
        }
    }

    private static string ClassifyPublicSource(DependencyObject instance, DependencyProperty property) =>
        ReferenceEquals(instance.ReadLocalValue(property), DependencyProperty.UnsetValue)
            ? "non-local"
            : "local";

    private static IEnumerable<PropertyEntry> EnumerateTypeDependencyProperties(Type type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var property in current.GetProperties(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (property.PropertyType == typeof(DependencyProperty) &&
                    property.GetValue(null) is DependencyProperty dependencyProperty)
                {
                    yield return new PropertyEntry(current, property.Name, dependencyProperty);
                }
            }

            foreach (var field in current.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (field.FieldType == typeof(DependencyProperty) &&
                    field.GetValue(null) is DependencyProperty dependencyProperty)
                {
                    yield return new PropertyEntry(current, field.Name, dependencyProperty);
                }
            }
        }
    }

    private sealed record PropertyEntry(Type Owner, string Name, DependencyProperty Property);

    private static Task YieldToDispatcherAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        if (!context.Window.DispatcherQueue.TryEnqueue(() => completion.TrySetResult()))
        {
            throw new InvalidOperationException("DispatcherQueue rejected property synchronization work.");
        }

        return completion.Task;
    }

    private sealed class BindingSource
    {
        public string Value { get; init; } = string.Empty;
    }
}

internal sealed class AttachedProbeOwner
{
    public static DependencyProperty AttachedProbeProperty { get; } = DependencyProperty.RegisterAttached(
        "AttachedProbe",
        typeof(string),
        typeof(AttachedProbeOwner),
        new PropertyMetadata(null));

    private AttachedProbeOwner()
    {
    }
}
