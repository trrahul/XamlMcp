using System.ComponentModel;
using System.Reflection;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using XamlMcp.Driver.Contracts;
using XamlMcp.Protocol;
using XamlMcp.Server;
using XamlMcp.Server.Catalog;
using XamlMcp.Server.Tools;
using XamlMcp.Server.Transport;
using XamlMcp.Tests.Mcp;
using Xunit;

namespace XamlMcp.Tests.Driver;

/// <summary>
/// The driver stays absent by default: the factory falls back to the null host, the
/// baseline hook no-ops, and driver tools carry the choreography their descriptions promise.
/// </summary>
public class DriverToolsGatingTests
{
    [Fact]
    public void DriverTools_Should_Expose_Exactly_The_Design_Driver_Surface()
    {
        var expected = new[] { "dialog-act", "dialog-wait", "window-act", "window-list" };

        var names = typeof(DriverTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null)
            .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()!.Name!)
            .OrderBy(n => n, StringComparer.Ordinal);

        Assert.Equal(expected, names);
    }

    [Fact]
    public void Create_Without_Enable_Driver_Should_Return_A_Disabled_Host()
    {
        var host = DriverHostFactory.Create(enabled: false, [@"C:\Users\user"]);

        Assert.False(host.Enabled);
        host.NoteBaseline();   // the mutating-forward hook must no-op, never throw
        var exception = Assert.Throws<McpException>(
            () => host.DialogWait(null, CancellationToken.None));
        Assert.StartsWith("driver-unavailable:", exception.Message);
    }

    [Fact]
    public void Create_With_The_Payload_Missing_Should_Fall_Back_To_The_Null_Host()
    {
        // The test bin has no driver/ folder beside it - --enable-driver alone is not enough.
        var host = DriverHostFactory.Create(enabled: true, [@"C:\Users\user"]);

        Assert.False(host.Enabled);
        var exception = Assert.Throws<McpException>(() => host.WindowList());
        Assert.StartsWith("driver-unavailable:", exception.Message);
    }

    [Fact]
    public void Create_With_A_Broken_Payload_Should_Fall_Back_To_The_Null_Host()
    {
        var driverDirectory = Path.Combine(AppContext.BaseDirectory, "driver");
        var driverPath = Path.Combine(driverDirectory, "XamlMcp.Driver.dll");
        Directory.CreateDirectory(driverDirectory);
        File.WriteAllText(driverPath, "not a PE image");
        try
        {
            var host = DriverHostFactory.Create(enabled: true, [@"C:\Users\user"]);

            Assert.False(host.Enabled);
            var exception = Assert.Throws<McpException>(() => host.WindowList());
            Assert.StartsWith("driver-unavailable:", exception.Message);
        }
        finally
        {
            Directory.Delete(driverDirectory, recursive: true);
        }
    }

    [Fact]
    public void ParseEnableDriver_Should_Detect_The_Flag()
    {
        Assert.False(DriverHostFactory.ParseEnableDriver([]));
        Assert.False(DriverHostFactory.ParseEnableDriver(["--other"]));
        Assert.True(DriverHostFactory.ParseEnableDriver(["--enable-driver"]));
    }

    [Fact]
    public void ParseFileRoots_Should_Default_To_The_User_Profile()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        Assert.Equal([profile], DriverHostFactory.ParseFileRoots([]));
        Assert.Equal([profile], DriverHostFactory.ParseFileRoots(["--driver-file-roots"]));
        Assert.Equal([profile], DriverHostFactory.ParseFileRoots(["--driver-file-roots", ";"]));
    }

    [Fact]
    public void ParseFileRoots_Should_Split_Multiple_Roots_On_Semicolons()
    {
        var roots = DriverHostFactory.ParseFileRoots(
            ["--driver-file-roots", @"C:\Users\user\Pictures; D:\data"]);

        Assert.Equal([@"C:\Users\user\Pictures", @"D:\data"], roots);
    }

    [Fact]
    public async Task Every_Mutating_Tool_Should_Note_The_Baseline_Before_Forwarding()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("setProp", _ => new { });
        agent.Handle("pseudoClass", _ => new { });
        agent.Handle("input", _ => new { });
        agent.Handle("invokeAction", _ => new { });
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        var recorder = new RecordingDriverHost();
        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InteractionTools(session, recorder);

        var target = new TargetDto { SnapshotId = 1, NodeId = 2 };
        await tools.SetProp(target: target, name: "Text", value: "x");
        await tools.PseudoClass(target: target, name: ":pressed", on: true);
        await tools.Input(kind: "click", target: target);
        await tools.Action(target: target, pattern: "invoke");

        Assert.Equal(4, recorder.BaselineCalls);
    }

    [Fact]
    public async Task Local_Windows_Attach_And_Detach_Should_Drive_The_Driver_Generation_Hooks()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        var recorder = new RecordingDriverHost();
        var source = new LocalWindowsCatalogSource(new DesktopDiscoveryCatalogSource(temp.Path));
        await using var session = new AgentSession(new CompositeAgentCatalog([source]), recorder);

        await session.AttachAsync(agent.Instance.Pid);
        Assert.Equal([agent.Instance.Pid], recorder.AttachedPids);

        await session.DetachAsync();
        Assert.Equal(1, recorder.DetachCalls);
    }

    [Fact]
    public void A_DriverException_Should_Surface_As_McpException_With_The_Slug()
    {
        var tools = new DriverTools(new ThrowingDriverHost());

        var exception = Assert.Throws<McpException>(() => tools.DialogWait());

        Assert.Equal("no-dialog: nothing appeared", exception.Message);
    }

    [Fact]
    public void Driver_Tool_Descriptions_Should_Teach_The_Choreography_And_Caveats()
    {
        var descriptions = typeof(DriverTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null)
            .ToDictionary(
                m => m.GetCustomAttribute<McpServerToolAttribute>()!.Name!,
                m => m.GetCustomAttribute<DescriptionAttribute>()!.Description);

        Assert.Contains("outcome-indeterminate", descriptions["dialog-wait"]);
        Assert.Contains("dialog-act", descriptions["dialog-wait"]);
        Assert.Contains("DESTRUCTIVE", descriptions["dialog-act"]);
        Assert.Contains("path-not-allowed", descriptions["dialog-act"]);
        Assert.Contains("DESTRUCTIVE", descriptions["window-act"]);
        Assert.Contains("confirm: true", descriptions["window-act"]);
        Assert.Contains("dialog-wait", descriptions["window-act"]);

        foreach (var description in descriptions.Values)
        {
            Assert.Contains("Windows-only", description);
            Assert.Contains("UAC", description);
        }
    }

    private sealed class LocalWindowsCatalogSource(IAgentCatalogSource inner) : IAgentCatalogSource
    {
        public async ValueTask<IReadOnlyList<AgentCatalogItem>> ListAsync(CancellationToken cancellationToken)
        {
            var items = await inner.ListAsync(cancellationToken);
            return items.Select(item => item with
            {
                Platform = "windows",
                Connector = new LocalWindowsConnector(item.Connector),
            }).ToArray();
        }
    }

    private sealed class LocalWindowsConnector(IAgentConnector inner) : IAgentConnector
    {
        public bool IsLocalWindowsProcess => true;

        public ValueTask<Stream> ConnectAsync(CancellationToken cancellationToken)
            => inner.ConnectAsync(cancellationToken);
    }

    private sealed class RecordingDriverHost : IDriverHost
    {
        public List<int> AttachedPids { get; } = [];
        public int DetachCalls { get; private set; }
        public int BaselineCalls { get; private set; }

        public bool Enabled => true;

        public void OnAttached(int pid, DateTime processStartedUtc) => AttachedPids.Add(pid);

        public void OnDetached() => DetachCalls++;

        public void NoteBaseline() => BaselineCalls++;

        public DialogWaitResult DialogWait(int? timeoutMs, CancellationToken ct)
            => new("d1-0", new DialogDescription(DialogKind.Unsupported, [], false, 0, false));

        public DialogActResult DialogAct(string dialogRef, string action, string? path, string? automationId)
            => new("closed");

        public IReadOnlyList<WindowInfo> WindowList() => [];

        public WindowActResult WindowAct(
            string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm)
            => new("ok", 0, 0, 0, 0);
    }

    private sealed class ThrowingDriverHost : IDriverHost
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

        public DialogWaitResult DialogWait(int? timeoutMs, CancellationToken ct)
            => throw new DriverException("no-dialog", "nothing appeared");

        public DialogActResult DialogAct(string dialogRef, string action, string? path, string? automationId)
            => throw new DriverException("no-dialog", "nothing appeared");

        public IReadOnlyList<WindowInfo> WindowList()
            => throw new DriverException("no-dialog", "nothing appeared");

        public WindowActResult WindowAct(
            string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm)
            => throw new DriverException("no-dialog", "nothing appeared");
    }
}
