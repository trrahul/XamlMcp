using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using XamlMcp.Maui.Platforms.Windows;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Windows.Input;
using Xunit;
using WinUIButton = Microsoft.UI.Xaml.Controls.Button;

namespace XamlMcp.Maui.Tests.Windows;

public sealed class WindowsMauiInputBackendTests
{
    [Theory]
    [InlineData("key")]
    [InlineData("type")]
    public async Task EnsureKeyboardTarget_Should_Focus_The_Exact_Supplied_Control(string kind)
    {
        await XamlMcp.WinUI.Tests.WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var first = new WinUIButton { Width = 100, Height = 30 };
            var target = new WinUIButton { Width = 100, Height = 30 };
            root.Children.Add(first);
            root.Children.Add(target);
            try
            {
                root.UpdateLayout();
                Assert.True(first.Focus(FocusState.Programmatic));
                var request = kind == "key"
                    ? new InputRequest { Kind = kind, Mechanism = "raw", Key = "A" }
                    : new InputRequest { Kind = kind, Mechanism = "raw", Text = "a" };

                WindowsMauiInputBackend.EnsureKeyboardTarget(target, request);

                Assert.Same(target, FocusManager.GetFocusedElement(root.XamlRoot));
            }
            finally
            {
                root.Children.Remove(first);
                root.Children.Remove(target);
            }
            return true;
        });
    }

    [Theory]
    [InlineData("key")]
    [InlineData("type")]
    public async Task EnsureKeyboardTarget_Should_Reject_An_Explicit_Target_That_Is_Not_A_Control(
        string kind)
    {
        var request = new InputRequest
        {
            Kind = kind,
            Mechanism = "raw",
            Key = kind == "key" ? "A" : null,
            Text = kind == "type" ? "text" : null,
        };

        await XamlMcp.WinUI.Tests.WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Microsoft.UI.Xaml.Controls.Grid>(window.Content);
            var target = new Microsoft.UI.Xaml.Controls.Border();
            root.Children.Add(target);
            root.UpdateLayout();
            try
            {
                var error = Assert.Throws<InspectorRpcException>(() =>
                    WindowsMauiInputBackend.EnsureKeyboardTarget(target, request));
                Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
            }
            finally
            {
                root.Children.Remove(target);
            }
            return true;
        });
    }

    [Fact]
    public void Plan_Should_Create_Complete_Mouse_And_Wheel_Sequences()
    {
        var click = WindowsInputPlanner.Plan(
            new InputRequest { Kind = "click", Mechanism = "raw", Button = "right" },
            new WindowsInputTarget(10, 20, 30, 40),
            new WindowsVirtualScreen(0, 0, 1920, 1080));
        var wheel = WindowsInputPlanner.Plan(
            new InputRequest { Kind = "wheel", Mechanism = "raw", DeltaX = 1, DeltaY = -2 },
            new WindowsInputTarget(10, 20, 30, 40),
            new WindowsVirtualScreen(0, 0, 1920, 1080));

        Assert.Equal([WindowsInputRecordKind.Move, WindowsInputRecordKind.RightDown,
            WindowsInputRecordKind.RightUp], click.Records.Select(record => record.Kind));
        Assert.Equal(25, click.ScreenX);
        Assert.Equal(40, click.ScreenY);
        Assert.Equal([WindowsInputRecordKind.Move, WindowsInputRecordKind.HorizontalWheel,
            WindowsInputRecordKind.VerticalWheel], wheel.Records.Select(record => record.Kind));
        Assert.Equal(-120, wheel.Records[1].Data);
        Assert.Equal(-240, wheel.Records[2].Data);
    }

    [Fact]
    public void Plan_Should_Map_Modifiers_Key_Directions_And_Unicode_Text()
    {
        var key = WindowsInputPlanner.Plan(
            new InputRequest
            {
                Kind = "key", Mechanism = "raw", Key = "A", Direction = "press",
                Modifiers = "control,shift",
            }, null, new WindowsVirtualScreen(0, 0, 1920, 1080));
        var text = WindowsInputPlanner.Plan(
            new InputRequest { Kind = "type", Mechanism = "raw", Text = "A😀" },
            null, new WindowsVirtualScreen(0, 0, 1920, 1080));

        Assert.Equal(6, key.Records.Count);
        Assert.Equal(6, text.Records.Count); // three UTF-16 code-unit down/up records
        Assert.All(text.Records, record => Assert.True(record.Kind is
            WindowsInputRecordKind.UnicodeDown or WindowsInputRecordKind.UnicodeUp));
    }

    [Theory]
    [InlineData("routed", "click")]
    [InlineData("raw", "unknown")]
    public void Plan_Should_Reject_Unsupported_Mechanisms_And_Kinds(string mechanism, string kind)
    {
        var error = Assert.Throws<InspectorRpcException>(() => WindowsInputPlanner.Plan(
            new InputRequest { Kind = kind, Mechanism = mechanism },
            null,
            new WindowsVirtualScreen(0, 0, 1920, 1080)));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, error.Code);
    }

    [Fact]
    public void Plan_Should_Reject_Invalid_Targets_Buttons_Keys_And_Coordinates()
    {
        AssertInvalid(new InputRequest { Kind = "click", Mechanism = "raw", Button = "back" },
            new WindowsInputTarget(0, 0, 10, 10));
        var unsupportedKey = Assert.Throws<InspectorRpcException>(() => WindowsInputPlanner.Plan(
            new InputRequest { Kind = "key", Mechanism = "raw", Key = "not-a-key" },
            null, new WindowsVirtualScreen(0, 0, 1920, 1080)));
        Assert.Equal(InspectorErrorCode.UnsupportedCapability, unsupportedKey.Code);
        AssertInvalid(new InputRequest { Kind = "move", Mechanism = "raw", X = double.NaN, Y = 0 });
        AssertInvalid(new InputRequest { Kind = "click", Mechanism = "raw" },
            new WindowsInputTarget(0, 0, 0, 10));
        AssertInvalid(new InputRequest { Kind = "move", Mechanism = "raw", X = 31, Y = 25 },
            new WindowsInputTarget(10, 20, 20, 10));
        AssertInvalid(new InputRequest { Kind = "move", Mechanism = "raw", X = 15, Y = 31 },
            new WindowsInputTarget(10, 20, 20, 10));
    }

    private static void AssertInvalid(InputRequest request, WindowsInputTarget? target = null)
    {
        var error = Assert.Throws<InspectorRpcException>(() => WindowsInputPlanner.Plan(
            request, target, new WindowsVirtualScreen(0, 0, 1920, 1080)));
        Assert.Equal(InspectorErrorCode.InvalidQuery, error.Code);
    }
}
