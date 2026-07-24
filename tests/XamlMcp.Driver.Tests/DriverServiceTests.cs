using XamlMcp.Driver;
using XamlMcp.Driver.Contracts;
using Xunit;

namespace XamlMcp.Driver.Tests;

public class DriverServiceTests
{
    private static readonly DriverOptions Options = new(
        [@"C:\Users\user"],
        DefaultWait: TimeSpan.FromMilliseconds(200),
        MaxWait: TimeSpan.FromMilliseconds(400),
        PollInterval: TimeSpan.FromMilliseconds(10),
        CloseSettleDelay: TimeSpan.FromMilliseconds(10));

    private static TopLevelWindow App(nint hwnd) => new(hwnd, "Avalonia-x", true, 0);
    private static TopLevelWindow Dialog(nint hwnd, nint owner) => new(hwnd, "#32770", true, owner);

    private static (DriverService Service, FakeWindowEnumerator Win, FakeUiaSurface Uia, FakePreflight Pre, FakeProcessMonitor Mon)
        Build(string? preflight = null)
    {
        var win = new FakeWindowEnumerator();
        var uia = new FakeUiaSurface();
        var pre = new FakePreflight(preflight);
        var mon = new FakeProcessMonitor();
        // No-op delay: tests never need to wait out the poll interval or close-settle delay.
        var service = new DriverService(win, uia, pre, mon, Options, delay: static _ => { });
        return (service, win, uia, pre, mon);
    }

    [Fact]
    public void DialogWait_Before_Attach_Should_Report_Stale()
    {
        var (service, _, _, _, _) = Build();
        var ex = Assert.Throws<DriverException>(() => service.DialogWait(null, CancellationToken.None));
        Assert.Equal("stale-dialog", ex.Slug);
    }

    [Fact]
    public void A_Failing_Preflight_Should_Short_Circuit_Before_Enumeration()
    {
        var (service, win, _, _, _) = Build(preflight: "different-session");
        service.OnAttached(1234, DateTime.UtcNow);
        var ex = Assert.Throws<DriverException>(() => service.DialogWait(null, CancellationToken.None));
        Assert.Equal("different-session", ex.Slug);
        Assert.Equal(0, win.EnumerateCalls);
    }

    [Fact]
    public void DialogWait_With_No_Dialog_Should_Time_Out_As_No_Dialog()
    {
        var (service, win, _, _, _) = Build();
        service.OnAttached(1234, DateTime.UtcNow);
        win.Windows.Add(App(100));
        service.NoteBaseline();

        var ex = Assert.Throws<DriverException>(() => service.DialogWait(50, CancellationToken.None));
        Assert.Equal("no-dialog", ex.Slug);
    }

    [Fact]
    public void An_Act_With_A_Stale_Generation_Ref_Should_Report_Stale()
    {
        var (service, win, uia, _, _) = Build();
        service.OnAttached(1234, DateTime.UtcNow);
        win.Windows.Add(App(100));
        win.Alive.Add(200);
        var dialog = Dialog(200, 100);
        win.Windows.Add(dialog);
        uia.Nodes[200] = new FakeUiaNode { ControlType = "Window" };
        service.NoteBaseline();
        win.Windows.Remove(dialog);
        win.Windows.Add(dialog); // present again so a fresh baseline delta is not required for matching

        // Detach bumps the generation; the ref minted under the old generation must go stale.
        var reference = "d1-200";
        service.OnDetached();
        var ex = Assert.Throws<DriverException>(
            () => service.DialogAct(reference, "cancel", null, null));
        Assert.Equal("stale-dialog", ex.Slug);
    }

    [Fact]
    public void An_Act_After_The_Window_Died_Should_Report_Stale()
    {
        var (service, win, _, _, _) = Build();
        service.OnAttached(1234, DateTime.UtcNow);
        // hwnd 200 was never added to Alive, so IsWindowAlive is false.
        var ex = Assert.Throws<DriverException>(
            () => service.DialogAct("d1-200", "cancel", null, null));
        Assert.Equal("stale-dialog", ex.Slug);
    }

