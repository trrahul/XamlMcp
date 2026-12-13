using System.Diagnostics;
using ModelContextProtocol;
using XamlMcp.Driver.Contracts;
using XamlMcp.Protocol;
using XamlMcp.Server;
using XamlMcp.Server.Catalog;
using XamlMcp.Server.Transport;
using Xunit;

namespace XamlMcp.Tests.Mcp.Catalog;

public sealed class CompositeAgentCatalogTests
{
    [Fact]
    public async Task Sources_Should_Merge_In_Registration_Order()
    {
        var first = Item("desktop-one", "windows", 100);
        var second = Item("android-two", "android", null);
        var catalog = new CompositeAgentCatalog([
            new StaticSource(first),
            new StaticSource(second),
        ]);

        var items = await catalog.ListAsync(CancellationToken.None);

        Assert.Equal([first, second], items);
    }

    [Fact]
    public async Task A_Failing_Source_Should_Not_Suppress_Healthy_Source_Items()
    {
        var healthy = Item("desktop-one", "windows", 100);
        var catalog = new CompositeAgentCatalog([
            new ThrowingSource(new InvalidOperationException("ADB is unavailable.")),
            new StaticSource(healthy),
        ]);

        var items = await catalog.ListAsync(CancellationToken.None);

        Assert.Equal([healthy], items);
    }

    [Fact]
    public async Task A_Failing_Source_Should_Not_Prevent_Attaching_To_A_Healthy_Source_Item()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();
        var item = Item("desktop-one", "windows", agent.Instance.Pid) with
        {
            Token = agent.Instance.Token,
            Connector = new NamedPipeAgentConnector(agent.Instance.PipeName, agent.Instance.Pid),
        };
        await using var session = new AgentSession(new CompositeAgentCatalog([
            new ThrowingSource(new InvalidOperationException("ADB is unavailable.")),
            new StaticSource(item),
        ]));

        var capabilities = await session.AttachAsync(item.InstanceId);

