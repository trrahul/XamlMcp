using System.Windows.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Interaction;
using XamlMcp.WinUI.Nodes;
using Xunit;

namespace XamlMcp.WinUI.Tests.Interaction;

public sealed class WinUiActionServiceTests
{
    [Fact]
    public async Task Actions_Should_Mutate_Common_Controls_And_Report_Resulting_State()
    {
        await WithControlsAsync((service, refs, controls) =>
        {
            var invoked = false;
            controls.Button.Click += (_, _) => invoked = true;

            service.InvokeAction(new ActionRequest { Ref = refs.Button, Pattern = "invoke" });
            var toggled = service.InvokeAction(new ActionRequest { Ref = refs.Check, Pattern = "toggle" });
            var valued = service.InvokeAction(new ActionRequest
            {
                Ref = refs.Text, Pattern = "value", Args = Text("hello"),
            });
            var ranged = service.InvokeAction(new ActionRequest
            {
                Ref = refs.Slider, Pattern = "rangeValue", Args = Text("4.5"),
            });
            service.InvokeAction(new ActionRequest { Ref = refs.Combo, Pattern = "expand" });
            var collapsed = service.InvokeAction(new ActionRequest { Ref = refs.Combo, Pattern = "collapse" });
            var selected = service.InvokeAction(new ActionRequest { Ref = refs.Selection, Pattern = "select" });
            var removed = service.InvokeAction(new ActionRequest
            {
                Ref = refs.Selection, Pattern = "removeFromSelection",
            });

            Assert.True(invoked);
            Assert.True(controls.Check.IsChecked);
            Assert.Equal("hello", controls.Text.Text);
            Assert.Equal(4.5, controls.Slider.Value);
            Assert.False(controls.Combo.IsExpanded);
            Assert.NotNull(toggled.State);
            Assert.Equal("hello", valued.State?.Text);
            Assert.Equal("4.5", ranged.State?.Text);
            Assert.Contains("Collapsed", collapsed.State?.Text, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("True", selected.State?.Text);
            Assert.Equal("False", removed.State?.Text);
        });
    }

    [Fact]
    public async Task Scroll_Command_And_Invalid_Actions_Should_Use_Typed_Outcomes()
    {
        await WithControlsAsync((service, refs, controls) =>
        {
            service.InvokeAction(new ActionRequest
            {
                Ref = refs.Scroll,
                Pattern = "scroll",
                ScrollHorizontal = 50,
                ScrollVertical = 50,
            });
            Assert.True(controls.Scroll.ScrollableWidth > 0);
            Assert.True(controls.Scroll.ScrollableHeight > 0);

            var command = new RecordingCommand();
            controls.Button.Command = command;
            controls.Button.CommandParameter = 7;
            service.InvokeAction(new ActionRequest { Ref = refs.Button, Pattern = "command" });
            Assert.Equal(7, command.ExecutedWith);

            controls.Multi.FirstCommand = new RecordingCommand();
            controls.Multi.SecondCommand = new RecordingCommand();
            AssertCode(InspectorErrorCode.AmbiguousCommand, () => service.InvokeAction(
                new ActionRequest { Ref = refs.Multi, Pattern = "command" }));
            service.InvokeAction(new ActionRequest
            {
                Ref = refs.Multi,
                Pattern = "command",
                CommandProperty = nameof(MultiCommandElement.SecondCommand),
            });
            Assert.NotNull(((RecordingCommand)controls.Multi.SecondCommand).ExecutedWithMarker);

            AssertCode(InspectorErrorCode.InvalidQuery, () => service.InvokeAction(
                new ActionRequest { Ref = refs.Button, Pattern = "mystery" }));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.InvokeAction(
                new ActionRequest { Ref = refs.Scroll, Pattern = "scroll", ScrollHorizontal = 101 }));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.InvokeAction(
                new ActionRequest { Ref = refs.Slider, Pattern = "rangeValue", Args = Text("bad") }));
            controls.Button.IsEnabled = false;
            AssertCode(InspectorErrorCode.CannotExecute, () => service.InvokeAction(
                new ActionRequest { Ref = refs.Button, Pattern = "invoke" }));
        });
    }

    private static async Task WithControlsAsync(
        Action<WinUiActionService, ControlRefs, Controls> assertion)
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var controls = new Controls();
            var elements = new FrameworkElement[]
            {
                controls.Button, controls.Check, controls.Text, controls.Slider,
                controls.Combo, controls.Scroll, controls.Selection, controls.Multi,
            };
            root.Children.Add(controls.Button);
            root.Children.Add(controls.Check);
            root.Children.Add(controls.Text);
            root.Children.Add(controls.Slider);
            root.Children.Add(controls.Combo);
            root.Children.Add(controls.Scroll);
            root.Children.Add(controls.Selection);
            root.Children.Add(controls.Multi);
            root.UpdateLayout();
            try
            {
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var snapshot = nodes.BeginSnapshot();
                var refs = new ControlRefs(
                    Ref(controls.Button), Ref(controls.Check), Ref(controls.Text),
                    Ref(controls.Slider), Ref(controls.Combo), Ref(controls.Scroll),
                    Ref(controls.Selection), Ref(controls.Multi));
                assertion(new WinUiActionService(nodes), refs, controls);
                NodeRef Ref(DependencyObject value) => new(snapshot, nodes.Record(value));
            }
            finally
            {
                foreach (var element in elements) { root.Children.Remove(element); }
            }
            return true;
        });
    }

    private static ValueDto Text(string value)
        => new(ValueKind.String, value, nameof(String), value, false);

    private static void AssertCode(InspectorErrorCode code, Action action)
        => Assert.Equal(code, Assert.Throws<InspectorRpcException>(action).Code);

    private sealed class Controls
    {
        public Button Button { get; } = new() { Content = "go" };
        public CheckBox Check { get; } = new();
        public ValueElement Text { get; } = new();
        public RangeElement Slider { get; } = new();
        public ExpandElement Combo { get; } = new();
        public ScrollViewer Scroll { get; } = new()
        {
            Width = 40,
            Height = 40,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new Border { Width = 300, Height = 300 },
        };
        public SelectionElement Selection { get; } = new();
        public MultiCommandElement Multi { get; } = new();
    }

    private sealed record ControlRefs(
        NodeRef Button, NodeRef Check, NodeRef Text, NodeRef Slider, NodeRef Combo, NodeRef Scroll,
        NodeRef Selection, NodeRef Multi);

    private sealed class ValueElement : FrameworkElement
    {
        public string Text { get; set; } = string.Empty;
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(ValueElement owner) : FrameworkElementAutomationPeer(owner), IValueProvider
        {
            public bool IsReadOnly => false;
            public string Value => owner.Text;
            public void SetValue(string value) => owner.Text = value;
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.Value ? this : base.GetPatternCore(patternInterface);
        }
    }

    private sealed class RangeElement : FrameworkElement
    {
        public double Value { get; set; }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(RangeElement owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
        {
            public bool IsReadOnly => false;
            public double LargeChange => 1;
            public double SmallChange => 0.1;
            public double Maximum => 10;
            public double Minimum => 0;
            public double Value => owner.Value;
            public void SetValue(double value) => owner.Value = value;
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.RangeValue ? this : base.GetPatternCore(patternInterface);
        }
    }

    private sealed class ExpandElement : FrameworkElement
    {
        public bool IsExpanded { get; set; }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(ExpandElement owner) : FrameworkElementAutomationPeer(owner), IExpandCollapseProvider
        {
            public ExpandCollapseState ExpandCollapseState
                => owner.IsExpanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
            public void Expand() => owner.IsExpanded = true;
            public void Collapse() => owner.IsExpanded = false;
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.ExpandCollapse ? this : base.GetPatternCore(patternInterface);
        }
    }

    private sealed class SelectionElement : FrameworkElement
    {
        public bool IsSelected { get; set; }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(SelectionElement owner)
            : FrameworkElementAutomationPeer(owner), ISelectionItemProvider
        {
            public bool IsSelected => owner.IsSelected;
            public IRawElementProviderSimple? SelectionContainer => null;
            public void AddToSelection() => owner.IsSelected = true;
            public void RemoveFromSelection() => owner.IsSelected = false;
            public void Select() => owner.IsSelected = true;
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.SelectionItem ? this : base.GetPatternCore(patternInterface);
        }
    }

    private sealed class MultiCommandElement : FrameworkElement
    {
        public ICommand? FirstCommand { get; set; }
        public object? FirstCommandParameter { get; set; }
        public ICommand? SecondCommand { get; set; }
    }

    private sealed class RecordingCommand : ICommand
    {
        public object? ExecutedWith { get; private set; }
        public object? ExecutedWithMarker { get; private set; }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter)
        {
            ExecutedWith = parameter;
            ExecutedWithMarker = new object();
        }
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
