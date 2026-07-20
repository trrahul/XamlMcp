using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using XamlMcp.Server.Catalog;
using XamlMcp.Server.Transport;

namespace XamlMcp.Server.Android;

/// <summary>Discovers configured debuggable Android packages without exporting ADB credentials.</summary>
internal sealed class AndroidAdbCatalogSource : IAgentCatalogSource, IAsyncDisposable
{
    private readonly IAdbClient _adb;
    private readonly AndroidServerOptions _options;
    private readonly Func<string, int, IAgentConnector> _connectorFactory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, CacheEntry> _cache = new(StringComparer.Ordinal);
    private bool _disposed;

    public AndroidAdbCatalogSource(IAdbClient adb, AndroidServerOptions options)
        : this(adb, options, (serial, port) => new AndroidForwardConnector(adb, serial, port))
    {
    }

    internal AndroidAdbCatalogSource(
        IAdbClient adb,
        AndroidServerOptions options,
        Func<string, int, IAgentConnector> connectorFactory)
    {
        _adb = adb ?? throw new ArgumentNullException(nameof(adb));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        if (!_options.Enabled)
        {
            throw new ArgumentException("At least one Android package is required.", nameof(options));
        }
        _connectorFactory = connectorFactory ?? throw new ArgumentNullException(nameof(connectorFactory));
    }

    public async ValueTask<IReadOnlyList<AgentCatalogItem>> ListAsync(
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var devices = await _adb.ListDevicesAsync(cancellationToken).ConfigureAwait(false);
            var next = new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
            var items = new List<AgentCatalogItem>();
            var unreadPackages = new HashSet<PackageIdentity>();
            var authoritativeOnlineSerials = new HashSet<string>(StringComparer.Ordinal);
            foreach (var device in devices)
            {
                if (device.State != AdbDeviceState.Device
                    || (_options.DeviceSerial is { } filter
                        && !string.Equals(device.Serial, filter, StringComparison.Ordinal)))
                {
                    continue;
                }
                authoritativeOnlineSerials.Add(device.Serial);
                foreach (var package in _options.Packages)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var packageIdentity = new PackageIdentity(device.Serial, package);
                    AndroidAgentDescriptor descriptor;
                    try
                    {
                        var json = await _adb.ReadPrivateDescriptorAsync(
                            device.Serial, package, cancellationToken).ConfigureAwait(false);
                        descriptor = AndroidAgentDescriptor.Parse(json);
                        var stat = await _adb.ReadProcessStatAsync(
                            device.Serial, package, descriptor.DevicePid, cancellationToken)
                            .ConfigureAwait(false);
                        if (!string.Equals(
                            AndroidAgentDescriptor.ParseProcessStartMarker(stat),
                            descriptor.ProcessStartMarker,
                            StringComparison.Ordinal))
                        {
                            continue;
                        }
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception)
                    {
                        // Do not publish an unverified item, but retain any cached connector until
                        // discovery can authoritatively confirm that this package identity is gone.
                        unreadPackages.Add(packageIdentity);
                        continue;
                    }

                    var instanceId = CreateInstanceId(device.Serial, package, descriptor);
                    CacheEntry entry;
                    if (_cache.TryGetValue(instanceId, out var existing)
                        && existing.Matches(descriptor))
                    {
                        entry = existing;
                    }
                    else
                    {
                        if (existing is not null)
                        {
                            await existing.DisposeAsync().ConfigureAwait(false);
                        }
                        var connector = _connectorFactory(device.Serial, descriptor.DevicePort);
                        if (connector is not IAsyncDisposable disposable)
                        {
                            throw new InvalidOperationException(
                                "The Android connector must support asynchronous cleanup.");
                        }
                        entry = new CacheEntry(packageIdentity, descriptor, connector, disposable);
                    }
                    next.Add(instanceId, entry);
                    items.Add(ToCatalogItem(
                        instanceId, device, package, descriptor, entry.Connector));
                }
            }

            foreach (var stale in _cache.Where(pair => !next.ContainsKey(pair.Key)))
            {
                if (unreadPackages.Contains(stale.Value.PackageIdentity)
                    || !authoritativeOnlineSerials.Contains(stale.Value.PackageIdentity.Serial))
                {
                    next.Add(stale.Key, stale.Value);
                    continue;
                }
                await stale.Value.DisposeAsync().ConfigureAwait(false);
            }
            _cache = next;
            return items;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        var failures = new List<Exception>();
        try
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            var entries = _cache.Values.ToArray();
            _cache.Clear();
            foreach (var entry in entries)
            {
                try
                {
                    await entry.DisposeAsync().ConfigureAwait(false);
                }
                catch
                {
                    failures.Add(new InvalidOperationException(
                        "Cached Android connector disposal failed."));
                }
            }
        }
        finally
        {
            _gate.Release();
        }

        if (failures.Count > 0)
        {
            throw new AggregateException(
                $"One or more cached Android connectors failed to dispose ({failures.Count}).",
                failures);
        }
    }

    private static AgentCatalogItem ToCatalogItem(
        string instanceId,
        AdbDevice device,
        string package,
        AndroidAgentDescriptor descriptor,
        IAgentConnector connector)
        => new(
            InstanceId: instanceId,
            Platform: "android",
            ProcessName: package,
            MainWindowTitle: null,
            FrameworkId: descriptor.FrameworkId,
            FrameworkVersion: descriptor.FrameworkVersion,
            StartedUtc: descriptor.StartedUtc,
            LocalProcessId: null,
            LocalProcessStartedUtc: null,
            Device: CreateDeviceDisplay(device),
            Package: package,
            Token: descriptor.Token,
            Connector: connector);

    private static string CreateInstanceId(
        string serial,
        string package,
        AndroidAgentDescriptor descriptor)
    {
        var material = string.Create(
            CultureInfo.InvariantCulture,
            $"android\n{serial}\n{package}\n{descriptor.DevicePid}\n{descriptor.ProcessStartMarker}");
        return "android-" + Base64Url(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }

    private static string CreateDeviceDisplay(AdbDevice device)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(device.Serial));
        var suffix = Base64Url(digest)[..8];
        return device.Model is { Length: > 0 } model
            ? $"{model} (android-{suffix})"
            : $"Android device {suffix}";
    }

    private static string Base64Url(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private readonly record struct PackageIdentity(string Serial, string Package);

    private sealed class CacheEntry(
        PackageIdentity packageIdentity,
        AndroidAgentDescriptor descriptor,
        IAgentConnector connector,
        IAsyncDisposable disposable) : IAsyncDisposable
    {
        private int _disposed;
        public PackageIdentity PackageIdentity { get; } = packageIdentity;
        public IAgentConnector Connector { get; } = connector;

        public bool Matches(AndroidAgentDescriptor candidate)
            => descriptor == candidate;

        public ValueTask DisposeAsync()
            => Interlocked.Exchange(ref _disposed, 1) == 0
                ? disposable.DisposeAsync()
                : ValueTask.CompletedTask;
    }
}