    [Fact]
    public void An_Act_After_The_Process_Exited_Should_Report_Stale()
    {
        var (service, win, _, _, mon) = Build();
        service.OnAttached(1234, DateTime.UtcNow);
        win.Alive.Add(200);
        mon.Alive = false;
        var ex = Assert.Throws<DriverException>(
            () => service.DialogAct("d1-200", "cancel", null, null));
        Assert.Equal("stale-dialog", ex.Slug);
    }

    // A failed process open must leave the driver detached, not
    // half-attached with every later act failing confusingly.
    [Fact]
    public void An_Attach_Whose_Process_Open_Fails_Should_Leave_The_Driver_Detached()
    {
        var (service, _, _, _, mon) = Build();
        mon.OpenResult = false;

        service.OnAttached(1234, DateTime.UtcNow);

        var ex = Assert.Throws<DriverException>(() => service.DialogWait(null, CancellationToken.None));
        Assert.Equal("stale-dialog", ex.Slug);
        Assert.Equal("no app is attached", ex.Message);
    }

    // Pattern-unsupported window mutations must surface as typed
    // driver errors, never as raw InvalidOperationException across the MCP boundary.
    [Fact]
    public void A_Window_Act_On_An_Unsupported_Pattern_Should_Report_A_Typed_Error()
    {
        var (service, win, uia, _, _) = Build();
        service.OnAttached(1234, DateTime.UtcNow);
        win.Alive.Add(300);
        uia.Nodes[300] = new FakeUiaNode { ControlType = "Window", ThrowOnWindowOps = true };

        var ex = Assert.Throws<DriverException>(
            () => service.WindowAct("d1-300", "move", 10, 10, null, null, confirm: false));
        Assert.Equal("unsupported-dialog", ex.Slug);
    }

    // The driver must serialize on the project wire profile - enums as
    // camelCase strings, not bare numbers.
    [Fact]
    public void DialogWait_Should_Serialize_The_Dialog_Kind_As_A_String()
    {
        var (service, win, uia, _, _) = Build();
        service.OnAttached(1234, DateTime.UtcNow);
        win.Windows.Add(App(100));
        service.NoteBaseline();

        var node = new FakeUiaNode { ControlType = "Window" };
        node.ChildNodes.Add(new FakeUiaNode { ControlType = "Button", AutomationId = "1" });
        uia.Nodes[200] = node;
        win.Windows.Add(Dialog(200, 100));

        var json = service.DialogWait(50, CancellationToken.None);

        Assert.Contains("\"messageBox\"", json);
    }

    [Fact]
    public void Dispose_Should_Release_The_Uia_Surface()
    {
        var (service, _, uia, _, _) = Build();

        service.Dispose();

        Assert.Equal(1, uia.DisposeCalls);
    }

    // An HWND recycled by another process must not be actionable,
    // even while the attached app itself is alive.
    [Fact]
    public void An_Act_On_A_Window_Recycled_By_Another_Process_Should_Report_Stale()
    {
        var (service, win, uia, _, _) = Build();
        service.OnAttached(1234, DateTime.UtcNow);
        win.Alive.Add(300);
        win.WindowPids[300] = 9999; // alive handle, foreign owner
        uia.Nodes[300] = new FakeUiaNode { ControlType = "Window" };

        var ex = Assert.Throws<DriverException>(
            () => service.WindowAct("d1-300", "close", null, null, null, null, confirm: true));
        Assert.Equal("stale-dialog", ex.Slug);
        Assert.Equal(0, ((FakeUiaNode)uia.Nodes[300]).CloseCount);
    }

    private (DriverService Service, FakeWindowEnumerator Win, FakeUiaNode Node) BuildWithWindow()
    {
        var (service, win, uia, _, _) = Build();
        service.OnAttached(1234, DateTime.UtcNow);
        win.Alive.Add(300);
        var node = new FakeUiaNode { ControlType = "Window" };
        uia.Nodes[300] = node;
        return (service, win, node);
    }

