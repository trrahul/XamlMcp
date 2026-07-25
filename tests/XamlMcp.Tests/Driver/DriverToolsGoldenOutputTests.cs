using XamlMcp.Driver.Contracts;
using XamlMcp.Server.Tools;
using Xunit;

namespace XamlMcp.Tests.Driver;

/// <summary>
/// Pins the exact wire JSON each driver tool returns today, captured from a real
/// DriverService run over fakes. Finding 52 (D7) moves serialization from the driver into
/// DriverTools.Call; this literal must still match byte-for-byte once that lands.
/// </summary>
public class DriverToolsGoldenOutputTests
{
    private const string DialogWaitJson =
        "{\"dialogRef\":\"d1-200\",\"description\":{\"kind\":\"messageBox\"," +
        "\"buttons\":[{\"automationId\":\"2\",\"controlType\":\"Button\"}],\"hasFileNameEdit\":false," +
        "\"describedControls\":1,\"truncated\":false}}";

    private const string DialogActJson = "{\"state\":\"still-open\"}";

    private const string WindowListJson =
        "[{\"windowRef\":\"d1-300\",\"title\":\"\",\"state\":\"normal\",\"x\":0,\"y\":0," +
        "\"width\":0,\"height\":0,\"canMove\":false,\"canResize\":false}]";

    private const string WindowActJson = "{\"state\":\"ok\",\"x\":0,\"y\":0,\"width\":0,\"height\":0}";

    [Fact]
    public void DialogWait_Should_Return_The_Golden_Wire_Shape()
    {
        var tools = new DriverTools(new GoldenDriverHost());

        Assert.Equal(DialogWaitJson, tools.DialogWait());
    }

    [Fact]
    public void DialogAct_Should_Return_The_Golden_Wire_Shape()
    {
        var tools = new DriverTools(new GoldenDriverHost());

        Assert.Equal(DialogActJson, tools.DialogAct("d1-200", "cancel"));
    }

    [Fact]
    public void WindowList_Should_Return_The_Golden_Wire_Shape()
    {
        var tools = new DriverTools(new GoldenDriverHost());

        Assert.Equal(WindowListJson, tools.WindowList());
    }

    [Fact]
    public void WindowAct_Should_Return_The_Golden_Wire_Shape()
    {
        var tools = new DriverTools(new GoldenDriverHost());

        Assert.Equal(WindowActJson, tools.WindowAct("d1-300", "activate"));
    }

    private sealed class GoldenDriverHost : IDriverHost
    {
        public bool Enabled => true;

        public void OnAttached(int pid, DateTime processStartedUtc)
        {
        }

        public void OnDetached()
        {
        }

        public void NoteBaseline()
        {
        }

        public DialogWaitResult DialogWait(int? timeoutMs, CancellationToken ct) => new(
            "d1-200",
            new DialogDescription(DialogKind.MessageBox, [new DialogButton("2", "Button")], false, 1, false));

        public DialogActResult DialogAct(string dialogRef, string action, string? path, string? automationId)
            => new("still-open");

        public IReadOnlyList<WindowInfo> WindowList()
            => [new WindowInfo("d1-300", "", "normal", 0, 0, 0, 0, false, false)];

        public WindowActResult WindowAct(
            string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm)
            => new("ok", 0, 0, 0, 0);
    }
}
