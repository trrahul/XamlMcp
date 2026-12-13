using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Markup.Xaml.MarkupExtensions;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Values;

public sealed class BindingModeTests
{
    [Theory]
    [InlineData(BindingMode.OneWay)]
    [InlineData(BindingMode.TwoWay)]
    [InlineData(BindingMode.OneTime)]
    [InlineData(BindingMode.OneWayToSource)]
    public async Task Reflection_Binding_Should_Report_The_Attached_Mode(BindingMode mode)
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBox { DataContext = new Person(), Text = "Initial" };
            var declaration = new Binding(nameof(Person.Name)) { Mode = mode };
            target.Bind(TextBox.TextProperty, declaration);

            // Changing the reusable declaration must not change an already attached expression.
            declaration.Mode = mode == BindingMode.OneWay ? BindingMode.TwoWay : BindingMode.OneWay;

            AssertMode(target, TextBox.TextProperty, mode.ToString());
            return true;
        });
    }

    [Fact]
    public async Task Default_Mode_Should_Use_Target_Metadata_Including_Derived_Overrides()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var source = new Person();
            var display = new TextBlock { DataContext = source };
            var editor = new TextBox { DataContext = source };
            var derived = new TwoWayTextBlock { DataContext = source };
            display.Bind(TextBlock.TextProperty, new Binding(nameof(Person.Name)));
            editor.Bind(TextBox.TextProperty, new Binding(nameof(Person.Name)));
            derived.Bind(TextBlock.TextProperty, new Binding(nameof(Person.Name)));

            AssertMode(display, TextBlock.TextProperty, "OneWay");
            AssertMode(editor, TextBox.TextProperty, "TwoWay");
            AssertMode(derived, TextBlock.TextProperty, "TwoWay");
            return true;
        });
    }

    [Theory]
    [InlineData(BindingMode.Default, "TwoWay")]
    [InlineData(BindingMode.OneWay, "OneWay")]
    [InlineData(BindingMode.OneTime, "OneTime")]
    public async Task Compiled_Binding_Should_Report_Its_Effective_Mode(BindingMode mode, string expected)
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBox();
            target.Bind(TextBox.TextProperty, new CompiledBindingExtension { Source = "Ada", Mode = mode });

            Assert.Equal("Ada", target.Text);
            AssertMode(target, TextBox.TextProperty, expected);
            return true;
        });
    }

    [Theory]
    [InlineData(BindingMode.Default, "OneWay")]
    [InlineData(BindingMode.OneWay, "OneWay")]
    [InlineData(BindingMode.TwoWay, "TwoWay")]
    public async Task Template_Default_Should_Remain_OneWay_On_A_TwoWay_Property(BindingMode mode, string expected)
    {
        await HeadlessFixture.Dispatch(() =>
        {
            TextBox? editor = null;
            var parent = new ContentControl
            {
                Content = "Ada",
                Template = new FuncControlTemplate<ContentControl>((_, _) =>
                {
                    editor = new TextBox();
                    // The indexer selects the binding overload on both lines; in 11.x
                    // TemplateBinding also implements IObservable, whose priority differs.
                    editor[!TextBox.TextProperty] = new TemplateBinding(ContentControl.ContentProperty) { Mode = mode };
                    return editor;
                }),
            };
            parent.ApplyTemplate();
            Assert.NotNull(editor);
            Assert.Equal(BindingMode.TwoWay, TextBox.TextProperty.GetMetadata(editor).DefaultBindingMode);
            Assert.Equal("Ada", editor.Text);
            AssertMode(editor, TextBox.TextProperty, expected);

            editor.SetCurrentValue(TextBox.TextProperty, "Grace");
            Assert.Equal(mode == BindingMode.TwoWay ? "Grace" : "Ada", parent.Content);
            return true;
        });
    }

    [Theory]
    [InlineData(BindingMode.Default, "OneWay")]
    [InlineData(BindingMode.OneWay, "OneWay")]
    [InlineData(BindingMode.TwoWay, "TwoWay")]
    [InlineData(BindingMode.OneTime, "OneTime")]
    [InlineData(BindingMode.OneWayToSource, "OneWayToSource")]
    public async Task Indexer_Binding_Should_Report_The_Runtime_Direction(BindingMode mode, string expected)
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var source = new TextBox { Text = "Ada" };
            var target = new TextBox { Text = "Initial" };
            var descriptor = TextBox.TextProperty.Bind();
            descriptor.Mode = mode;
            target.Bind(TextBox.TextProperty, source[descriptor]);

            AssertMode(target, TextBox.TextProperty, expected);
            return true;
        });
    }

    [Fact]
    public async Task Unrecognized_Mode_Should_Degrade_Only_That_Field()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBlock { DataContext = new Person() };
            target.Bind(Control.TagProperty, new MultiBinding
            {
                Bindings = { new Binding(nameof(Person.Name)) },
            });
            var compat = AvaloniaCompat.Create();
            Assert.True(compat.GetBindingInfo.IsResolved);
            var expression = BindingOperations.GetBindingExpressionBase(target, Control.TagProperty);
            Assert.NotNull(expression);
            var info = compat.GetBindingInfo.Require()(expression);
            Assert.Equal("multi-binding", info.Kind);
            Assert.Null(info.Mode);
            Assert.True(info.IsRunning);

            var result = Inspect(target);
            var binding = Assert.Single(result.Bindings, item => item.TargetProperty == "Tag");
            Assert.Null(binding.Mode);
            Assert.Contains(binding.Gaps, gap => gap.Field == "bindings.mode");
            Assert.Contains(result.Gaps, gap => gap.Field == "bindings.mode");
            Assert.True(result.Degraded);
            return true;
        });
    }

    [Fact]
    public async Task Effective_Mode_Should_Survive_Protocol_Serialization()
    {
        var result = await HeadlessFixture.Dispatch(() =>
        {
            var target = new TextBox { DataContext = new Person() };
            target.Bind(TextBox.TextProperty, new Binding(nameof(Person.Name)));
            return Inspect(target);
        });

        var json = JsonSerializer.Serialize(result, InspectorJson.Options);
        var roundTrip = JsonSerializer.Deserialize<BindingsResult>(json, InspectorJson.Options);

        Assert.NotNull(roundTrip);
        Assert.Equal("TwoWay", Assert.Single(roundTrip.Bindings).Mode);
        Assert.DoesNotContain(roundTrip.Gaps, gap => gap.Field == "bindings.mode");
    }

    private static void AssertMode(AvaloniaObject target, AvaloniaProperty property, string expected)
    {
        var expression = BindingOperations.GetBindingExpressionBase(target, property);
        Assert.NotNull(expression);
        var info = BindingDiagnosticsCompat.ResolveGetBindingInfo().Require()(expression);
        Assert.Equal(expected, info.Mode);

        var result = Inspect(target);
        var binding = Assert.Single(result.Bindings, item => item.TargetProperty == property.Name);
        Assert.Equal(expected, binding.Mode);
        Assert.DoesNotContain(binding.Gaps, gap => gap.Field == "bindings.mode");
    }

    private static BindingsResult Inspect(AvaloniaObject target)
    {
        var nodes = new NodeRegistry();
        var snapshot = nodes.BeginSnapshot();
        var service = new BindingDiagnosticsService(nodes, AvaloniaCompat.Create().GetBindingInfo);
        return service.GetBindings(new NodeRef(snapshot, nodes.Record(target)));
    }

    private sealed class Person
    {
        public string Name { get; set; } = "Ada";
    }

    private sealed class TwoWayTextBlock : TextBlock
    {
        static TwoWayTextBlock()
        {
            TextProperty.OverrideMetadata<TwoWayTextBlock>(
                new StyledPropertyMetadata<string?>(defaultBindingMode: BindingMode.TwoWay));
        }
    }
}
