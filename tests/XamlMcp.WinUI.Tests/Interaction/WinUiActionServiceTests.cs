using System.Windows.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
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
    public async Task Toggle_Should_Cycle_A_Three_State_ToggleButton()
    {
        await WithControlsAsync((service, refs, controls) =>
        {
            controls.Check.IsThreeState = true;
            controls.Check.IsChecked = false;

            service.InvokeAction(new ActionRequest { Ref = refs.Check, Pattern = "toggle" });
            Assert.True(controls.Check.IsChecked);

            service.InvokeAction(new ActionRequest { Ref = refs.Check, Pattern = "toggle" });
            Assert.Null(controls.Check.IsChecked);

            service.InvokeAction(new ActionRequest { Ref = refs.Check, Pattern = "toggle" });
            Assert.False(controls.Check.IsChecked);
        });
    }

    [Fact]
    public async Task Scroll_Command_And_Invalid_Actions_Should_Use_Typed_Outcomes()
    {
        await WithControlsAsync(async (service, refs, controls) =>
        {
            await service.InvokeActionAsync(new ActionRequest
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
            await AssertCodeAsync(InspectorErrorCode.InvalidQuery, () => service.InvokeActionAsync(
                new ActionRequest { Ref = refs.Scroll, Pattern = "scroll", ScrollHorizontal = 101 }));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.InvokeAction(
                new ActionRequest { Ref = refs.Slider, Pattern = "rangeValue", Args = Text("bad") }));
            controls.Button.IsEnabled = false;
            var disabledCommand = new RecordingCommand();
            controls.Button.Command = disabledCommand;
            AssertCode(InspectorErrorCode.CannotExecute, () => service.InvokeAction(
                new ActionRequest { Ref = refs.Button, Pattern = "command" }));
            Assert.Null(disabledCommand.ExecutedWithMarker);
            AssertCode(InspectorErrorCode.CannotExecute, () => service.InvokeAction(
                new ActionRequest { Ref = refs.Button, Pattern = "invoke" }));
        });
    }

    [Fact]
    public async Task Selection_Should_Respect_The_Owning_Selectors_Selection_Mode()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var list = new ListView
            {
                Width = 120,
                Height = 100,
                SelectionMode = ListViewSelectionMode.Single,
            };
            list.Items.Add("first");
            list.Items.Add("second");
            var comboItem = new ProviderlessComboBoxItem { Content = "choice" };
            var combo = new ComboBox { Width = 120, Items = { comboItem } };
            root.Children.Add(list);
            root.Children.Add(combo);
            try
            {
                list.SelectedIndex = 0;
                list.ScrollIntoView(list.Items[1]);
                root.UpdateLayout();
                var first = Assert.IsType<ListViewItem>(list.ContainerFromIndex(0));
                var second = Assert.IsType<ListViewItem>(list.ContainerFromIndex(1));
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var secondRef = new NodeRef(nodes.BeginSnapshot(), nodes.Record(second));
                var service = new WinUiActionService(nodes);

                Assert.DoesNotContain("addToSelection", WinUiActionPatterns.Discover(second, false));
                AssertCode(InspectorErrorCode.CannotExecute, () => service.InvokeAction(
                    new ActionRequest { Ref = secondRef, Pattern = "addToSelection" }));

                Assert.True(first.IsSelected);
                Assert.False(second.IsSelected);

                list.SelectionMode = ListViewSelectionMode.Multiple;
                Assert.Contains("addToSelection", WinUiActionPatterns.Discover(second, false));

                var comboRef = new NodeRef(nodes.BeginSnapshot(), nodes.Record(comboItem));
                Assert.DoesNotContain("addToSelection", WinUiActionPatterns.Discover(comboItem, false));
                AssertCode(InspectorErrorCode.CannotExecute, () => service.InvokeAction(
                    new ActionRequest { Ref = comboRef, Pattern = "addToSelection" }));
            }
            finally
            {
                root.Children.Remove(list);
                root.Children.Remove(combo);
            }
            return true;
        });
    }

    [Fact]
    public async Task ExpandCollapse_Should_Report_The_ComboBox_State_Read_Back()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var comboBox = new ComboBox { Width = 120, Items = { "choice" } };
            root.Children.Add(comboBox);
            try
            {
                root.UpdateLayout();
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var comboRef = new NodeRef(nodes.BeginSnapshot(), nodes.Record(comboBox));
                var service = new WinUiActionService(nodes);
                comboBox.DropDownOpened += CloseImmediately;
                AssertCode(InspectorErrorCode.CannotExecute, () => service.InvokeAction(
                    new ActionRequest { Ref = comboRef, Pattern = "expand" }));

                Assert.False(comboBox.IsDropDownOpen);
            }
            finally
            {
                comboBox.DropDownOpened -= CloseImmediately;
                root.Children.Remove(comboBox);
            }

            void CloseImmediately(object? sender, object args) => comboBox.IsDropDownOpen = false;
            return true;
        });
    }

    [Fact]
    public async Task Provider_Postconditions_Should_Reject_Silent_NoOps()
    {
        await WithControlsAsync((service, refs, controls) =>
        {
            controls.Text.IgnoreWrites = true;

            AssertCode(InspectorErrorCode.CannotExecute, () => service.InvokeAction(
                new ActionRequest { Ref = refs.Text, Pattern = "value", Args = Text("ignored") }));
        });
    }

    [Fact]
    public async Task Discovery_And_Dispatch_Should_Agree_For_A_Providerless_Control_Fallback()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var toggle = new ProviderlessToggleButton();
            root.Children.Add(toggle);
            try
            {
                root.UpdateLayout();
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var toggleRef = new NodeRef(nodes.BeginSnapshot(), nodes.Record(toggle));

                Assert.Contains("toggle", WinUiActionPatterns.Discover(toggle, false));
                new WinUiActionService(nodes).InvokeAction(
                    new ActionRequest { Ref = toggleRef, Pattern = "toggle" });
                Assert.True(toggle.IsChecked);
            }
            finally { root.Children.Remove(toggle); }
            return true;
        });
    }

    [Fact]
    public async Task Async_Scroll_Should_Reject_A_Provider_That_Does_Not_Move()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var scroll = new NoOpScrollElement();
            root.Children.Add(scroll);
            try
            {
                root.UpdateLayout();
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var scrollRef = new NodeRef(nodes.BeginSnapshot(), nodes.Record(scroll));
                var service = new WinUiActionService(nodes);

                var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
                    service.InvokeActionAsync(new ActionRequest
                    {
                        Ref = scrollRef,
                        Pattern = "scroll",
                        ScrollHorizontal = 50,
                    }));

                Assert.Equal(InspectorErrorCode.CannotExecute, exception.Code);
            }
            finally { root.Children.Remove(scroll); }
            return true;
        });
    }

    private static async Task WithControlsAsync(
        Action<WinUiActionService, ControlRefs, Controls> assertion)
        => await WithControlsAsync((service, refs, controls) =>
        {
            assertion(service, refs, controls);
            return Task.CompletedTask;
        });

    private static async Task WithControlsAsync(
        Func<WinUiActionService, ControlRefs, Controls, Task> assertion)
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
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
                await assertion(new WinUiActionService(nodes), refs, controls);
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

    private static async Task AssertCodeAsync(InspectorErrorCode code, Func<Task> action)
        => Assert.Equal(code, (await Assert.ThrowsAsync<InspectorRpcException>(action)).Code);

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
        public bool IgnoreWrites { get; set; }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(ValueElement owner) : FrameworkElementAutomationPeer(owner), IValueProvider
        {
            public bool IsReadOnly => false;
            public string Value => owner.Text;
            public void SetValue(string value)
            {
                if (!owner.IgnoreWrites) { owner.Text = value; }
            }
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.Value ? this : base.GetPatternCore(patternInterface);
        }
    }

    private sealed class NoOpScrollElement : FrameworkElement
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(NoOpScrollElement owner)
            : FrameworkElementAutomationPeer(owner), IScrollProvider
        {
            public bool HorizontallyScrollable => true;
            public double HorizontalScrollPercent => 0;
            public double HorizontalViewSize => 10;
            public bool VerticallyScrollable => false;
            public double VerticalScrollPercent => -1;
            public double VerticalViewSize => 100;
            public void Scroll(ScrollAmount horizontalAmount, ScrollAmount verticalAmount) { }
            public void SetScrollPercent(double horizontalPercent, double verticalPercent) { }
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.Scroll ? this : base.GetPatternCore(patternInterface);
        }
    }

    private sealed class ProviderlessToggleButton : ToggleButton
    {
        protected override AutomationPeer? OnCreateAutomationPeer() => null;
    }

    private sealed class ProviderlessComboBoxItem : ComboBoxItem
    {
        protected override AutomationPeer? OnCreateAutomationPeer() => null;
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
