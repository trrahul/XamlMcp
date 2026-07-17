using Avalonia.Controls;
using Avalonia.Input;
using XamlMcp.Avalonia.Compat;
using Xunit;

namespace XamlMcp.Tests.Compat;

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
    public async Task Raw_Pointer_Press_Dispatched_Through_The_Shim_Should_Raise_PointerPressed()
    {
        var compat = AvaloniaCompat.Create();

        var pressed = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 200, Height = 100 };
            window.Show();
            // Pointer events hit-test the rendered scene; tick the headless render timer the
            // same way HeadlessWindowExtensions does before its own synthetic mouse events.
            // (A live app's render loop ticks continuously - this is purely test plumbing.)
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            global::Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var seen = false;
            window.PointerPressed += (_, _) => seen = true;

            var root = compat.GetInputRoot.Require()(window);
            var down = compat.CreatePointerEvent.Require()(
                root, RawPointerKind.LeftButtonDown, new global::Avalonia.Point(10, 10), RawInputModifiers.None, 0);
            compat.SendRawInput.Require()(window, down);
            var up = compat.CreatePointerEvent.Require()(
                root, RawPointerKind.LeftButtonUp, new global::Avalonia.Point(10, 10), RawInputModifiers.None, 0);
            compat.SendRawInput.Require()(window, up);

            window.Close();
            return seen;
        });

        Assert.True(pressed);
    }

    [Fact]
    public async Task Sending_Raw_Input_To_A_Closed_Window_Should_Throw_Instead_Of_Dropping_The_Event()
    {
        var compat = AvaloniaCompat.Create();

        var thrown = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window();
            window.Show();
            var root = compat.GetInputRoot.Require()(window);
            var rawEvent = compat.CreateTextEvent.Require()(root, "late", 0);
            window.Close();

            try
            {
                compat.SendRawInput.Require()(window, rawEvent);
                return false;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        });

        Assert.True(thrown);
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