    [Fact]
    public void A_Window_Act_Activate_Should_Focus_The_Window()
    {
        var (service, _, node) = BuildWithWindow();

        var json = service.WindowAct("d1-300", "activate", null, null, null, null, confirm: false);

        Assert.Equal(1, node.FocusCount);
        Assert.Contains("\"ok\"", json);
    }

    // Design §window-act: move/resize validate against the work area - a window must not be
    // parked wholly off-screen or sized beyond the desktop.
    [Fact]
    public void A_Window_Act_Move_Should_Clamp_Into_The_Work_Area()
    {
        var (service, win, node) = BuildWithWindow();
        win.WorkArea = (0, 0, 1920, 1080);

        service.WindowAct("d1-300", "move", -5000, -5000, null, null, confirm: false);
        service.WindowAct("d1-300", "move", 99999, 99999, null, null, confirm: false);

        Assert.Equal((0, 0), node.Moves[0]);
        Assert.Equal((1920 - 100, 1080 - 100), node.Moves[1]);
    }

    [Fact]
    public void A_Window_Act_Resize_Should_Clamp_To_The_Work_Area_Size()
    {
        var (service, win, node) = BuildWithWindow();
        win.WorkArea = (0, 0, 1920, 1080);

        service.WindowAct("d1-300", "resize", null, null, 99999, 99999, confirm: false);

        Assert.Equal((1920, 1080), Assert.Single(node.Resizes));
    }

    [Fact]
    public void A_Window_Act_Close_Without_Confirm_Should_Report_Confirmation_Required()
    {
        var (service, _, node) = BuildWithWindow();

        var ex = Assert.Throws<DriverException>(
            () => service.WindowAct("d1-300", "close", null, null, null, null, confirm: false));

        Assert.Equal("confirmation-required", ex.Slug);
        Assert.Equal(0, node.CloseCount);
    }

    [Fact]
    public void A_Confirmed_Close_That_Destroys_The_Window_Should_Report_Closed()
    {
        var (service, win, node) = BuildWithWindow();
        win.Windows.Add(App(100));
        node.OnClose = () => win.Alive.Remove(300); // the close destroys the window

        var json = service.WindowAct("d1-300", "close", null, null, null, null, confirm: true);

        Assert.Equal(1, node.CloseCount);
        Assert.Contains("\"closed\"", json);
    }

    [Fact]
    public void A_Confirmed_Close_That_Exits_The_Process_Should_Report_Target_Exited()
    {
        var (service, win, uia, _, mon) = Build();
        service.OnAttached(1234, DateTime.UtcNow);
        win.Alive.Add(300);
        var node = new FakeUiaNode { ControlType = "Window" };
        node.OnClose = () => mon.Alive = false; // the close takes the whole app down
        uia.Nodes[300] = node;

        var json = service.WindowAct("d1-300", "close", null, null, null, null, confirm: true);

        Assert.Contains("target-exited", json);
    }

    // finding 12: CloseWindow must enumerate using the pid captured when the ref was resolved,
    // not the live _pid field, which a concurrent attach/detach can mutate mid-Act.
    [Fact]
    public void A_Close_Should_Enumerate_Using_The_Pid_Captured_At_Resolve_Time()
    {
        var (service, win, uia, _, _) = Build();
        service.OnAttached(1234, DateTime.UtcNow);
        win.Alive.Add(300);
        var node = new FakeUiaNode { ControlType = "Window" };
        node.OnClose = () => service.OnAttached(9999, DateTime.UtcNow); // races the attach mid-close
        uia.Nodes[300] = node;

        service.WindowAct("d1-300", "close", null, null, null, null, confirm: true);

        Assert.All(win.EnumeratedPids, pid => Assert.Equal(1234, pid));
    }
}
