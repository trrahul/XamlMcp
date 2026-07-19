using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Interaction;
using XamlMcp.Wpf.Nodes;
using Xunit;

namespace XamlMcp.Wpf.Tests.Interaction;

public sealed class WpfActionServiceTests
{
    [Fact]
    public async Task Provider_Actions_Should_Mutate_Common_Wpf_Controls()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var check = new CheckBox();
            var text = new TextBox();
            var slider = new Slider { Minimum = 0, Maximum = 10 };
            var expander = new Expander();
            var root = new StackPanel { Children = { check, text, slider, expander } };
            using var source = Host(root);
            Layout(root);
            var (service, refs) = CreateService(check, text, slider, expander);

            var toggled = service.InvokeAction(new ActionRequest { Ref = refs[0], Pattern = "toggle" });
            var valued = service.InvokeAction(new ActionRequest
            {
                Ref = refs[1], Pattern = "value", Args = Text("hello"),
            });
            var ranged = service.InvokeAction(new ActionRequest
            {
                Ref = refs[2], Pattern = "rangeValue", Args = Text("4.5"),
            });
            var expanded = service.InvokeAction(new ActionRequest { Ref = refs[3], Pattern = "expand" });
            var collapsed = service.InvokeAction(new ActionRequest { Ref = refs[3], Pattern = "collapse" });

            Assert.True(check.IsChecked);
            Assert.Equal("hello", text.Text);
            Assert.Equal(4.5, slider.Value);
            Assert.False(expander.IsExpanded);
            Assert.Equal("On", toggled.State?.Text);
            Assert.Equal("hello", valued.State?.Text);
            Assert.Equal("4.5", ranged.State?.Text);
            Assert.Equal("Expanded", expanded.State?.Text);
            Assert.Equal("Collapsed", collapsed.State?.Text);

