using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Controls.Templates;
using Avalonia.Styling;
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
        Assert.Equal("error", Assert.Single(results[0].Bindings).Status);
        Assert.Equal("path-error", Assert.Single(results[1].Bindings).Status);
        Assert.Equal("error", Assert.Single(results[2].Bindings).Status);
        Assert.All(results, result => Assert.Equal("binding", Assert.Single(result.Bindings).Kind));
        Assert.All(results, result => Assert.Equal("OneWay", Assert.Single(result.Bindings).Mode));
        Assert.All(results, result => Assert.DoesNotContain(result.Gaps, gap => gap.Field == "bindings.mode"));
        Assert.All(results, result => Assert.NotNull(Assert.Single(Assert.Single(result.Bindings).Errors).Exception));
        Assert.All(results, result => Assert.DoesNotContain(result.Gaps, gap => gap.Field == "bindings.errors.raw"));
    }

    [Fact]
    public async Task GetBindings_Should_Report_Local_And_Inherited_DataContext_Origins()
    {
        var registry = new NodeRegistry();
        var service = new BindingDiagnosticsService(registry, AvaloniaCompat.Create().GetBindingInfo);

        var results = await HeadlessFixture.Dispatch(() =>
        {
            var person = new ExplosiveEquality();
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
        Assert.False(results.parentResult.Degraded);
        Assert.Empty(results.parentResult.Gaps);
        Assert.Equal("inherited", results.childResult.DataContext.Origin);
        Assert.NotNull(results.childResult.DataContext.InheritedFrom);
        Assert.Equal(typeof(ExplosiveEquality).FullName, results.childResult.DataContext.Type);
    }

    [Fact]
    public async Task GetBindings_Should_Not_Leak_Styled_DataContext_Priority()
    {
        var registry = new NodeRegistry();
        var service = new BindingDiagnosticsService(registry, AvaloniaCompat.Create().GetBindingInfo);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBlock();
            target.Styles.Add(new Style(selector => selector.OfType<TextBlock>())
            {
                Setters = { new Setter(StyledElement.DataContextProperty, new Person("Styled")) },
            });
            var window = new Window { Content = target };
            window.Show();
            var snapshot = registry.BeginSnapshot();
            var diagnostics = service.GetBindings(new NodeRef(snapshot, registry.Record(target)));
            window.Close();
            return diagnostics;
        });

        Assert.Equal("unknown", result.DataContext.Origin);
    }

    [Fact]
    public async Task GetBindings_Should_Aggregate_Unavailable_Compat_Fields()
    {
        var registry = new NodeRegistry();
        var fake = CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>>.Resolved(
            "bindingDiagnostics",
            _ => new AvaloniaBindingInfo(
                "BindingExpression", "Text", "Name", "Name", null, null, null, null,
                false, true, "LocalValue", "None", "present", false,
                new[] { "bindings.converter" }));
        var service = new BindingDiagnosticsService(registry, fake);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var target = Bound(new Binding("Name"), new Person("Ada"));
            var snapshot = registry.BeginSnapshot();
            return service.GetBindings(new NodeRef(snapshot, registry.Record(target)));
        });

        Assert.True(result.Degraded);
        Assert.Contains(result.Gaps, gap => gap.Field == "bindings.converter");
        Assert.Contains(Assert.Single(result.Bindings).Gaps, gap => gap.Field == "bindings.converter");
    }

    [Fact]
    public async Task GetBindings_Should_Use_The_Captured_Value_And_Bound_Composite_Evidence()
    {
        var registry = new NodeRegistry();
        var longDescription = new string('P', 400);
        var fake = CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>>.Resolved(
            "bindingDiagnostics",
            _ => new AvaloniaBindingInfo(
                "MultiBindingExpression", "Value", longDescription, longDescription,
                new Person("Ada"), typeof(Person).FullName, null, "captured",
                false, true, "LocalValue", "None", "present", false, []));
        var service = new BindingDiagnosticsService(registry, fake);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var target = new CountingControl { DataContext = new Person("Ada") };
            target.Bind(CountingControl.ValueProperty, new Binding("Name"));
            var readsBeforeInspection = target.ReadCount;
            var snapshot = registry.BeginSnapshot();

            var diagnostics = service.GetBindings(new NodeRef(snapshot, registry.Record(target)));

            Assert.Equal(readsBeforeInspection, target.ReadCount);
            return diagnostics;
        });

        var binding = Assert.Single(result.Bindings);
        Assert.Equal("multi-binding", binding.Kind);
        Assert.Null(binding.Path);
        Assert.Null(binding.Source);
        Assert.Null(binding.SourceType);
        Assert.Equal("captured", binding.CurrentValue.Text);
        Assert.Equal(BindingDiagnosticRules.MaxTextLength, binding.FrameworkDescription!.Length);
        Assert.Contains(binding.Gaps, gap => gap.Field == "bindings.children");
        Assert.DoesNotContain(binding.Gaps, gap => gap.Field == "bindings.path");
        Assert.DoesNotContain(binding.Gaps, gap => gap.Field == "bindings.source");
    }

    [Fact]
    public async Task GetBindings_Should_Degrade_When_DataContext_Is_Not_Available()
    {
        var registry = new NodeRegistry();
        var service = new BindingDiagnosticsService(registry, AvaloniaCompat.Create().GetBindingInfo);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var target = new AvaloniaObject();
            var snapshot = registry.BeginSnapshot();
            return service.GetBindings(new NodeRef(snapshot, registry.Record(target)));
        });

        Assert.Equal("unknown", result.DataContext.Origin);
        Assert.True(result.Degraded);
        Assert.Contains(result.Gaps, gap => gap.Field == "dataContext");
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

    private sealed class CountingControl : Control
    {
        public static readonly DirectProperty<CountingControl, string?> ValueProperty =
            AvaloniaProperty.RegisterDirect<CountingControl, string?>(
                nameof(Value), control => control.Value, (control, value) => control.Value = value);

        private string? _value;

        public int ReadCount { get; private set; }

        public string? Value
        {
            get
            {
                ReadCount++;
                return _value;
            }
            set => SetAndRaise(ValueProperty, ref _value, value);
        }
    }

    private sealed class ExplosiveEquality
    {
        public override bool Equals(object? obj) => throw new InvalidOperationException("Equals must not run");
        public override int GetHashCode() => 0;
    }

    private sealed class ThrowingConverter : IValueConverter
    {
        public static ThrowingConverter Instance { get; } = new();

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new InvalidOperationException("converter boom");

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
