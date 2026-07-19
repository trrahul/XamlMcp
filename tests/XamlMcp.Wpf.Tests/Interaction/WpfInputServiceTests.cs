using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Interaction;
using XamlMcp.Wpf.Nodes;
using Xunit;

namespace XamlMcp.Wpf.Tests.Interaction;

public sealed class WpfInputServiceTests
{
    [Fact]
    public async Task Routed_Input_Should_Raise_Preview_Then_Bubble_For_Each_Delivery()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var target = new TextBox { Name = "target", Width = 80, Height = 20 };
            using var source = Host(target, 80, 20);
            target.Measure(new Size(80, 20));
            target.Arrange(new Rect(0, 0, 80, 20));
            target.UpdateLayout();
            var (service, targetRef) = CreateService(target, target);
            var events = new List<RoutedEvent>();
            target.AddHandler(Mouse.PreviewMouseDownEvent,
                new MouseButtonEventHandler((_, e) => events.Add(e.RoutedEvent)));
            target.AddHandler(Mouse.MouseDownEvent,
                new MouseButtonEventHandler((_, e) => events.Add(e.RoutedEvent)));
            target.AddHandler(Mouse.PreviewMouseUpEvent,
                new MouseButtonEventHandler((_, e) => events.Add(e.RoutedEvent)));
            target.AddHandler(Mouse.MouseUpEvent,
                new MouseButtonEventHandler((_, e) => events.Add(e.RoutedEvent)));
            target.AddHandler(Mouse.PreviewMouseMoveEvent,
                new MouseEventHandler((_, e) => events.Add(e.RoutedEvent)));
            target.AddHandler(Mouse.MouseMoveEvent,
                new MouseEventHandler((_, e) => events.Add(e.RoutedEvent)));
            target.AddHandler(Keyboard.PreviewKeyDownEvent,
                new KeyEventHandler((_, e) => events.Add(e.RoutedEvent)));
            target.AddHandler(Keyboard.KeyDownEvent,
                new KeyEventHandler((_, e) => events.Add(e.RoutedEvent)));
            target.AddHandler(Keyboard.PreviewKeyUpEvent,
                new KeyEventHandler((_, e) => events.Add(e.RoutedEvent)));
            target.AddHandler(Keyboard.KeyUpEvent,
                new KeyEventHandler((_, e) => events.Add(e.RoutedEvent)));
            target.AddHandler(TextCompositionManager.PreviewTextInputEvent,
                new TextCompositionEventHandler((_, e) => events.Add(e.RoutedEvent)), true);
            target.AddHandler(TextCompositionManager.TextInputEvent,
                new TextCompositionEventHandler((_, e) => events.Add(e.RoutedEvent)), true);

            service.Input(new InputRequest { Ref = targetRef, Kind = "click" });
            service.Input(new InputRequest { Ref = targetRef, Kind = "move" });
            service.Input(new InputRequest
            {
                Ref = targetRef,
                Kind = "key",
                Key = "A",
                Direction = "press",
            });
            service.Input(new InputRequest { Ref = targetRef, Kind = "type", Text = "abc" });

