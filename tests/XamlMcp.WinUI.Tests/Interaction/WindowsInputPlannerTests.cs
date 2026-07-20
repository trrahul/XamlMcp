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
    [InlineData("pageUp")]
    [InlineData("pageDown")]
    [InlineData("end")]
    [InlineData("home")]
    [InlineData("left")]
    [InlineData("up")]
    [InlineData("right")]
    [InlineData("down")]
    [InlineData("insert")]
    [InlineData("delete")]
    [InlineData("meta")]
    public void Plan_Should_Mark_Enhanced_Keys_Extended(string key)
    {
        var plan = WindowsInputPlanner.Plan(
            new InputRequest { Kind = "key", Mechanism = "raw", Key = key },
            null,
            new WindowsVirtualScreen(0, 0, 1920, 1080));

        Assert.All(plan.Records, record => Assert.True(record.Extended));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("F12")]
    [InlineData("control")]
    [InlineData("shift")]
    [InlineData("alt")]
    public void Plan_Should_Keep_Ordinary_Keys_Non_Extended(string key)
    {
        var plan = WindowsInputPlanner.Plan(
            new InputRequest { Kind = "key", Mechanism = "raw", Key = key },
            null,
            new WindowsVirtualScreen(0, 0, 1920, 1080));

        Assert.All(plan.Records, record => Assert.False(record.Extended));
    }

    [Fact]
    public void Plan_Should_Apply_Extended_Metadata_To_Meta_Modifiers_Only()
    {
        var plan = WindowsInputPlanner.Plan(
            new InputRequest
            {
                Kind = "key",
                Mechanism = "raw",
                Key = "A",
                Modifiers = "meta",
            },
            null,
            new WindowsVirtualScreen(0, 0, 1920, 1080));

        Assert.Equal(
            [
                new WindowsInputRecord(
                    WindowsInputRecordKind.KeyDown, 0x5B, Extended: true),
                new WindowsInputRecord(WindowsInputRecordKind.KeyDown, 0x41),
                new WindowsInputRecord(WindowsInputRecordKind.KeyUp, 0x41),
                new WindowsInputRecord(
                    WindowsInputRecordKind.KeyUp, 0x5B, Extended: true),
            ],
            plan.Records);
    }

    [Fact]
    public void Plan_Should_Emit_Supplementary_Text_In_Paired_Down_Then_Up_Order()
    {
        var plan = WindowsInputPlanner.Plan(
            new InputRequest { Kind = "type", Mechanism = "raw", Text = "😀" },
            null,
            new WindowsVirtualScreen(0, 0, 1920, 1080));

        Assert.Equal(
            [
                new WindowsInputRecord(WindowsInputRecordKind.UnicodeDown, 0xD83D),
                new WindowsInputRecord(WindowsInputRecordKind.UnicodeDown, 0xDE00),
                new WindowsInputRecord(WindowsInputRecordKind.UnicodeUp, 0xD83D),
                new WindowsInputRecord(WindowsInputRecordKind.UnicodeUp, 0xDE00),
            ],
            plan.Records);
        Assert.All(plan.Records, record => Assert.False(record.Extended));
    }

    [Theory]
    [InlineData(0xD83D)]
    [InlineData(0xDE00)]
    public void Plan_Should_Reject_Unpaired_Surrogates(int codeUnit)
    {
        var text = new string((char)codeUnit, 1);
        var error = Assert.Throws<InspectorRpcException>(() => WindowsInputPlanner.Plan(
            new InputRequest { Kind = "type", Mechanism = "raw", Text = text },
            null,
            new WindowsVirtualScreen(0, 0, 1920, 1080)));

        Assert.Equal(InspectorErrorCode.InvalidQuery, error.Code);
    }

    [Fact]
    public void KeyboardFlags_Should_Combine_Extended_And_KeyUp_But_Not_Unicode()
    {
        Assert.Equal(0x0001u, WindowsInputNative.KeyboardFlags(
            new WindowsInputRecord(WindowsInputRecordKind.KeyDown, 0x25, Extended: true)));
        Assert.Equal(0x0003u, WindowsInputNative.KeyboardFlags(
            new WindowsInputRecord(WindowsInputRecordKind.KeyUp, 0x25, Extended: true)));
        Assert.Equal(0x0004u, WindowsInputNative.KeyboardFlags(
            new WindowsInputRecord(WindowsInputRecordKind.UnicodeDown, 0xD83D, Extended: true)));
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
        AssertInvalid(
            new InputRequest { Kind = "click", Mechanism = "raw", Button = "back" },
            new WindowsInputTarget(0, 0, 10, 10));
        var unsupportedKey = Assert.Throws<InspectorRpcException>(() => WindowsInputPlanner.Plan(
            new InputRequest { Kind = "key", Mechanism = "raw", Key = "not-a-key" },
            null,
            new WindowsVirtualScreen(0, 0, 1920, 1080)));
        Assert.Equal(InspectorErrorCode.UnsupportedCapability, unsupportedKey.Code);
        AssertInvalid(new InputRequest
            { Kind = "move", Mechanism = "raw", X = double.NaN, Y = 0 });
        AssertInvalid(new InputRequest { Kind = "click", Mechanism = "raw" });
        AssertInvalid(
            new InputRequest { Kind = "click", Mechanism = "raw" },
            new WindowsInputTarget(0, 0, 0, 10));
        AssertInvalid(
            new InputRequest { Kind = "move", Mechanism = "raw", X = 31, Y = 25 },
            new WindowsInputTarget(10, 20, 20, 10));
        AssertInvalid(
            new InputRequest { Kind = "move", Mechanism = "raw", X = 15, Y = 31 },
            new WindowsInputTarget(10, 20, 20, 10));
    }

    private static void AssertInvalid(InputRequest request, WindowsInputTarget? target = null)
    {
        var error = Assert.Throws<InspectorRpcException>(() => WindowsInputPlanner.Plan(
            request,
            target,
            new WindowsVirtualScreen(0, 0, 1920, 1080)));
        Assert.Equal(InspectorErrorCode.InvalidQuery, error.Code);
    }
}
