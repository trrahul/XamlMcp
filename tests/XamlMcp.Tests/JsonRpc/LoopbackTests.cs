using System.Text;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.Framing;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Tests.JsonRpc;

public class LoopbackTests
{
    [Fact]
    public async Task Legacy_LeaveOpen_Constructor_Should_Leave_The_Stream_Open()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var tracking = new DisposeTrackingStream(serverSide);
        var connection = new JsonRpcConnection(
            tracking, (_, _) => Task.FromResult<object?>(null), true);
        var run = connection.RunAsync(CancellationToken.None);

        clientSide.Dispose();
        await run;

        Assert.False(tracking.Disposed);
    }

    /// <summary>In-memory duplex pair: what one side writes, the other reads.</summary>
    private static (Stream ServerSide, Stream ClientSide) CreateDuplexPair()
    {
        var clientToServer = new BlockingPipeStream();
        var serverToClient = new BlockingPipeStream();
        return (new DuplexStream(clientToServer, serverToClient),
                new DuplexStream(serverToClient, clientToServer));
    }

    private static async Task<JsonRpcResponseEnvelope?> CallAsync(
        Stream clientSide, string method, object? @params = null, int id = 1, int maxResponse = 1024 * 1024)
    {
        var request = new
        {
            jsonrpc = "2.0",
            id,
            method,
            @params,
        };
        var writer = new FrameWriter(clientSide);
        await writer.WriteFrameAsync(JsonSerializer.SerializeToUtf8Bytes(request, InspectorJson.Options));

        var reader = new FrameReader(clientSide, () => maxResponse);
        var frame = await reader.ReadFrameAsync();
        return frame is null
            ? null
            : JsonSerializer.Deserialize<JsonRpcResponseEnvelope>(frame, InspectorJson.Options);
    }

    [Fact]
    public async Task Authenticated_Echo_Call_Should_Round_Trip()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (request, _) => Task.FromResult<object?>(new { echoed = request.Method }),
            authenticator: null, startAuthenticated: true);
        var run = connection.RunAsync(CancellationToken.None);

        var response = await CallAsync(clientSide, "tree");

        Assert.NotNull(response);
        Assert.Null(response!.Error);
        Assert.Equal("tree", response.Result!.Value.GetProperty("echoed").GetString());

        clientSide.Dispose();
        await run;
    }

    [Fact]
    public async Task Unauthenticated_Non_Authenticate_Call_Should_Error_And_Close()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (_, _) => Task.FromResult<object?>(null));
        var run = connection.RunAsync(CancellationToken.None);

        var response = await CallAsync(clientSide, "tree");

        Assert.NotNull(response);
        Assert.Equal((int)InspectorErrorCode.Unauthenticated, response!.Error!.Code);
        Assert.Equal("unauthenticated", response.Error.Data!.Value.GetProperty("code").GetString());

        await run;

        var afterClose = await new FrameReader(clientSide, () => 1024).ReadFrameAsync();
        Assert.Null(afterClose);
    }

    [Fact]
    public async Task Authenticate_Method_Should_Be_Dispatched_Pre_Auth()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (request, _) => Task.FromResult<object?>(new { echoed = request.Method }),
            authenticator: (_, _) => Task.FromResult<object?>(new { ok = true }));
        var run = connection.RunAsync(CancellationToken.None);

        var auth = await CallAsync(clientSide, "authenticate", new { token = "t" });
        Assert.Null(auth!.Error);

        var follow = await CallAsync(clientSide, "props", id: 2);
        Assert.Null(follow!.Error);
        Assert.Equal("props", follow.Result!.Value.GetProperty("echoed").GetString());

        clientSide.Dispose();
        await run;
    }

    [Fact]
    public async Task Oversized_Pre_Auth_Frame_Should_Close_Without_Response()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (_, _) => Task.FromResult<object?>(null));
        var run = connection.RunAsync(CancellationToken.None);

        var body = Encoding.UTF8.GetBytes(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"authenticate\",\"params\":{\"pad\":\""
            + new string('x', 10_000) + "\"}}");
        await new FrameWriter(clientSide).WriteFrameAsync(body);

        await run;

        var response = await new FrameReader(clientSide, () => 1024 * 1024).ReadFrameAsync();
        Assert.Null(response);
    }

    [Fact]
    public async Task Same_Large_Frame_Should_Be_Accepted_Post_Auth()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (request, _) => Task.FromResult<object?>(new { len = request.Params!.Value.GetProperty("pad").GetString()!.Length }),
            authenticator: null, startAuthenticated: true);
        var run = connection.RunAsync(CancellationToken.None);

        var response = await CallAsync(clientSide, "props", new { pad = new string('x', 10_000) });

        Assert.Null(response!.Error);
        Assert.Equal(10_000, response.Result!.Value.GetProperty("len").GetInt32());

        clientSide.Dispose();
        await run;
    }

    [Fact]
    public async Task Handler_InspectorRpcException_Should_Map_To_Typed_Error()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (_, _) => throw new InspectorRpcException(InspectorErrorCode.StaleNode, "Node 42 is gone."),
            authenticator: null, startAuthenticated: true);
        var run = connection.RunAsync(CancellationToken.None);

        var response = await CallAsync(clientSide, "props");

        Assert.Equal((int)InspectorErrorCode.StaleNode, response!.Error!.Code);
        Assert.Equal("Node 42 is gone.", response.Error.Message);
        Assert.Equal("stale-node", response.Error.Data!.Value.GetProperty("code").GetString());

        clientSide.Dispose();
        await run;
    }

    [Fact]
    public async Task Unparseable_Json_Should_Return_Parse_Error_And_Close()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (_, _) => Task.FromResult<object?>(null),
            authenticator: null, startAuthenticated: true);
        var run = connection.RunAsync(CancellationToken.None);

        await new FrameWriter(clientSide).WriteFrameAsync(Encoding.UTF8.GetBytes("{not json"));

        var frame = await new FrameReader(clientSide, () => 1024 * 1024).ReadFrameAsync();
        var response = JsonSerializer.Deserialize<JsonRpcResponseEnvelope>(frame!, InspectorJson.Options);
        Assert.Equal(-32700, response!.Error!.Code);

        await run;
    }

    [Fact]
    public async Task Null_Handler_Result_Should_Still_Serialize_The_Result_Property()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (_, _) => Task.FromResult<object?>(null),
            authenticator: null, startAuthenticated: true);
        var run = connection.RunAsync(CancellationToken.None);

        await new FrameWriter(clientSide).WriteFrameAsync(
            Encoding.UTF8.GetBytes("""{"jsonrpc":"2.0","id":1,"method":"noop"}"""));
        var frame = await new FrameReader(clientSide, () => 1024 * 1024).ReadFrameAsync();

        var text = Encoding.UTF8.GetString(frame!);
        Assert.Contains("\"result\":null", text);

        clientSide.Dispose();
        await run;
    }

    [Fact]
    public async Task Parse_Error_Response_Should_Carry_Explicit_Null_Id()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (_, _) => Task.FromResult<object?>(null),
            authenticator: null, startAuthenticated: true);
        var run = connection.RunAsync(CancellationToken.None);

        await new FrameWriter(clientSide).WriteFrameAsync(Encoding.UTF8.GetBytes("{not json"));
        var frame = await new FrameReader(clientSide, () => 1024 * 1024).ReadFrameAsync();

        var text = Encoding.UTF8.GetString(frame!);
        Assert.Contains("\"id\":null", text);
        Assert.Contains("-32700", text);

        await run;
    }

    [Fact]
    public async Task Handler_Generic_Exception_Should_Map_To_Internal_Error_And_Keep_Connection_Open()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide, (request, _) =>
            request.Method == "explode"
                ? throw new InvalidOperationException("boom")
                : Task.FromResult<object?>(new { echoed = request.Method }),
            authenticator: null, startAuthenticated: true);
        var run = connection.RunAsync(CancellationToken.None);

        var error = await CallAsync(clientSide, "explode");
        Assert.Equal(-32603, error!.Error!.Code);
        Assert.Contains("boom", error.Error.Message);

        var follow = await CallAsync(clientSide, "props", id: 2);
        Assert.Null(follow!.Error);
        Assert.Equal("props", follow.Result!.Value.GetProperty("echoed").GetString());

        clientSide.Dispose();
        await run;
    }

    [Fact]
    public async Task Pre_Auth_Silence_Should_Close_The_Connection_After_The_Deadline()
    {
        var (serverSide, _) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (_, _) => Task.FromResult<object?>(null));
        connection.PreAuthReadTimeout = TimeSpan.FromMilliseconds(100);

        var run = connection.RunAsync(CancellationToken.None);

        var finished = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(run, finished);
    }

    [Fact]
    public async Task LeaveOpen_Should_Not_Dispose_The_Stream()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var tracking = new DisposeTrackingStream(serverSide);
        var connection = new JsonRpcConnection(tracking,
            (_, _) => Task.FromResult<object?>(null), authenticator: null,
            startAuthenticated: true, leaveOpen: true);
        var run = connection.RunAsync(CancellationToken.None);

        clientSide.Dispose();
        await run;

        Assert.False(tracking.Disposed);
    }

    [Fact]
    public async Task Read_Side_IOException_Should_Close_Gracefully()
    {
        var throwing = new ThrowOnReadStream(new IOException("pipe broken"));
        var connection = new JsonRpcConnection(throwing,
            (_, _) => Task.FromResult<object?>(null), authenticator: null, startAuthenticated: true);

        await connection.RunAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Notification_Without_Id_Should_Not_Receive_A_Response()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (request, _) => Task.FromResult<object?>(new { echoed = request.Method }),
            authenticator: null, startAuthenticated: true);
        var run = connection.RunAsync(CancellationToken.None);

        var writer = new FrameWriter(clientSide);
        await writer.WriteFrameAsync(Encoding.UTF8.GetBytes("""{"jsonrpc":"2.0","method":"notify"}"""));
        await writer.WriteFrameAsync(Encoding.UTF8.GetBytes("""{"jsonrpc":"2.0","id":7,"method":"real"}"""));

        var frame = await new FrameReader(clientSide, () => 1024 * 1024).ReadFrameAsync();
        var response = JsonSerializer.Deserialize<JsonRpcResponseEnvelope>(frame!, InspectorJson.Options);

        Assert.Equal(7, response!.Id!.Value.GetInt32());
        Assert.Equal("real", response.Result!.Value.GetProperty("echoed").GetString());

        clientSide.Dispose();
        await run;
    }

    [Fact]
    public async Task Wrong_JsonRpc_Version_Should_Return_Invalid_Request()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (_, _) => Task.FromResult<object?>(null),
            authenticator: null, startAuthenticated: true);
        var run = connection.RunAsync(CancellationToken.None);

        await new FrameWriter(clientSide).WriteFrameAsync(
            Encoding.UTF8.GetBytes("""{"jsonrpc":"1.0","id":1,"method":"tree"}"""));
        var frame = await new FrameReader(clientSide, () => 1024 * 1024).ReadFrameAsync();
        var response = JsonSerializer.Deserialize<JsonRpcResponseEnvelope>(frame!, InspectorJson.Options);

        Assert.Equal(-32600, response!.Error!.Code);
        await run;
    }

    [Fact]
    public async Task Failed_Authenticate_Should_Close_The_Connection()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (_, _) => Task.FromResult<object?>(null),
            authenticator: (_, _) => throw new InspectorRpcException(InspectorErrorCode.Unauthenticated, "Bad token."));
        var run = connection.RunAsync(CancellationToken.None);

        var response = await CallAsync(clientSide, "authenticate", new { token = "wrong" });
        Assert.Equal((int)InspectorErrorCode.Unauthenticated, response!.Error!.Code);

        await run;
        var afterClose = await new FrameReader(clientSide, () => 1024).ReadFrameAsync();
        Assert.Null(afterClose);
    }

    [Fact]
    public async Task Pre_Auth_Handler_Exception_Should_Not_Leak_Details()
    {
        var (serverSide, clientSide) = CreateDuplexPair();
        var connection = new JsonRpcConnection(serverSide,
            (_, _) => Task.FromResult<object?>(null),
            authenticator: (_, _) => throw new InvalidOperationException("secret C:\\path\\to\\token.json"));
        var run = connection.RunAsync(CancellationToken.None);

        var response = await CallAsync(clientSide, "authenticate", new { token = "x" });

        Assert.NotNull(response!.Error);
        Assert.DoesNotContain("secret", response.Error!.Message);
        Assert.DoesNotContain("token.json", response.Error.Message);

        await run;
    }

    /// <summary>Test-side view of a response; Result stays raw JSON for flexible assertions.</summary>
    public sealed record JsonRpcResponseEnvelope(JsonElement? Id, JsonElement? Result, ErrorEnvelope? Error);

    /// <summary>Read always faults with the given exception; writes are swallowed.</summary>
    private sealed class ThrowOnReadStream(Exception exception) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => ValueTask.FromException<int>(exception);

        public override int Read(byte[] buffer, int offset, int count) => throw exception;

        public override void Write(byte[] buffer, int offset, int count)
        {
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>Pass-through stream that records whether Dispose was called.</summary>
    private sealed class DisposeTrackingStream(Stream inner) : Stream
    {
        public bool Disposed { get; private set; }

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => inner.ReadAsync(buffer, cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
        public override void Flush() => inner.Flush();

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>Test-side view of a JSON-RPC error object.</summary>
    public sealed record ErrorEnvelope(int Code, string Message, JsonElement? Data);

    /// <summary>One-directional in-memory pipe with blocking reads (like a real pipe, not MemoryStream).</summary>
    private sealed class BlockingPipeStream : Stream
    {
        private readonly SemaphoreSlim _available = new(0);
        private readonly Queue<byte[]> _chunks = new();
        private readonly object _gate = new();
        private byte[]? _current;
        private int _currentOffset;
        private bool _completed;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            lock (_gate)
            {
                _chunks.Enqueue(buffer.AsSpan(offset, count).ToArray());
            }

            _available.Release();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            while (true)
            {
                lock (_gate)
                {
                    if (_current is null && _chunks.Count > 0)
                    {
                        _current = _chunks.Dequeue();
                        _currentOffset = 0;
                    }

                    if (_current is not null)
                    {
                        var n = Math.Min(buffer.Length, _current.Length - _currentOffset);
                        _current.AsSpan(_currentOffset, n).CopyTo(buffer.Span);
                        _currentOffset += n;
                        if (_currentOffset == _current.Length)
                        {
                            _current = null;
                        }

                        return n;
                    }

                    if (_completed)
                    {
                        return 0;
                    }
                }

                await _available.WaitAsync(cancellationToken);
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
            => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        protected override void Dispose(bool disposing)
        {
            lock (_gate)
            {
                _completed = true;
            }

            _available.Release();
            base.Dispose(disposing);
        }

        public void Complete() => Dispose();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>Duplex view over two one-directional pipes.</summary>
    private sealed class DuplexStream(BlockingPipeStream readSide, BlockingPipeStream writeSide) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => readSide.ReadAsync(buffer, cancellationToken);

        public override int Read(byte[] buffer, int offset, int count)
            => readSide.Read(buffer, offset, count);

        public override void Write(byte[] buffer, int offset, int count)
            => writeSide.Write(buffer, offset, count);

        public override void Flush() => writeSide.Flush();

        protected override void Dispose(bool disposing)
        {
            // Closing one duplex end completes the direction the peer reads from.
            writeSide.Complete();
            base.Dispose(disposing);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
