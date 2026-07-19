using System.Reflection;
using System.Text.Json;
using System.Threading.Channels;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Server;
using XamlMcp.Server.Transport;
using Xunit;

namespace XamlMcp.Tests.Mcp.Transport;

public sealed class AgentClientStreamTests
{
    [Fact]
    public async Task A_Connector_Stream_Should_Authenticate_And_Return_Capabilities()
    {
        var (clientStream, agentStream) = MemoryDuplexStream.CreatePair();
        await using var connector = new TestConnector(clientStream);
        using var stopping = new CancellationTokenSource();
        var capabilities = McpTestSupport.SampleCapabilities();
        var agent = RunAgentAsync(agentStream, "secret", capabilities, stopping.Token);

        await using var client = await AgentClient.ConnectAsync(
            connector,
            token: "secret",
            sanitizedDisplayName: "test agent");

        Assert.Equal(capabilities.Product, client.Capabilities.Product);
        Assert.Equal(capabilities.ProtocolVersion, client.Capabilities.ProtocolVersion);
        Assert.Equal(capabilities.FrameworkId, client.Capabilities.FrameworkId);
        Assert.Equal(capabilities.Tools, client.Capabilities.Tools);
        stopping.Cancel();
        await agent;
    }

    [Fact]
    public void AgentClient_Should_Not_Retain_A_NamedPipeClientStream_Field()
    {
        var fields = typeof(AgentClient).GetFields(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        Assert.DoesNotContain(fields, field =>
            field.FieldType.FullName == "System.IO.Pipes.NamedPipeClientStream");
        Assert.Contains(fields, field => typeof(Stream).IsAssignableFrom(field.FieldType));
    }

    private static async Task RunAgentAsync(
        Stream stream,
        string token,
        CapabilitiesDto capabilities,
        CancellationToken cancellationToken)
    {
        JsonRpcConnection? connection = null;
        connection = new JsonRpcConnection(
            stream,
            (request, _) =>
            {
                if (request.Method != JsonRpcConnection.AuthenticateMethod)
                {
                    throw new InspectorRpcException(
                        InspectorErrorCode.MethodNotFound,
                        $"Unknown method '{request.Method}'.");
                }

                var authentication = request.Params?.Deserialize<AuthenticateRequest>(InspectorJson.Options);
                if (authentication?.Token != token)
                {
                    throw new InspectorRpcException(
                        InspectorErrorCode.Unauthenticated,
                        "Invalid token.");
                }

                connection!.IsAuthenticated = true;
                return Task.FromResult<object?>(new AuthenticateResult(capabilities));
            },
            leaveOpen: true);

        await connection.RunAsync(cancellationToken);
    }

    private sealed class TestConnector(Stream stream) : IAgentConnector, IAsyncDisposable
    {
        private readonly Stream _stream = stream;

        public string Kind => "memory";

        public bool IsLocalWindowsProcess => false;

        public ValueTask<Stream> ConnectAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(_stream);
        }

        public ValueTask DisposeAsync() => _stream.DisposeAsync();
    }

    private sealed class MemoryDuplexStream(
        Channel<byte[]> incoming,
        Channel<byte[]> outgoing) : Stream
    {
        private readonly Channel<byte[]> _incoming = incoming;
        private readonly Channel<byte[]> _outgoing = outgoing;
        private byte[]? _current;
        private int _offset;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public static (Stream Client, Stream Agent) CreatePair()
        {
            var clientToAgent = Channel.CreateUnbounded<byte[]>();
            var agentToClient = Channel.CreateUnbounded<byte[]>();
            return (
                new MemoryDuplexStream(agentToClient, clientToAgent),
                new MemoryDuplexStream(clientToAgent, agentToClient));
        }

        public override void Flush()
        {
        }

        public override Task FlushAsync(CancellationToken cancellationToken)
            => Task.CompletedTask;

        public override int Read(byte[] buffer, int offset, int count)
            => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            if (_current is null || _offset == _current.Length)
            {
                if (!await _incoming.Reader.WaitToReadAsync(cancellationToken))
                {
                    return 0;
                }

                if (!_incoming.Reader.TryRead(out _current))
                {
                    return 0;
                }

                _offset = 0;
            }

            var count = Math.Min(buffer.Length, _current.Length - _offset);
            _current.AsMemory(_offset, count).CopyTo(buffer);
            _offset += count;
            return count;
        }

        public override void Write(byte[] buffer, int offset, int count)
            => WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return _outgoing.Writer.WriteAsync(buffer.ToArray(), cancellationToken);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _outgoing.Writer.TryComplete();
            }

            base.Dispose(disposing);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
