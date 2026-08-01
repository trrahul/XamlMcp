using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Controls.Templates;
using Avalonia.VisualTree;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Values;

public class BindingDiagnosticsServiceTests
{
    [Fact]
    public async Task GetBindings_Should_Classify_Source_Path_And_Converter_Failures_Distinctly()
    {
        var registry = new NodeRegistry();
        var compat = AvaloniaCompat.Create();
        var service = new BindingDiagnosticsService(registry, compat.GetBindingInfo);

        var results = await HeadlessFixture.Dispatch(() =>
        {
            var missingSource = Bound(new Binding("Name"));
            var wrongPath = Bound(new Binding("Missing"), new Person("Ada"));
            var converterFailure = Bound(
                new Binding("Name") { Converter = ThrowingConverter.Instance },
                new Person("Ada"));
            var panel = new StackPanel { Children = { missingSource, wrongPath, converterFailure } };
            var window = new Window { Content = panel };
            window.Show();

            var snapshot = registry.BeginSnapshot();
            var values = new[] { missingSource, wrongPath, converterFailure }
                .Select(node => service.GetBindings(new NodeRef(snapshot, registry.Record(node))))
                .ToArray();
            window.Close();
            return values;
        });

        Assert.Equal("missing-source", Assert.Single(Assert.Single(results[0].Bindings).Errors).Category);
        Assert.Equal("path-error", Assert.Single(Assert.Single(results[1].Bindings).Errors).Category);
        Assert.Equal("converter-error", Assert.Single(Assert.Single(results[2].Bindings).Errors).Category);
        Assert.All(results, result => Assert.Contains(result.Gaps, gap => gap.Field == "bindings.mode"));
    }

    [Fact]
    public async Task GetBindings_Should_Report_Local_And_Inherited_DataContext_Origins()
    {
        var registry = new NodeRegistry();
        var service = new BindingDiagnosticsService(registry, AvaloniaCompat.Create().GetBindingInfo);

        var results = await HeadlessFixture.Dispatch(() =>
        {
            var person = new Person("Ada");
            var child = new TextBlock();
            var parent = new StackPanel { DataContext = person, Children = { child } };
            var window = new Window { Content = parent };
            window.Show();

            var snapshot = registry.BeginSnapshot();
            var parentResult = service.GetBindings(new NodeRef(snapshot, registry.Record(parent)));
            var childResult = service.GetBindings(new NodeRef(snapshot, registry.Record(child)));
            window.Close();
            return (parentResult, childResult);
        });

        Assert.Equal("local", results.parentResult.DataContext.Origin);
        Assert.Equal("inherited", results.childResult.DataContext.Origin);
        Assert.NotNull(results.childResult.DataContext.InheritedFrom);
        Assert.Equal(typeof(Person).FullName, results.childResult.DataContext.Type);
    }

    [Fact]
    public async Task GetBindings_Should_Report_Named_Template_Slots_And_Templated_Parent()
    {
        var registry = new NodeRegistry();
        var service = new BindingDiagnosticsService(registry, AvaloniaCompat.Create().GetBindingInfo);

        var results = await HeadlessFixture.Dispatch(() =>
        {
            var controlTemplate = new FuncControlTemplate<Button>((_, _) => new TextBlock());
            var dataTemplate = new FuncDataTemplate<object>((_, _) => new TextBlock());
            var button = new Button { Template = controlTemplate };
            var content = new ContentControl { ContentTemplate = dataTemplate };
            var items = new ItemsControl { ItemTemplate = dataTemplate };
            var panel = new StackPanel { Children = { button, content, items } };
            var window = new Window { Content = panel };
            window.Show();
            var templateChild = Assert.Single(button.GetVisualDescendants().OfType<TextBlock>());

            var snapshot = registry.BeginSnapshot();
            var buttonResult = service.GetBindings(new NodeRef(snapshot, registry.Record(button)));
            var contentResult = service.GetBindings(new NodeRef(snapshot, registry.Record(content)));
            var itemsResult = service.GetBindings(new NodeRef(snapshot, registry.Record(items)));
            var childResult = service.GetBindings(new NodeRef(snapshot, registry.Record(templateChild)));
            window.Close();
            return (buttonResult, contentResult, itemsResult, childResult);
        });

        Assert.Contains(
            results.buttonResult.Template.Slots,
            slot => slot.Slot == "control" && slot.Template.Kind == "control-template");
        Assert.Contains(results.contentResult.Template.Slots, slot => slot.Slot == "content");
        Assert.Contains(results.itemsResult.Template.Slots, slot => slot.Slot == "item");
        Assert.NotNull(results.childResult.Template.TemplatedParent);
    }

    private static TextBlock Bound(Binding binding, object? dataContext = null)
    {
        var target = new TextBlock { DataContext = dataContext };
        target.Bind(TextBlock.TextProperty, binding);
        return target;
    }

    private sealed record Person(string Name);

    private sealed class ThrowingConverter : IValueConverter
    {
        public static ThrowingConverter Instance { get; } = new();

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new InvalidOperationException("converter boom");

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
