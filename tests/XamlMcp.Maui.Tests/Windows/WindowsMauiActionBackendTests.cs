using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using XamlMcp.Maui.Platforms.Windows;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Tests;
using Xunit;
using IValueProvider = Microsoft.UI.Xaml.Automation.Provider.IValueProvider;

namespace XamlMcp.Maui.Tests.Windows;

public sealed class WindowsMauiActionBackendTests
{
    [Fact]
    public async Task Actions_Should_Discover_And_Apply_Control_Postconditions()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var toggle = new ToggleButton { Width = 60, Height = 30 };
            var text = new ValueElement { Width = 100, Height = 30 };
            var slider = new RangeElement { Width = 100, Height = 30 };
            root.Children.Add(toggle);
            root.Children.Add(text);
            root.Children.Add(slider);
            try
            {
                root.UpdateLayout();
                var backend = new WindowsMauiActionBackend();
                using var toggleLease = WindowsMauiTestObjects.Lease(toggle, window).Lease;
                using var textLease = WindowsMauiTestObjects.Lease(text, window).Lease;
                using var sliderLease = WindowsMauiTestObjects.Lease(slider, window).Lease;
                Assert.Contains("toggle", backend.GetPatterns(toggleLease));
                Assert.Contains("value", backend.GetPatterns(textLease));
                Assert.Contains("rangeValue", backend.GetPatterns(sliderLease));

                await backend.InvokeAsync(toggleLease,
                    new ActionRequest { Pattern = "toggle" }, default);
                await backend.InvokeAsync(textLease,
                    new ActionRequest { Pattern = "value", Args = String("hello") }, default);
                await backend.InvokeAsync(sliderLease,
                    new ActionRequest { Pattern = "rangeValue", Args = String("7.5") }, default);

                Assert.True(toggle.IsChecked);
                Assert.Equal("hello", text.Text);
                Assert.Equal(7.5, slider.Value, 6);
            }
            finally
            {
                root.Children.Remove(toggle);
                root.Children.Remove(text);
                root.Children.Remove(slider);
            }
            return true;
        });
    }

    [Fact]
    public async Task Actions_Should_Reject_Disabled_ReadOnly_OutOfRange_Unknown_And_Stale_Targets()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var text = new ValueElement { IsReadOnly = true, Width = 100 };
            var slider = new RangeElement { Maximum = 1, Width = 100 };
            root.Children.Add(text);
            root.Children.Add(slider);
            try
            {
                root.UpdateLayout();
                var backend = new WindowsMauiActionBackend();
                var textObjects = WindowsMauiTestObjects.Lease(text, window);
                using var textLease = textObjects.Lease;
                using var sliderLease = WindowsMauiTestObjects.Lease(slider, window).Lease;
                await AssertCode(InspectorErrorCode.CannotExecute, () => backend.InvokeAsync(
                    textLease, new ActionRequest { Pattern = "value", Args = String("x") }, default));
                await AssertCode(InspectorErrorCode.InvalidQuery, () => backend.InvokeAsync(
                    sliderLease, new ActionRequest { Pattern = "rangeValue", Args = String("2") }, default));
                await AssertCode(InspectorErrorCode.InvalidQuery, () => backend.InvokeAsync(
                    sliderLease, new ActionRequest { Pattern = "made-up" }, default));
                textObjects.Handler.DisconnectHandler();
                await AssertCode(InspectorErrorCode.UnsupportedCapability, () => backend.InvokeAsync(
                    textLease, new ActionRequest { Pattern = "value", Args = String("x") }, default));
            }
            finally
            {
                root.Children.Remove(text);
                root.Children.Remove(slider);
            }
            return true;
        });
    }

    [Fact]
    public async Task Provider_Actions_Should_Invoke_Expand_Select_And_Scroll_With_Postconditions()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var invoke = new InvokeElement();
            var expand = new ExpandElement();
            var selection = new SelectionElement();
            var scroll = new ScrollElement();
            root.Children.Add(invoke);
            root.Children.Add(expand);
            root.Children.Add(selection);
            root.Children.Add(scroll);
            try
            {
                root.UpdateLayout();
                var backend = new WindowsMauiActionBackend();
                using var invokeLease = WindowsMauiTestObjects.Lease(invoke, window).Lease;
                using var expandLease = WindowsMauiTestObjects.Lease(expand, window).Lease;
                using var selectionLease = WindowsMauiTestObjects.Lease(selection, window).Lease;
                using var scrollLease = WindowsMauiTestObjects.Lease(scroll, window).Lease;

                await backend.InvokeAsync(invokeLease, new ActionRequest { Pattern = "invoke" }, default);
                await backend.InvokeAsync(expandLease, new ActionRequest { Pattern = "expand" }, default);
                await backend.InvokeAsync(expandLease, new ActionRequest { Pattern = "collapse" }, default);
                await backend.InvokeAsync(selectionLease,
                    new ActionRequest { Pattern = "addToSelection" }, default);
                await backend.InvokeAsync(selectionLease,
                    new ActionRequest { Pattern = "removeFromSelection" }, default);
                await backend.InvokeAsync(scrollLease, new ActionRequest
                {
                    Pattern = "scroll",
                    ScrollHorizontal = 25,
                    ScrollVertical = 75,
                }, default);

                Assert.True(invoke.Invoked);
                Assert.False(expand.Expanded);
                Assert.False(selection.Selected);
                Assert.Equal(25, scroll.Horizontal, 6);
                Assert.Equal(75, scroll.Vertical, 6);
            }
            finally
            {
                root.Children.Remove(invoke);
                root.Children.Remove(expand);
                root.Children.Remove(selection);
                root.Children.Remove(scroll);
            }
            return true;
        });
    }

    [Fact]
    public async Task Actions_Should_Not_Advertise_AddToSelection_For_Unparented_SelectorItem()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var item = new ListBoxItem();
            root.Children.Add(item);
            var backend = new WindowsMauiActionBackend();
            try
            {
                using var lease = WindowsMauiTestObjects.Lease(item, window).Lease;
                Assert.DoesNotContain("addToSelection", backend.GetPatterns(lease));
            }
            finally
            {
                root.Children.Remove(item);
            }
            return true;
        });
    }

    private static ValueDto String(string value)
        => new(ValueKind.String, value, null, null, false);
    private static async Task AssertCode(InspectorErrorCode code, Func<Task> action)
        => Assert.Equal(code, (await Assert.ThrowsAsync<InspectorRpcException>(action)).Code);

    private sealed class ValueElement : FrameworkElement
    {
        public string Text { get; set; } = string.Empty;
        public bool IsReadOnly { get; init; }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(ValueElement owner)
            : FrameworkElementAutomationPeer(owner), IValueProvider
        {
            public bool IsReadOnly => owner.IsReadOnly;
            public string Value => owner.Text;
            public void SetValue(string value)
            {
                if (IsReadOnly) { throw new InvalidOperationException("read-only"); }
                owner.Text = value;
            }
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.Value ? this : base.GetPatternCore(patternInterface);
        }
    }

    private sealed class RangeElement : FrameworkElement
    {
        public double Value { get; set; }
        public double Maximum { get; init; } = 10;
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(RangeElement owner)
            : FrameworkElementAutomationPeer(owner), IRangeValueProvider
        {
            public bool IsReadOnly => false;
            public double LargeChange => 1;
            public double SmallChange => 0.1;
            public double Maximum => owner.Maximum;
            public double Minimum => 0;
            public double Value => owner.Value;
            public void SetValue(double value) => owner.Value = value;
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.RangeValue ? this : base.GetPatternCore(patternInterface);
        }
    }

    private sealed class InvokeElement : FrameworkElement
    {
        public bool Invoked { get; set; }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        private sealed class Peer(InvokeElement owner)
            : FrameworkElementAutomationPeer(owner), IInvokeProvider
        {
            public void Invoke() => owner.Invoked = true;
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.Invoke ? this : base.GetPatternCore(patternInterface);
        }
    }

    private sealed class ExpandElement : FrameworkElement
    {
        public bool Expanded { get; set; }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        private sealed class Peer(ExpandElement owner)
            : FrameworkElementAutomationPeer(owner), IExpandCollapseProvider
        {
            public ExpandCollapseState ExpandCollapseState
                => owner.Expanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
            public void Expand() => owner.Expanded = true;
            public void Collapse() => owner.Expanded = false;
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.ExpandCollapse ? this : base.GetPatternCore(patternInterface);
        }
    }

    private sealed class SelectionElement : FrameworkElement
    {
        public bool Selected { get; set; }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        private sealed class Peer(SelectionElement owner)
            : FrameworkElementAutomationPeer(owner), ISelectionItemProvider
        {
            public bool IsSelected => owner.Selected;
            public IRawElementProviderSimple? SelectionContainer => null;
            public void AddToSelection() => owner.Selected = true;
            public void RemoveFromSelection() => owner.Selected = false;
            public void Select() => owner.Selected = true;
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.SelectionItem ? this : base.GetPatternCore(patternInterface);
        }
    }

    private sealed class ScrollElement : FrameworkElement
    {
        public double Horizontal { get; set; }
        public double Vertical { get; set; }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        private sealed class Peer(ScrollElement owner)
            : FrameworkElementAutomationPeer(owner), IScrollProvider
        {
            public bool HorizontallyScrollable => true;
            public double HorizontalScrollPercent => owner.Horizontal;
            public double HorizontalViewSize => 10;
            public bool VerticallyScrollable => true;
            public double VerticalScrollPercent => owner.Vertical;
            public double VerticalViewSize => 10;
            public void Scroll(ScrollAmount horizontalAmount, ScrollAmount verticalAmount) { }
            public void SetScrollPercent(double horizontalPercent, double verticalPercent)
            {
                if (horizontalPercent >= 0) { owner.Horizontal = horizontalPercent; }
                if (verticalPercent >= 0) { owner.Vertical = verticalPercent; }
            }
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.Scroll ? this : base.GetPatternCore(patternInterface);
        }
    }
}
