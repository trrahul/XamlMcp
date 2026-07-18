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
        PollInterval: TimeSpan.FromMilliseconds(10));

    private static TopLevelWindow App(nint hwnd) => new(hwnd, "Avalonia-x", true, 0);
    private static TopLevelWindow Dialog(nint hwnd, nint owner) => new(hwnd, "#32770", true, owner);

    private static (DriverService Service, FakeWindowEnumerator Win, FakeUiaSurface Uia, FakePreflight Pre, FakeProcessMonitor Mon)
        Build(string? preflight = null)
    {
        var win = new FakeWindowEnumerator();
        var uia = new FakeUiaSurface();
        var pre = new FakePreflight(preflight);
        var mon = new FakeProcessMonitor();
        var service = new DriverService(win, uia, pre, mon, Options);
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
}
