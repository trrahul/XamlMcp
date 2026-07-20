using System.Text.Json;
using XamlMcp.Server.Android;
using XamlMcp.Server.Catalog;
using XamlMcp.Server.Transport;
using Xunit;

namespace XamlMcp.Tests.Mcp.Android;

public sealed class AndroidAdbCatalogSourceTests
{
    private const string Token = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    [Fact]
    public async Task Authorized_Live_Descriptors_Should_Produce_Stable_Opaque_Sanitized_Items()
    {
        var adb = new CatalogAdbClient([
            new AdbDevice("raw-secret-serial", AdbDeviceState.Device, "Pixel 9"),
            new AdbDevice("offline-secret", AdbDeviceState.Offline, null),
        ]);
        adb.Descriptors[("raw-secret-serial", "dev.xamlmcp.app")] = Descriptor();
        adb.Stats[("raw-secret-serial", "dev.xamlmcp.app", 812)] = Stat("987654");
        var connectors = new List<RecordingConnector>();
        await using var source = new AndroidAdbCatalogSource(
            adb,
            new AndroidServerOptions(["dev.xamlmcp.app"], null),
            (serial, port) =>
            {
                var connector = new RecordingConnector(serial, port);
                connectors.Add(connector);
                return connector;
            });

        var first = Assert.Single(await source.ListAsync(CancellationToken.None));
        var second = Assert.Single(await source.ListAsync(CancellationToken.None));

        Assert.Equal(first.InstanceId, second.InstanceId);
        Assert.StartsWith("android-", first.InstanceId, StringComparison.Ordinal);
        Assert.DoesNotContain("raw-secret-serial", first.InstanceId, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, first.InstanceId, StringComparison.Ordinal);
        Assert.Equal("android", first.Platform);
        Assert.Equal("dev.xamlmcp.app", first.ProcessName);
        Assert.Equal("dev.xamlmcp.app", first.Package);
        Assert.Contains("Pixel 9", first.Device, StringComparison.Ordinal);
        Assert.DoesNotContain("raw-secret-serial", first.Device, StringComparison.Ordinal);
        Assert.Null(first.LocalProcessId);
        Assert.Null(first.LocalProcessStartedUtc);
        Assert.Same(first.Connector, second.Connector);
        Assert.Single(connectors);
    }

    [Fact]
    public async Task Source_Should_Filter_Devices_And_Skip_Malformed_Stale_Or_Nondebuggable_Packages()
    {
        var adb = new CatalogAdbClient([
            new AdbDevice("wanted", AdbDeviceState.Device, null),
            new AdbDevice("other", AdbDeviceState.Device, null),
        ]);
        adb.Descriptors[("wanted", "dev.good.app")] = Descriptor();
        adb.Stats[("wanted", "dev.good.app", 812)] = Stat("wrong-marker");
        adb.DescriptorFailures.Add(("wanted", "dev.release.app"));
        adb.Descriptors[("other", "dev.good.app")] = Descriptor();
        adb.Stats[("other", "dev.good.app", 812)] = Stat("987654");
        await using var source = new AndroidAdbCatalogSource(
            adb,
            new AndroidServerOptions(["dev.good.app", "dev.release.app"], "wanted"),
            (_, _) => new RecordingConnector("wanted", 43123));

        var items = await source.ListAsync(CancellationToken.None);

        Assert.Empty(items);
        Assert.DoesNotContain(adb.DescriptorReads, read => read.Serial == "other");
    }

