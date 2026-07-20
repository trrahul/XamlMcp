using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Windows.Input;
using Xunit;

namespace XamlMcp.WinUI.Tests.Interaction;

public sealed class WindowsInputPlannerTests
{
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

        Assert.Equal(
            [WindowsInputRecordKind.Move, WindowsInputRecordKind.RightDown, WindowsInputRecordKind.RightUp],
            click.Records.Select(record => record.Kind));
        Assert.Equal(25, click.ScreenX);
        Assert.Equal(40, click.ScreenY);
        Assert.Equal(
            [WindowsInputRecordKind.Move, WindowsInputRecordKind.HorizontalWheel,
                WindowsInputRecordKind.VerticalWheel],
            wheel.Records.Select(record => record.Kind));
        Assert.Equal(-120, wheel.Records[1].Data);
        Assert.Equal(-240, wheel.Records[2].Data);
    }

    [Fact]
    public void Plan_Should_Map_Modifiers_Key_Directions_And_Unicode_Text()
    {
        var key = WindowsInputPlanner.Plan(
            new InputRequest
            {
                Kind = "key",
                Mechanism = "raw",
                Key = "A",
                Direction = "press",
                Modifiers = "control,shift",
            },
            null,
            new WindowsVirtualScreen(0, 0, 1920, 1080));
        var typed = WindowsInputPlanner.Plan(
            new InputRequest { Kind = "type", Mechanism = "raw", Text = "A😀" },
            null,
            new WindowsVirtualScreen(0, 0, 1920, 1080));

        Assert.Equal(6, key.Records.Count);
        Assert.Equal(6, typed.Records.Count);
        Assert.All(typed.Records, record => Assert.True(record.Kind is
            WindowsInputRecordKind.UnicodeDown or WindowsInputRecordKind.UnicodeUp));
    }

    [Theory]
    [InlineData("routed", "click")]
    [InlineData("raw", "unknown")]
    public void Plan_Should_Reject_Unsupported_Mechanisms_And_Kinds(
        string mechanism,
        string kind)
    {
        var error = Assert.Throws<InspectorRpcException>(() => WindowsInputPlanner.Plan(
            new InputRequest { Kind = kind, Mechanism = mechanism },
            null,
            new WindowsVirtualScreen(0, 0, 1920, 1080)));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, error.Code);
    }

    [Fact]
    public void Plan_Should_Reject_Invalid_Targets_And_Coordinates()
    {
        var invalidButton = Assert.Throws<InspectorRpcException>(() => WindowsInputPlanner.Plan(
            new InputRequest { Kind = "click", Mechanism = "raw", Button = "back" },
            new WindowsInputTarget(0, 0, 10, 10),
            new WindowsVirtualScreen(0, 0, 1920, 1080)));
        var invalidPoint = Assert.Throws<InspectorRpcException>(() => WindowsInputPlanner.Plan(
            new InputRequest { Kind = "move", Mechanism = "raw", X = double.NaN, Y = 0 },
            null,
            new WindowsVirtualScreen(0, 0, 1920, 1080)));
        var outsideTarget = Assert.Throws<InspectorRpcException>(() => WindowsInputPlanner.Plan(
            new InputRequest { Kind = "move", Mechanism = "raw", X = 31, Y = 25 },
            new WindowsInputTarget(10, 20, 20, 10),
            new WindowsVirtualScreen(0, 0, 1920, 1080)));

        Assert.Equal(InspectorErrorCode.InvalidQuery, invalidButton.Code);
        Assert.Equal(InspectorErrorCode.InvalidQuery, invalidPoint.Code);
        Assert.Equal(InspectorErrorCode.InvalidQuery, outsideTarget.Code);
    }
}
