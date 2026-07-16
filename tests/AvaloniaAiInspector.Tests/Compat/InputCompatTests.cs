using Avalonia.Controls;
using Avalonia.Input;
using AvaloniaAiInspector.Agent.Compat;
using Xunit;

namespace AvaloniaAiInspector.Tests.Compat;

public class InputCompatTests
{
    [Fact]
    public void Every_Input_Member_Should_Resolve_On_This_Avalonia_Line()
    {
        var compat = AvaloniaCompat.Create();

        Assert.True(compat.GetInputRoot.IsResolved, compat.GetInputRoot.FailureReason);
        Assert.True(compat.CreatePointerEvent.IsResolved, compat.CreatePointerEvent.FailureReason);
        Assert.True(compat.CreateKeyEvent.IsResolved, compat.CreateKeyEvent.FailureReason);
        Assert.True(compat.CreateTextEvent.IsResolved, compat.CreateTextEvent.FailureReason);
        Assert.True(compat.SendRawInput.IsResolved, compat.SendRawInput.FailureReason);
        Assert.True(compat.Capabilities.RawInput);
    }

    [Fact]
    public async Task Input_Root_Should_Be_Available_For_A_Shown_Window()
    {
        var compat = AvaloniaCompat.Create();

        var hasRoot = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window();
            window.Show();
            var root = compat.GetInputRoot.Require()(window);
            window.Close();
            return root is not null;
        });

        Assert.True(hasRoot);
    }

    [Fact]
    public async Task Raw_Text_Event_Dispatched_Through_The_Shim_Should_Type_Into_A_Focused_TextBox()
    {
        var compat = AvaloniaCompat.Create();

        var text = await HeadlessFixture.Dispatch(() =>
        {
            var textBox = new TextBox();
            var window = new Window { Content = textBox };
            window.Show();
            textBox.Focus();

            var root = compat.GetInputRoot.Require()(window);
            var rawEvent = compat.CreateTextEvent.Require()(root, "hi", 0);
            compat.SendRawInput.Require()(window, rawEvent);

            var result = textBox.Text;
            window.Close();
            return result;
        });

        Assert.Equal("hi", text);
    }

    [Fact]
    public async Task Raw_Key_Event_Dispatched_Through_The_Shim_Should_Raise_KeyDown()
    {
        var compat = AvaloniaCompat.Create();

        var observedKey = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window();
            window.Show();
            Key? seen = null;
            window.KeyDown += (_, e) => seen = e.Key;

            var root = compat.GetInputRoot.Require()(window);
            var rawEvent = compat.CreateKeyEvent.Require()(
                root, RawKeyKind.KeyDown, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r", 0);
            compat.SendRawInput.Require()(window, rawEvent);

            window.Close();
            return seen;
        });

        Assert.Equal(Key.Enter, observedKey);
    }
}
