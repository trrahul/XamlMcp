using XamlMcp.Server;
using XamlMcp.Server.Android;
using XamlMcp.Server.Transport;
using XamlMcp.Tests.Mcp;
using Xunit;

namespace XamlMcp.Tests.Mcp.Android;

public sealed class AndroidForwardConnectorTests
{
    [Fact]
    public async Task Connect_And_Stream_Disposal_Should_Create_Then_Remove_The_Exact_Forward()
    {
        var adb = new FakeAdbClient { AllocatedHostPort = 43123 };
        var connectedPorts = new List<int>();
        await using var connector = new AndroidForwardConnector(
            adb, "emulator-5554", 45678,
            (port, _) =>
            {
                connectedPorts.Add(port);
                return ValueTask.FromResult<Stream>(new MemoryStream());
            });

        var stream = await connector.ConnectAsync(CancellationToken.None);

        Assert.Equal("adb-forward", connector.Kind);
        Assert.False(connector.IsLocalWindowsProcess);
        Assert.Equal([45678], adb.CreatedDevicePorts);
        Assert.Equal([43123], connectedPorts);
        Assert.Empty(adb.RemovedHostPorts);

        await stream.DisposeAsync();
        await stream.DisposeAsync();

        Assert.Equal([43123], adb.RemovedHostPorts);
    }

    [Fact]
    public async Task Failed_Host_Connection_Should_Remove_The_Allocated_Forward()
    {
        var adb = new FakeAdbClient { AllocatedHostPort = 43124 };
        await using var connector = new AndroidForwardConnector(
            adb, "device", 45678,
            (_, _) => throw new IOException("raw tcp detail"));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await connector.ConnectAsync(CancellationToken.None));

        Assert.Equal("Could not connect to the forwarded Android agent.", exception.Message);
        Assert.Equal([43124], adb.RemovedHostPorts);
        Assert.DoesNotContain("raw tcp detail", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Connector_Disposal_Should_Close_Active_Streams_And_Remove_Forwards_Once()
    {
        var adb = new FakeAdbClient { AllocatedHostPort = 43125 };
        var inner = new TrackingStream();
        var connector = new AndroidForwardConnector(
            adb, "device", 45678, (_, _) => ValueTask.FromResult<Stream>(inner));
        var stream = await connector.ConnectAsync(CancellationToken.None);

        await connector.DisposeAsync();
        await stream.DisposeAsync();

        Assert.True(inner.Disposed);
        Assert.Equal([43125], adb.RemovedHostPorts);
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await connector.ConnectAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Rejected_Authentication_Should_Dispose_The_Stream_And_Remove_The_Forward()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();
        var adb = new FakeAdbClient { AllocatedHostPort = 43126 };
        var pipe = new NamedPipeAgentConnector(agent.Instance.PipeName, agent.Instance.Pid);
        await using var connector = new AndroidForwardConnector(
            adb, "device", 45678,
            (_, cancellationToken) => pipe.ConnectAsync(cancellationToken));

        await Assert.ThrowsAnyAsync<Exception>(() => AgentClient.ConnectAsync(
            connector,
            "wrong-authentication-token",
            "android agent",
            CancellationToken.None));

        Assert.Equal([43126], adb.RemovedHostPorts);
    }

    private sealed class TrackingStream : MemoryStream
    {
        public bool Disposed { get; private set; }
        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class FakeAdbClient : IAdbClient
    {
        public int AllocatedHostPort { get; init; }
        public List<int> CreatedDevicePorts { get; } = [];
        public List<int> RemovedHostPorts { get; } = [];
        public Task<int> CreateForwardAsync(string serial, int devicePort, CancellationToken cancellationToken)
        {
            CreatedDevicePorts.Add(devicePort);
            return Task.FromResult(AllocatedHostPort);
        }
        public Task RemoveForwardAsync(string serial, int hostPort, CancellationToken cancellationToken)
        {
            RemovedHostPorts.Add(hostPort);
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<AdbDevice>> ListDevicesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<string> ReadPrivateDescriptorAsync(string serial, string package, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<string> ReadProcessStatAsync(string serial, string package, int devicePid, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