            text.IsReadOnly = true;
            AssertCode(InspectorErrorCode.CannotExecute, () => service.InvokeAction(new ActionRequest
            {
                Ref = refs[1], Pattern = "value", Args = Text("blocked"),
            }));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.InvokeAction(new ActionRequest
            {
                Ref = refs[2], Pattern = "rangeValue", Args = Text("11"),
            }));
            return 0;
        });
    }

    [Fact]
    public async Task Invoke_Selection_And_Scroll_Should_Use_Public_Automation_Providers()
    {
        await using var fixture = new WpfStaFixture();
        var clicked = false;
        await fixture.InvokeAsync(() =>
        {
            var button = new Button { Content = "go" };
            button.Click += (_, _) => clicked = true;
            var item = new RadioButton { Content = "item" };
            var content = new Border { Width = 300, Height = 300 };
            var scroller = new ScrollViewer
            {
                Width = 40,
                Height = 40,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = content,
            };
            var root = new StackPanel { Children = { button, item, scroller } };
            using var source = Host(root);
            Layout(root);
            var (service, refs) = CreateService(button, item, scroller);

            service.InvokeAction(new ActionRequest { Ref = refs[0], Pattern = "invoke" });
            var selected = service.InvokeAction(new ActionRequest { Ref = refs[1], Pattern = "select" });
            var added = service.InvokeAction(new ActionRequest
            {
                Ref = refs[1], Pattern = "addToSelection",
            });
            service.InvokeAction(new ActionRequest
            {
                Ref = refs[2], Pattern = "scroll", ScrollHorizontal = 50, ScrollVertical = 50,
            });
            scroller.UpdateLayout();

            Assert.True(item.IsChecked);
            Assert.Equal("True", selected.State?.Text);
            Assert.Equal("True", added.State?.Text);
            Assert.True(scroller.HorizontalOffset > 0);
            Assert.True(scroller.VerticalOffset > 0);

            item.IsChecked = false;
            var removed = service.InvokeAction(new ActionRequest
            {
                Ref = refs[1], Pattern = "removeFromSelection",
            });
            Assert.Equal("False", removed.State?.Text);
            return 0;
        });
        await fixture.Dispatcher.InvokeAsync(() =>
        {
            Assert.True(clicked);
            return 0;
        }, DispatcherPriority.ApplicationIdle).Task;
    }

    [Fact]
    public async Task Command_Should_Execute_One_Selected_Descriptor_Slot_And_Report_Ambiguity()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var first = new RecordingCommand();
            var second = new RecordingCommand();
            var target = new MultiCommandElement
            {
                FirstCommand = first,
                FirstCommandParameter = 7,
                SecondCommand = second,
            };
            var (service, refs) = CreateService(target);

            AssertCode(InspectorErrorCode.AmbiguousCommand, () => service.InvokeAction(
                new ActionRequest { Ref = refs[0], Pattern = "command" }));
            service.InvokeAction(new ActionRequest
            {
                Ref = refs[0],
                Pattern = "command",
                CommandProperty = nameof(MultiCommandElement.FirstCommand),
            });

            Assert.Equal(7, first.ExecutedWith);
            Assert.Null(second.ExecutedWith);

            service.InvokeAction(new ActionRequest
            {
                Ref = refs[0],
                Pattern = "command",
                CommandProperty = nameof(MultiCommandElement.FirstCommand),
                Args = new ValueDto(ValueKind.Number, "9", null, null, false),
            });
            Assert.IsType<int>(first.ExecutedWith);
            Assert.Equal(9, first.ExecutedWith);
            return 0;
        });
    }

    [Fact]
    public async Task Invalid_Or_Unavailable_Actions_Should_Return_Typed_Errors()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var border = new Border();
            var slider = new Slider();
            var (service, refs) = CreateService(border, slider);

            AssertCode(InspectorErrorCode.InvalidQuery, () => service.InvokeAction(
                new ActionRequest { Ref = refs[0], Pattern = "mystery" }));
            AssertCode(InspectorErrorCode.CannotExecute, () => service.InvokeAction(
                new ActionRequest { Ref = refs[0], Pattern = "invoke" }));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.InvokeAction(
                new ActionRequest { Ref = refs[1], Pattern = "rangeValue", Args = Text("NaN?") }));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.InvokeAction(
                new ActionRequest { Ref = refs[0], Pattern = "scroll", ScrollHorizontal = 101 }));
            return 0;
        });
    }

    [Fact]
    public async Task Value_Action_Should_Reject_A_Provider_Silent_NoOp()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var picker = new DatePicker { SelectedDate = new DateTime(2026, 7, 19) };
            using var source = Host(picker);
            Layout(picker);
            var textBefore = picker.Text;
            var selectedBefore = picker.SelectedDate;
            var (service, refs) = CreateService(picker);

            AssertCode(InspectorErrorCode.CannotExecute, () => service.InvokeAction(
                new ActionRequest
                {
                    Ref = refs[0],
                    Pattern = "value",
                    Args = Text("not-a-date"),
                }));

            Assert.Equal(textBefore, picker.Text);
            Assert.Equal(selectedBefore, picker.SelectedDate);
            return 0;
        });
    }

    private static (WpfActionService Service, NodeRef[] Refs) CreateService(params DependencyObject[] controls)
    {
        var nodes = new WpfNodeRegistry();
        var snapshot = nodes.BeginSnapshot();
        var refs = controls.Select(control => new NodeRef(snapshot, nodes.Record(control))).ToArray();
        return (new WpfActionService(nodes), refs);
    }

    private static ValueDto Text(string value)
        => new(ValueKind.String, value, nameof(String), value, false);

    private static HwndSource Host(FrameworkElement root)
        => new(new HwndSourceParameters("action-host") { Width = 200, Height = 200, WindowStyle = 0 })
        {
            RootVisual = root,
        };

    private static void Layout(FrameworkElement root)
    {
        root.Measure(new Size(200, 200));
        root.Arrange(new Rect(0, 0, 200, 200));
        root.UpdateLayout();
    }

    private static void AssertCode(InspectorErrorCode code, Action action)
        => Assert.Equal(code, Assert.Throws<InspectorRpcException>(action).Code);

    private sealed class RecordingCommand : ICommand
    {
        public object? ExecutedWith { get; private set; }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => ExecutedWith = parameter;
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }

    private sealed class MultiCommandElement : FrameworkElement
    {
        public ICommand? FirstCommand { get; set; }
        public int FirstCommandParameter { get; set; }
        public ICommand? SecondCommand { get; set; }
    }
}
