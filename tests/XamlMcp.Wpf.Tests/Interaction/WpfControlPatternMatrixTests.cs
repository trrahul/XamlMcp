using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using XamlMcp.Protocol;
using XamlMcp.Wpf.Interaction;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Values;
using Xunit;

namespace XamlMcp.Wpf.Tests.Interaction;

public sealed class WpfControlPatternMatrixTests
{
    [Fact]
    public async Task Inbox_Control_Peers_Should_Advertise_The_Protocol_Vocabulary_They_Expose()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var controls = new (UIElement Control, string[] Expected)[]
            {
                (new Button { Content = "Button" }, ["invoke", "command"]),
                (new RepeatButton { Content = "Repeat" }, ["invoke", "command"]),
                (new ToggleButton { Content = "Toggle" }, ["toggle", "command"]),
                (new CheckBox { Content = "Check" }, ["toggle", "command"]),
                (new RadioButton { Content = "Radio" },
                    ["select", "addToSelection", "removeFromSelection", "command"]),
                (new TextBox(), ["value", "scroll"]),
                (new PasswordBox(), ["value", "scroll"]),
                (new ComboBox { IsEditable = true }, ["value", "expand", "collapse", "scroll"]),
                (new DatePicker(), ["value", "expand", "collapse"]),
                (new Slider(), ["rangeValue"]),
                (new ScrollBar(), ["rangeValue"]),
                (new ProgressBar(), ["rangeValue"]),
                (new TextBlock { Text = "Static" }, []),
                (new Label { Content = "Static" }, []),
                (new Border(), []),
            };
            var root = new StackPanel();
            foreach (var (control, _) in controls) root.Children.Add(control);
            using var source = Host(root);
            Layout(root);

            var nodes = new WpfNodeRegistry();
            var snapshotId = nodes.BeginSnapshot();
            var properties = new WpfPropertyService(nodes);
            foreach (var (control, expected) in controls)
            {
                var nodeRef = new NodeRef(snapshotId, nodes.Record(control));
                var actual = properties.GetProps(new PropsRequest { Ref = nodeRef }).Patterns;
                Assert.True(
                    expected.SequenceEqual(actual, StringComparer.Ordinal),
                    $"{control.GetType().Name}: expected [{string.Join(", ", expected)}], " +
                    $"actual [{string.Join(", ", actual)}]");
            }
            return 0;
        });
    }

    [Fact]
    public async Task ReadOnly_And_Disabled_Providers_Should_Return_CannotExecute_Without_Mutation()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var text = new TextBox { Text = "fixed", IsReadOnly = true };
            var progress = new ProgressBar { Minimum = 0, Maximum = 100, Value = 25 };
            var button = new Button { Content = "Disabled", IsEnabled = false };
            var clicks = 0;
            button.Click += (_, _) => clicks++;
            var root = new StackPanel { Children = { text, progress, button } };
            using var source = Host(root);
            Layout(root);

            var nodes = new WpfNodeRegistry();
            var snapshotId = nodes.BeginSnapshot();
            var service = new WpfActionService(nodes);
            var textRef = new NodeRef(snapshotId, nodes.Record(text));
            var progressRef = new NodeRef(snapshotId, nodes.Record(progress));
            var buttonRef = new NodeRef(snapshotId, nodes.Record(button));

            AssertCannot(() => service.InvokeAction(new ActionRequest
            {
                Ref = textRef,
                Pattern = "value",
                Args = StringValue("changed"),
            }));
            AssertCannot(() => service.InvokeAction(new ActionRequest
            {
                Ref = progressRef,
                Pattern = "rangeValue",
                Args = StringValue("60"),
            }));
            AssertCannot(() => service.InvokeAction(new ActionRequest
            {
                Ref = buttonRef,
                Pattern = "invoke",
            }));

            Assert.Equal("fixed", text.Text);
            Assert.Equal(25, progress.Value);
            Assert.Equal(0, clicks);
            return 0;
        });
    }

    [Fact]
    public async Task Hyperlink_Should_Advertise_And_Invoke_Its_Public_ContentElement_Provider()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var invoked = false;
            var hyperlink = new Hyperlink(new Run("Invoke"));
            hyperlink.Click += (_, _) => invoked = true;
            var text = new TextBlock();
            text.Inlines.Add(hyperlink);
            using var source = Host(text);
            Layout(text);

            var nodes = new WpfNodeRegistry();
            var snapshotId = nodes.BeginSnapshot();
            var nodeRef = new NodeRef(snapshotId, nodes.Record(hyperlink));
            var props = new WpfPropertyService(nodes).GetProps(new PropsRequest { Ref = nodeRef });

            Assert.Contains("invoke", props.Patterns);
            new WpfActionService(nodes).InvokeAction(new ActionRequest
            {
                Ref = nodeRef,
                Pattern = "invoke",
            });
            Assert.True(invoked);
            return 0;
        });
    }

    private static HwndSource Host(FrameworkElement root)
        => new(new HwndSourceParameters("m16-pattern-host")
        {
            Width = 800,
            Height = 600,
            WindowStyle = 0,
        })
        {
            RootVisual = root,
        };

    private static void Layout(FrameworkElement root)
    {
        root.Measure(new Size(800, 600));
        root.Arrange(new Rect(0, 0, 800, 600));
        root.UpdateLayout();
    }

    private static ValueDto StringValue(string value)
        => new(ValueKind.String, value, nameof(String), value, false);

    private static void AssertCannot(Action action)
        => Assert.Equal(
            InspectorErrorCode.CannotExecute,
            Assert.Throws<XamlMcp.Protocol.JsonRpc.InspectorRpcException>(action).Code);
}
