using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using XamlMcp.Server.Transport;

namespace XamlMcp.Server.Android;

/// <summary>Creates one lazy ADB port mapping for each caller-owned agent stream.</summary>
internal sealed class AndroidForwardConnector : IAgentConnector, IAsyncDisposable
{
    private readonly IAdbClient _adb;
    private readonly string _serial;
    private readonly int _devicePort;
    private readonly Func<int, CancellationToken, ValueTask<Stream>> _connectHost;
    private readonly ConcurrentDictionary<long, ForwardedStream> _active = new();
    private long _nextId;
    private int _disposed;

    public AndroidForwardConnector(IAdbClient adb, string serial, int devicePort)
        : this(adb, serial, devicePort, ConnectLoopbackAsync)
    {
    }

    internal AndroidForwardConnector(
        IAdbClient adb,
        string serial,
        int devicePort,
        Func<int, CancellationToken, ValueTask<Stream>> connectHost)
    {
        _adb = adb ?? throw new ArgumentNullException(nameof(adb));
        AndroidServerOptions.ValidateSerial(serial);
        if (devicePort is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(devicePort));
        }
        _serial = serial;
        _devicePort = devicePort;
        _connectHost = connectHost ?? throw new ArgumentNullException(nameof(connectHost));
    }

    public string Kind => "adb-forward";

    public bool IsLocalWindowsProcess => false;

    public async ValueTask<Stream> ConnectAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        var hostPort = await _adb.CreateForwardAsync(
            _serial, _devicePort, cancellationToken).ConfigureAwait(false);
        Stream inner;
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            inner = await _connectHost(hostPort, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await RemoveForwardBestEffortAsync(hostPort).ConfigureAwait(false);
            throw;
        }
        catch (ObjectDisposedException) when (Volatile.Read(ref _disposed) != 0)
        {
            await RemoveForwardBestEffortAsync(hostPort).ConfigureAwait(false);
            throw;
        }
        catch (Exception exception)
        {
            await RemoveForwardBestEffortAsync(hostPort).ConfigureAwait(false);
            throw new InvalidOperationException(
                "Could not connect to the forwarded Android agent.",
                Sanitize(exception));
        }

        var id = Interlocked.Increment(ref _nextId);
        var stream = new ForwardedStream(this, id, hostPort, inner);
        if (!_active.TryAdd(id, stream) || Volatile.Read(ref _disposed) != 0)
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw new ObjectDisposedException(nameof(AndroidForwardConnector));
        }
        return stream;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }
        foreach (var stream in _active.Values)
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async ValueTask ReleaseAsync(long id, int hostPort)
    {
        _active.TryRemove(id, out _);
        await RemoveForwardBestEffortAsync(hostPort).ConfigureAwait(false);
    }

    private async ValueTask RemoveForwardBestEffortAsync(int hostPort)
    {
        try
        {
            await _adb.RemoveForwardAsync(
                _serial, hostPort, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Cleanup is idempotent and best-effort. ADB also drops device forwards on disconnect.
        }
    }

    private static Exception Sanitize(Exception exception)
        => new IOException("The loopback connection failed.", exception is OperationCanceledException ? exception : null);

    private static async ValueTask<Stream> ConnectLoopbackAsync(
        int hostPort,
        CancellationToken cancellationToken)
    {
        var client = new TcpClient(AddressFamily.InterNetwork);
        try
        {
            await client.ConnectAsync(IPAddress.Loopback, hostPort, cancellationToken)
                .ConfigureAwait(false);
            return client.GetStream();
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private sealed class ForwardedStream(
        AndroidForwardConnector owner,
        long id,
        int hostPort,
        Stream inner) : Stream
    {
        private int _disposed;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            => inner.WriteAsync(buffer, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }
            await inner.DisposeAsync().ConfigureAwait(false);
            await owner.ReleaseAsync(id, hostPort).ConfigureAwait(false);
            GC.SuppressFinalize(this);
        }
    }
}
