using System.ComponentModel;
using System.Reflection;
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
    // Keep the expected diagnostic contract independent of the production mode reader.
    internal static string? ExpectedMultiBindingMode { get; } = typeof(BindingExpressionBase).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        is "11.3.18" or "12.1.0" ? "OneWay" : null;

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

    [Theory]
    [InlineData(null)]
    [InlineData(BindingMode.Default)]
    [InlineData(BindingMode.OneWay)]
    [InlineData(BindingMode.OneTime)]
    [InlineData(BindingMode.TwoWay)]
    [InlineData(BindingMode.OneWayToSource)]
    public async Task MultiBinding_Should_Report_OneWay_Only_On_Verified_Runtimes(BindingMode? declaredMode)
    {
        await HeadlessFixture.Dispatch(() =>
        {
            VerifyMultiBinding(declaredMode, (target, declaration) => target.Bind(TextBox.TextProperty, declaration));
            return true;
        });
    }

    [Fact]
    public async Task Legacy_MultiBinding_Attachment_Should_Report_Its_Actual_Mode_When_Available()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            // 11.x: Initiate/Apply wrap the same runtime expression; both APIs are removed in 12.x.
            var initiate = typeof(MultiBinding).GetMethod("Initiate");
            if (HeadlessFixture.LoadedAvaloniaVersion.Major >= 12)
            {
                Assert.Null(initiate);
                return true;
            }
            Assert.NotNull(initiate);

            foreach (var mode in new[] { BindingMode.Default, BindingMode.OneWay, BindingMode.OneTime })
            {
                VerifyMultiBinding(mode, (target, declaration) =>
                {
                    var instanced = initiate.Invoke(declaration, [target, TextBox.TextProperty, null, false]);
                    Assert.NotNull(instanced);
                    var apply = typeof(BindingOperations).GetMethod(
                        "Apply", [typeof(AvaloniaObject), typeof(AvaloniaProperty), instanced.GetType()]);
                    Assert.NotNull(apply);
                    return Assert.IsAssignableFrom<IDisposable>(apply.Invoke(null, [target, TextBox.TextProperty, instanced]));
                });
            }
            return true;
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("11.3.19")]
    [InlineData("12.1.1")]
    [InlineData("13.0.0")]
    public async Task Unverified_MultiBinding_Runtime_Should_Degrade_Only_The_Mode(string? runtimeVersion)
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
            var readMode = BindingModeCompat.CreateReader(runtimeVersion);
            var readInfo = compat.GetBindingInfo.Require();
            var unavailableMode = CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>>.Resolved(
                "bindingDiagnostics", item => readInfo(item) with { Mode = readMode(item) });
            var info = unavailableMode.Require()(expression);
            Assert.Equal("multi-binding", info.Kind);
            Assert.Null(info.Mode);
            Assert.True(info.IsRunning);

            var result = Inspect(target, unavailableMode);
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

    private static void VerifyMultiBinding(
        BindingMode? declaredMode,
        Func<TextBox, MultiBinding, IDisposable> attach)
    {
        var first = new ObservableName("Ada");
        var last = new ObservableName("Lovelace");
        var target = new TextBox();
        Assert.Equal(BindingMode.TwoWay, TextBox.TextProperty.GetMetadata(target).DefaultBindingMode);
        var declaration = new MultiBinding
        {
            StringFormat = "{0} {1}",
            Bindings =
            {
                new Binding(nameof(ObservableName.Name)) { Source = first },
                new Binding(nameof(ObservableName.Name)) { Source = last },
            },
        };
        if (declaredMode is { } mode)
        {
            declaration.Mode = mode;
        }

        using var binding = attach(target, declaration);
        Assert.Equal("Ada Lovelace", target.Text);
        AssertMode(target, TextBox.TextProperty, ExpectedMultiBindingMode);
        if (ExpectedMultiBindingMode is null)
        {
            return;
        }

        first.Name = "Grace";
        last.Name = "Hopper";
        Assert.Equal("Grace Hopper", target.Text);
        AssertMode(target, TextBox.TextProperty, "OneWay");

        target.SetCurrentValue(TextBox.TextProperty, "Local edit");
        BindingOperations.GetBindingExpressionBase(target, TextBox.TextProperty)!.UpdateSource();
        Assert.Equal("Grace", first.Name);
        Assert.Equal("Hopper", last.Name);
        first.Name = "Katherine";
        Assert.Equal("Katherine Hopper", target.Text);
        AssertMode(target, TextBox.TextProperty, "OneWay");
    }

    private static void AssertMode(AvaloniaObject target, AvaloniaProperty property, string? expected)
    {
        var expression = BindingOperations.GetBindingExpressionBase(target, property);
        Assert.NotNull(expression);
        var info = BindingDiagnosticsCompat.ResolveGetBindingInfo().Require()(expression);
        Assert.Equal(expected, info.Mode);

        var result = Inspect(target);
        var binding = Assert.Single(result.Bindings, item => item.TargetProperty == property.Name);
        Assert.Equal(expected, binding.Mode);
        if (expected is null)
        {
            Assert.Contains(binding.Gaps, gap => gap.Field == "bindings.mode");
            Assert.Contains(result.Gaps, gap => gap.Field == "bindings.mode");
            Assert.True(result.Degraded);
            return;
        }
        Assert.DoesNotContain(binding.Gaps, gap => gap.Field == "bindings.mode");
    }

    private static BindingsResult Inspect(
        AvaloniaObject target,
        CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>>? bindingInfo = null)
    {
        var nodes = new NodeRegistry();
        var snapshot = nodes.BeginSnapshot();
        var service = new BindingDiagnosticsService(nodes, bindingInfo ?? AvaloniaCompat.Create().GetBindingInfo);
        return service.GetBindings(new NodeRef(snapshot, nodes.Record(target)));
    }

    private sealed class Person
    {
        public string Name { get; set; } = "Ada";
    }

    private sealed class ObservableName(string name) : INotifyPropertyChanged
    {
        private string _name = name;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }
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
