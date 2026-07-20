using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Windows.Input;
using XamlMcp.WinUI.Interaction;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Windows;
using Xunit;

namespace XamlMcp.WinUI.Tests.Interaction;

public sealed class WinUiInputServiceTests
{
    [Fact]
    public async Task Input_Should_Reject_The_Routed_Mechanism()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var harness = Create(window);

            var exception = Assert.Throws<InspectorRpcException>(() => harness.Service.Input(
                new InputRequest { Kind = "move", Mechanism = "routed", X = 1, Y = 1 },
                CancellationToken.None));

            Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
            Assert.Equal(0, harness.Native.SendCalls);
            harness.Registration.Dispose();
            return true;
        });
    }

    [Theory]
    [InlineData("key")]
    [InlineData("type")]
    public async Task Input_Should_Reject_An_Unfocusable_Explicit_Keyboard_Target(string kind)
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var target = new Border { Name = "unfocusableInputTarget", Width = 20, Height = 20 };
            root.Children.Add(target);
            root.UpdateLayout();
            var harness = Create(window);
            try
            {
                var targetRef = Snapshot(harness.Nodes, target);
                var request = new InputRequest
                {
                    Ref = targetRef,
                    Kind = kind,
                    Mechanism = "raw",
                    Key = kind == "key" ? "A" : null,
                    Text = kind == "type" ? "text" : null,
                };

                var exception = Assert.Throws<InspectorRpcException>(
                    () => harness.Service.Input(request, CancellationToken.None));

                Assert.Equal(InspectorErrorCode.CannotExecute, exception.Code);
                Assert.Equal(0, harness.Native.SendCalls);
            }
            finally
            {
                harness.Registration.Dispose();
                root.Children.Remove(target);
            }
            return true;
        });
    }

    [Fact]
    public async Task Input_Should_Send_Raw_Input_And_Attribute_The_Explicit_Target()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var target = new Button
            {
                Name = "rawInputTarget",
                Content = "target",
                Width = 80,
                Height = 30,
            };
            root.Children.Add(target);
            root.UpdateLayout();
            var harness = Create(window);
            try
            {
                var result = harness.Service.Input(new InputRequest
                {
                    Ref = Snapshot(harness.Nodes, target),
                    Kind = "move",
                    Mechanism = "raw",
                }, CancellationToken.None);

                Assert.Equal("raw", result.Mechanism);
                Assert.Equal("move", result.Kind);
                Assert.Equal(nameof(Button), result.TargetType);
                Assert.Equal("rawInputTarget", result.TargetName);
                Assert.Equal(1, harness.Native.SendCalls);
            }
            finally
            {
                harness.Registration.Dispose();
                root.Children.Remove(target);
            }
            return true;
        });
    }

    private static Harness Create(Window window)
    {
        var windows = new WinUiWindowRegistry(window.DispatcherQueue);
        var registration = windows.Register(window);
        var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = hwnd,
            PointRootValue = hwnd,
        };
        var sender = new WindowsInputSender(native);
        return new Harness(
            new WinUiInputService(nodes, windows, sender),
            nodes,
            native,
            registration);
    }

    private static NodeRef Snapshot(WinUiNodeRegistry nodes, DependencyObject node)
        => new(nodes.BeginSnapshot(), nodes.Record(node));

    private sealed record Harness(
        WinUiInputService Service,
        WinUiNodeRegistry Nodes,
        FakeWindowsInputNative Native,
        IDisposable Registration);

    private sealed class FakeWindowsInputNative : IWindowsInputNative
    {
        public nint ForegroundRootValue { get; set; }
        public nint PointRootValue { get; set; }
        public int SendCalls { get; private set; }

        public bool TryGetClientOrigin(nint window, out WindowsInputPoint point)
        {
            _ = window;
            point = default;
            return true;
        }

        public WindowsVirtualScreen GetVirtualScreen()
            => new(-100_000, -100_000, 200_000, 200_000);

        public nint ForegroundRoot() => ForegroundRootValue;

        public nint RootWindowFromPoint(int x, int y)
        {
            _ = x;
            _ = y;
            return PointRootValue;
        }

        public void TryAcquireForeground(nint window)
            => ForegroundRootValue = window;

        public int Send(IReadOnlyList<WindowsInputRecord> records)
        {
            SendCalls++;
            return records.Count;
        }
    }
}