            Assert.Equal(
            [
                Mouse.MouseDownEvent, Mouse.MouseUpEvent,
                Mouse.PreviewMouseMoveEvent, Mouse.MouseMoveEvent,
                Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent,
                Keyboard.PreviewKeyUpEvent, Keyboard.KeyUpEvent,
                TextCompositionManager.PreviewTextInputEvent, TextCompositionManager.TextInputEvent,
            ], events);
            return 0;
        });
    }

    [Fact]
    public async Task Routed_Pointer_Input_Should_Accept_A_ContentElement_Hit()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var run = new Run("Run target") { Name = "runTarget" };
            var root = new TextBlock { Width = 80, Height = 20, Background = Brushes.Red };
            root.Inlines.Add(run);
            using var source = Host(root, 80, 20);
            root.Measure(new Size(80, 20));
            root.Arrange(new Rect(0, 0, 80, 20));
            root.UpdateLayout();
            var (service, _) = CreateService(root, root);
            var routed = false;
            run.AddHandler(Mouse.MouseDownEvent,
                new MouseButtonEventHandler((_, _) => routed = true));

            var result = service.Input(new InputRequest { X = 40, Y = 10, Kind = "click" });

            Assert.True(routed);
            Assert.Equal(nameof(Run), result.TargetType);
            return 0;
        });
    }

    [Fact]
    public async Task Ref_Pointer_Input_Should_Deliver_To_The_Requested_Control()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var content = new TextBlock();
            content.Inlines.Add(new Run("Inner content"));
            var button = new Button
            {
                Name = "requested",
                Width = 100,
                Height = 30,
                Content = content,
            };
            using var source = Host(button, 100, 30);
            button.Measure(new Size(100, 30));
            button.Arrange(new Rect(0, 0, 100, 30));
            button.UpdateLayout();
            var (service, buttonRef) = CreateService(button, button);
            object? sourceElement = null;
            button.AddHandler(Mouse.MouseDownEvent,
                new MouseButtonEventHandler((_, e) => sourceElement = e.Source),
                handledEventsToo: true);

            var result = service.Input(new InputRequest { Ref = buttonRef, Kind = "click" });

            Assert.Same(button, sourceElement);
            Assert.Equal("requested", result.TargetName);
            return 0;
        });
    }

    [Fact]
    public async Task Routed_Pointer_Input_Should_Hit_Test_And_Raise_The_Expected_Events()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var child = new Border { Name = "target", Width = 20, Height = 20, Background = System.Windows.Media.Brushes.Red };
            var root = new Grid { Width = 40, Height = 40, Children = { child } };
            using var source = Host(root, 40, 40);
            root.Measure(new Size(40, 40));
            root.Arrange(new Rect(0, 0, 40, 40));
            root.UpdateLayout();
            var (service, childRef) = CreateService(root, child);
            var events = new List<RoutedEvent>();
            var directlyOverBefore = Mouse.DirectlyOver;
            var captureBefore = Mouse.Captured;
            child.AddHandler(Mouse.MouseDownEvent, new MouseButtonEventHandler((_, e) => events.Add(e.RoutedEvent)));
            child.AddHandler(Mouse.MouseUpEvent, new MouseButtonEventHandler((_, e) => events.Add(e.RoutedEvent)));
            child.AddHandler(Mouse.MouseMoveEvent, new MouseEventHandler((_, e) => events.Add(e.RoutedEvent)));
            child.AddHandler(Mouse.MouseWheelEvent, new MouseWheelEventHandler((_, e) => events.Add(e.RoutedEvent)));

            var click = service.Input(new InputRequest { Ref = childRef, Kind = "click" });
            service.Input(new InputRequest { X = 10, Y = 10, Kind = "move" });
            service.Input(new InputRequest { Ref = childRef, Kind = "wheel", DeltaY = 120 });

            Assert.Equal("routed", click.Mechanism);
            Assert.Equal(nameof(Border), click.TargetType);
            Assert.Equal("target", click.TargetName);
            Assert.Equal([Mouse.MouseDownEvent, Mouse.MouseUpEvent, Mouse.MouseMoveEvent, Mouse.MouseWheelEvent], events);
            Assert.Same(directlyOverBefore, Mouse.DirectlyOver);
            Assert.Same(captureBefore, Mouse.Captured);
            return 0;
        });
    }

    [Fact]
    public async Task Routed_Key_And_Text_Should_Raise_Directly_Without_Changing_Focus_Or_Capture()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var target = new TextBox { Name = "editor", Width = 40, Height = 20 };
            using var source = Host(target, 40, 20);
            target.UpdateLayout();
            var (service, targetRef) = CreateService(target, target);
            var keys = new List<(RoutedEvent Event, Key Key)>();
            string? text = null;
            target.AddHandler(Keyboard.KeyDownEvent, new KeyEventHandler((_, e) => keys.Add((e.RoutedEvent, e.Key))));
            target.AddHandler(Keyboard.KeyUpEvent, new KeyEventHandler((_, e) => keys.Add((e.RoutedEvent, e.Key))));
            target.AddHandler(TextCompositionManager.TextInputEvent,
                new TextCompositionEventHandler((_, e) => text = e.Text), handledEventsToo: true);
            var focusBefore = Keyboard.FocusedElement;
            var captureBefore = Mouse.Captured;

            service.Input(new InputRequest { Ref = targetRef, Kind = "key", Key = "Enter", Direction = "press" });
            service.Input(new InputRequest { Ref = targetRef, Kind = "type", Text = "hé🙂" });

            Assert.Equal([(Keyboard.KeyDownEvent, Key.Enter), (Keyboard.KeyUpEvent, Key.Enter)], keys);
            Assert.Equal("hé🙂", text);
            Assert.Same(focusBefore, Keyboard.FocusedElement);
            Assert.Same(captureBefore, Mouse.Captured);
            return 0;
        });
    }

    [Fact]
    public async Task Validation_Should_Be_Typed_And_Raw_Should_Fail_Before_Request_Shape()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var root = new Border { Width = 10, Height = 10 };
            using var source = Host(root, 10, 10);
            root.UpdateLayout();
            var (service, nodeRef) = CreateService(root, root);

            AssertCode(InspectorErrorCode.UnsupportedCapability, () => service.Input(
                new InputRequest { Mechanism = "raw", Kind = "bad" }));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.Input(
                new InputRequest { Mechanism = "other", Kind = "click" }));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.Input(
                new InputRequest { Ref = nodeRef, Kind = "key", Key = "999" }));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.Input(
                new InputRequest { Ref = nodeRef, Kind = "key", Key = "Enter", Direction = "sideways" }));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.Input(
                new InputRequest { Ref = nodeRef, Kind = "key", Key = "Enter", Modifiers = "hyper" }));
            AssertCode(InspectorErrorCode.UnsupportedCapability, () => service.Input(
                new InputRequest { Ref = nodeRef, Kind = "click", Modifiers = "control" }));
            AssertCode(InspectorErrorCode.UnsupportedCapability, () => service.Input(
                new InputRequest { Ref = nodeRef, Kind = "click", ClickCount = 2 }));
            AssertCode(InspectorErrorCode.UnsupportedCapability, () => service.Input(
                new InputRequest { Ref = nodeRef, Kind = "wheel", DeltaX = 1 }));
            return 0;
        });
    }

    private static (WpfInputService Service, NodeRef Ref) CreateService(DependencyObject root, DependencyObject node)
    {
        var nodes = new WpfNodeRegistry();
        var snapshot = nodes.BeginSnapshot();
        var nodeRef = new NodeRef(snapshot, nodes.Record(node));
        return (new WpfInputService(nodes, new StaticRoots(root)), nodeRef);
    }

    private static HwndSource Host(Visual root, int width, int height)
        => new(new HwndSourceParameters("input-host") { Width = width, Height = height, WindowStyle = 0 })
        {
            RootVisual = root,
        };

    private static void AssertCode(InspectorErrorCode code, Action action)
        => Assert.Equal(code, Assert.Throws<InspectorRpcException>(action).Code);

    private sealed class StaticRoots(params DependencyObject[] roots) : IWpfRootsProvider
    {
        public IReadOnlyList<DependencyObject> GetRoots() => roots;
    }
}