        Assert.Equal("XamlMcp.Avalonia", capabilities.Product);
        Assert.NotNull(session.Current);
    }

    [Fact]
    public async Task Caller_Cancellation_From_A_Source_Should_Propagate()
    {
        using var cancellation = new CancellationTokenSource();
        var catalog = new CompositeAgentCatalog([
            new CancelingSource(cancellation),
            new StaticSource(Item("desktop-one", "windows", 100)),
        ]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await catalog.ListAsync(cancellation.Token));
    }

    [Fact]
    public async Task Duplicate_Instance_Ids_Should_Be_Rejected()
    {
        var catalog = new CompositeAgentCatalog([
            new StaticSource(Item("duplicate", "windows", 100)),
            new StaticSource(Item("duplicate", "android", null)),
        ]);

        var exception = await Assert.ThrowsAsync<McpException>(
            async () => await catalog.ListAsync(CancellationToken.None));

        Assert.Contains("duplicate catalog instance", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Catalog_Item_String_Representation_Should_Not_Expose_Credentials()
    {
        var item = Item("safe-id", "android", null) with
        {
            Token = "catalog-secret-token",
        };

        var text = item.ToString();

        Assert.Contains("safe-id", text, StringComparison.Ordinal);
        Assert.DoesNotContain(item.Token, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Desktop_Discovery_Should_Produce_A_Stable_Credential_Free_Instance_Id()
    {
        using var temp = new TempDiscoveryDirectory();
        using var process = Process.GetCurrentProcess();
        var instance = new DiscoveryInstanceDto(
            ProtocolInfo.DiscoverySchemaVersion,
            process.Id,
            process.StartTime.ToUniversalTime(),
            $"secret-pipe-{Guid.NewGuid():N}",
            $"secret-token-{Guid.NewGuid():N}",
            process.ProcessName,
            "Catalog Test",
            DateTime.UtcNow,
            "avalonia",
            "11.3.18");
        McpTestSupport.WriteInstance(temp.Path, instance);
        var source = new DesktopDiscoveryCatalogSource(temp.Path);

        var first = Assert.Single(await source.ListAsync(CancellationToken.None));
        var second = Assert.Single(await source.ListAsync(CancellationToken.None));

        Assert.Equal(first.InstanceId, second.InstanceId);
        Assert.DoesNotContain(instance.Token, first.InstanceId, StringComparison.Ordinal);
        Assert.DoesNotContain(instance.PipeName, first.InstanceId, StringComparison.Ordinal);
        var expectedPlatform = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsLinux() ? "linux"
            : OperatingSystem.IsMacOS() ? "macos"
            : "desktop";
        Assert.Equal(expectedPlatform, first.Platform);
        Assert.Equal(instance.Pid, first.LocalProcessId);
        Assert.Equal(OperatingSystem.IsWindows(), first.Connector.IsLocalWindowsProcess);
    }

    [Fact]
    public async Task A_Nonlocal_Attachment_Should_Not_Pin_Driver_To_Its_Process_Id()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();
        var connector = new LocalityOverrideConnector(
            new NamedPipeAgentConnector(agent.Instance.PipeName, agent.Instance.Pid),
            isLocalWindowsProcess: false);
        var item = Item("android-instance", "android", null) with
        {
            Token = agent.Instance.Token,
            Connector = connector,
            Device = "device-1",
            Package = "dev.xamlmcp.test",
        };
        var driver = new RecordingDriverHost();
        await using var session = new AgentSession(
            new CompositeAgentCatalog([new StaticSource(item)]),
            driver);

        await session.AttachAsync(item.InstanceId);

        Assert.Empty(driver.AttachedPids);
        Assert.Equal(1, driver.DetachCalls);
    }

    [Fact]
    public async Task Session_Disposal_Should_Dispose_Catalog_Sources_Exactly_Once()
    {
        var source = new DisposableSource();
        var session = new AgentSession(new CompositeAgentCatalog([source]));

        await session.DisposeAsync();
        await session.DisposeAsync();

        Assert.Equal(1, source.DisposeCalls);
    }

    private static AgentCatalogItem Item(string id, string platform, int? localProcessId)
        => new(
            InstanceId: id,
            Platform: platform,
            ProcessName: "App",
            MainWindowTitle: null,
            FrameworkId: "maui",
            FrameworkVersion: "10.0.80",
            StartedUtc: DateTime.UtcNow,
            LocalProcessId: localProcessId,
            LocalProcessStartedUtc: localProcessId.HasValue ? DateTime.UtcNow : null,
            Device: null,
            Package: null,
            Token: "test-token",
            Connector: new NeverConnector(localProcessId.HasValue));

    private sealed class StaticSource(params AgentCatalogItem[] items) : IAgentCatalogSource
    {
        public ValueTask<IReadOnlyList<AgentCatalogItem>> ListAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult<IReadOnlyList<AgentCatalogItem>>(items);
        }
    }

    private sealed class ThrowingSource(Exception exception) : IAgentCatalogSource
    {
        public ValueTask<IReadOnlyList<AgentCatalogItem>> ListAsync(CancellationToken cancellationToken)
            => ValueTask.FromException<IReadOnlyList<AgentCatalogItem>>(exception);
    }

    private sealed class CancelingSource(CancellationTokenSource cancellation) : IAgentCatalogSource
    {
        public ValueTask<IReadOnlyList<AgentCatalogItem>> ListAsync(CancellationToken cancellationToken)
        {
            cancellation.Cancel();
            return ValueTask.FromException<IReadOnlyList<AgentCatalogItem>>(
                new OperationCanceledException(cancellationToken));
        }
    }

    private sealed class DisposableSource : IAgentCatalogSource, IAsyncDisposable
    {
        public int DisposeCalls { get; private set; }
        public ValueTask<IReadOnlyList<AgentCatalogItem>> ListAsync(CancellationToken cancellationToken)
            => ValueTask.FromResult<IReadOnlyList<AgentCatalogItem>>([]);
        public ValueTask DisposeAsync()
        {
            DisposeCalls++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class NeverConnector(bool local) : IAgentConnector
    {
        public bool IsLocalWindowsProcess => local;
        public ValueTask<Stream> ConnectAsync(CancellationToken cancellationToken)
            => throw new InvalidOperationException("This connector should not be called.");
    }

    private sealed class LocalityOverrideConnector(IAgentConnector inner, bool isLocalWindowsProcess)
        : IAgentConnector
    {
        public bool IsLocalWindowsProcess => isLocalWindowsProcess;
        public ValueTask<Stream> ConnectAsync(CancellationToken cancellationToken)
            => inner.ConnectAsync(cancellationToken);
    }

    private sealed class RecordingDriverHost : IDriverHost
    {
        public List<int> AttachedPids { get; } = [];
        public int DetachCalls { get; private set; }
        public bool Enabled => true;
        public void OnAttached(int pid, DateTime processStartedUtc) => AttachedPids.Add(pid);
        public void OnDetached() => DetachCalls++;
        public void NoteBaseline() { }
        public DialogWaitResult DialogWait(int? timeoutMs, CancellationToken ct)
            => new("d1-0", new DialogDescription(DialogKind.Unsupported, [], false, 0, false));
        public DialogActResult DialogAct(string dialogRef, string action, string? path, string? automationId)
            => new("closed");
        public IReadOnlyList<WindowInfo> WindowList() => [];
        public WindowActResult WindowAct(
            string windowRef,
            string action,
            int? x,
            int? y,
            int? width,
            int? height,
            bool confirm) => new("ok", 0, 0, 0, 0);
    }
}