    [Fact]
    public async Task Descriptor_Replacement_Should_Dispose_Stale_Connectors()
    {
        var adb = new CatalogAdbClient([new AdbDevice("device", AdbDeviceState.Device, null)]);
        adb.Descriptors[("device", "dev.xamlmcp.app")] = Descriptor(port: 41001, token: Token);
        adb.Stats[("device", "dev.xamlmcp.app", 812)] = Stat("987654");
        var connectors = new List<RecordingConnector>();
        await using var source = new AndroidAdbCatalogSource(
            adb,
            new AndroidServerOptions(["dev.xamlmcp.app"], null),
            (serial, port) =>
            {
                var connector = new RecordingConnector(serial, port);
                connectors.Add(connector);
                return connector;
            });

        var initial = Assert.Single(await source.ListAsync(CancellationToken.None));
        adb.Descriptors[("device", "dev.xamlmcp.app")] = Descriptor(
            port: 41002,
            token: "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB");
        var replacement = Assert.Single(await source.ListAsync(CancellationToken.None));

        Assert.Equal(initial.InstanceId, replacement.InstanceId);
        Assert.NotSame(initial.Connector, replacement.Connector);
        Assert.True(connectors[0].Disposed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Transient_Package_Read_Failure_Should_Hide_The_Item_Without_Disposing_Its_Connector(
        bool failProcessStat)
    {
        var package = "dev.xamlmcp.app";
        var adb = new CatalogAdbClient([new AdbDevice("device", AdbDeviceState.Device, null)]);
        adb.Descriptors[("device", package)] = Descriptor();
        adb.Stats[("device", package, 812)] = Stat("987654");
        var connectors = new List<RecordingConnector>();
        await using var source = new AndroidAdbCatalogSource(
            adb,
            new AndroidServerOptions([package], null),
            (serial, port) =>
            {
                var connector = new RecordingConnector(serial, port);
                connectors.Add(connector);
                return connector;
            });

        var initial = Assert.Single(await source.ListAsync(CancellationToken.None));
        if (failProcessStat)
        {
            adb.StatFailures.Add(("device", package, 812));
        }
        else
        {
            adb.DescriptorFailures.Add(("device", package));
        }

        Assert.Empty(await source.ListAsync(CancellationToken.None));
        Assert.False(connectors[0].Disposed);

        adb.DescriptorFailures.Clear();
        adb.StatFailures.Clear();
        var recovered = Assert.Single(await source.ListAsync(CancellationToken.None));
        Assert.Same(initial.Connector, recovered.Connector);
        Assert.Single(connectors);
    }

    [Fact]
    public async Task Transient_Device_Enumeration_Failure_Should_Hide_Items_Without_Disposing_Cached_Connectors()
    {
        var package = "dev.xamlmcp.app";
        var adb = new CatalogAdbClient([new AdbDevice("device", AdbDeviceState.Device, null)]);
        adb.Descriptors[("device", package)] = Descriptor();
        adb.Stats[("device", package, 812)] = Stat("987654");
        var connector = new RecordingConnector("device", 41001);
        await using var catalog = new CompositeAgentCatalog([
            new AndroidAdbCatalogSource(
                adb,
                new AndroidServerOptions([package], null),
                (_, _) => connector),
        ]);

        var initial = Assert.Single(await catalog.ListAsync(CancellationToken.None));
        adb.ListDevicesFailure = true;

        Assert.Empty(await catalog.ListAsync(CancellationToken.None));
        Assert.False(connector.Disposed);

        adb.ListDevicesFailure = false;
        var recovered = Assert.Single(await catalog.ListAsync(CancellationToken.None));
        Assert.Same(initial.Connector, recovered.Connector);
    }

    [Fact]
    public async Task NonAuthoritative_Device_States_Should_Hide_Items_Without_Disposing_Cached_Connectors()
    {
        var package = "dev.xamlmcp.app";
        var adb = new CatalogAdbClient([new AdbDevice("device", AdbDeviceState.Device, null)]);
        adb.Descriptors[("device", package)] = Descriptor();
        adb.Stats[("device", package, 812)] = Stat("987654");
        var connectors = new List<RecordingConnector>();
        await using var source = new AndroidAdbCatalogSource(
            adb,
            new AndroidServerOptions([package], null),
            (serial, port) =>
            {
                var connector = new RecordingConnector(serial, port);
                connectors.Add(connector);
                return connector;
            });

        var initial = Assert.Single(await source.ListAsync(CancellationToken.None));
        foreach (var devices in new IReadOnlyList<AdbDevice>[]
        {
            [new AdbDevice("device", AdbDeviceState.Offline, null)],
            [new AdbDevice("device", AdbDeviceState.Unauthorized, null)],
            [],
        })
        {
            adb.Devices = devices;

            Assert.Empty(await source.ListAsync(CancellationToken.None));
            Assert.False(connectors[0].Disposed);
        }

        adb.Devices = [new AdbDevice("device", AdbDeviceState.Device, null)];
        var recovered = Assert.Single(await source.ListAsync(CancellationToken.None));

        Assert.Same(initial.Connector, recovered.Connector);
        Assert.Single(connectors);
    }

    [Fact]
    public async Task Confirmed_Dead_Process_Identity_Should_Dispose_Its_Cached_Connector()
    {
        var package = "dev.xamlmcp.app";
        var adb = new CatalogAdbClient([new AdbDevice("device", AdbDeviceState.Device, null)]);
        adb.Descriptors[("device", package)] = Descriptor();
        adb.Stats[("device", package, 812)] = Stat("987654");
        var connector = new RecordingConnector("device", 41001);
        await using var source = new AndroidAdbCatalogSource(
            adb,
            new AndroidServerOptions([package], null),
            (_, _) => connector);

        _ = Assert.Single(await source.ListAsync(CancellationToken.None));
        adb.Stats[("device", package, 812)] = Stat("123456");

        Assert.Empty(await source.ListAsync(CancellationToken.None));
        Assert.True(connector.Disposed);
    }

    [Fact]
    public async Task Dispose_Should_Attempt_All_Connectors_And_Remain_Idempotent_After_A_Failure()
    {
        var package = "dev.xamlmcp.app";
        var adb = new CatalogAdbClient([
            new AdbDevice("first", AdbDeviceState.Device, null),
            new AdbDevice("second", AdbDeviceState.Device, null),
        ]);
        foreach (var serial in new[] { "first", "second" })
        {
            adb.Descriptors[(serial, package)] = Descriptor();
            adb.Stats[(serial, package, 812)] = Stat("987654");
        }
        var connectors = new List<RecordingConnector>();
        var source = new AndroidAdbCatalogSource(
            adb,
            new AndroidServerOptions([package], null),
            (serial, port) =>
            {
                var connector = new RecordingConnector(
                    serial,
                    port,
                    throwOnDispose: serial == "first");
                connectors.Add(connector);
                return connector;
            });
        _ = await source.ListAsync(CancellationToken.None);

        var failure = await Assert.ThrowsAsync<AggregateException>(
            () => source.DisposeAsync().AsTask());

        Assert.StartsWith(
            "One or more cached Android connectors failed to dispose (1).",
            failure.Message,
            StringComparison.Ordinal);
        var sanitized = Assert.Single(failure.InnerExceptions);
        Assert.Equal("Cached Android connector disposal failed.", sanitized.Message);
        Assert.Null(sanitized.InnerException);
        Assert.DoesNotContain("secret", failure.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.All(connectors, connector => Assert.Equal(1, connector.DisposeCount));
        await source.DisposeAsync();
        Assert.All(connectors, connector => Assert.Equal(1, connector.DisposeCount));
    }

    private static string Descriptor(
        int port = 41001,
        string token = Token)
        => JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            devicePort = port,
            devicePid = 812,
            processStartMarker = "987654",
            startedUtc = DateTime.UtcNow.AddSeconds(-1),
            frameworkId = "maui",
            frameworkVersion = "10.0.80",
            token,
        });

    private static string Stat(string marker)
        => $"812 (app) S 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 {marker} 20";

    private sealed class CatalogAdbClient(IReadOnlyList<AdbDevice> devices) : IAdbClient
    {
        public IReadOnlyList<AdbDevice> Devices { get; set; } = devices;
        public Dictionary<(string Serial, string Package), string> Descriptors { get; } = [];
        public Dictionary<(string Serial, string Package, int Pid), string> Stats { get; } = [];
        public HashSet<(string Serial, string Package)> DescriptorFailures { get; } = [];
        public HashSet<(string Serial, string Package, int Pid)> StatFailures { get; } = [];
        public List<(string Serial, string Package)> DescriptorReads { get; } = [];
        public bool ListDevicesFailure { get; set; }

        public Task<IReadOnlyList<AdbDevice>> ListDevicesAsync(CancellationToken cancellationToken)
            => ListDevicesFailure
                ? Task.FromException<IReadOnlyList<AdbDevice>>(
                    new InvalidOperationException("transient adb enumeration failure"))
                : Task.FromResult(Devices);
        public Task<string> ReadPrivateDescriptorAsync(string serial, string package, CancellationToken cancellationToken)
        {
            DescriptorReads.Add((serial, package));
            if (DescriptorFailures.Contains((serial, package)))
            {
                throw new InvalidOperationException("private raw run-as failure");
            }
            return Task.FromResult(Descriptors[(serial, package)]);
        }
        public Task<string> ReadProcessStatAsync(string serial, string package, int devicePid, CancellationToken cancellationToken)
            => StatFailures.Contains((serial, package, devicePid))
                ? Task.FromException<string>(
                    new InvalidOperationException("transient process stat failure"))
                : Task.FromResult(Stats[(serial, package, devicePid)]);
        public Task<int> CreateForwardAsync(string serial, int devicePort, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RemoveForwardAsync(string serial, int hostPort, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class RecordingConnector(
        string serial,
        int port,
        bool throwOnDispose = false) : IAgentConnector, IAsyncDisposable
    {
        public string Serial { get; } = serial;
        public int Port { get; } = port;
        public bool Disposed { get; private set; }
        public int DisposeCount { get; private set; }
        public string Kind => "test-adb";
        public bool IsLocalWindowsProcess => false;
        public ValueTask<Stream> ConnectAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask DisposeAsync()
        {
            DisposeCount++;
            Disposed = true;
            if (throwOnDispose)
            {
                throw new IOException("secret/device/path");
            }
            return ValueTask.CompletedTask;
        }
    }
}
