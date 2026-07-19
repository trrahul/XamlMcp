using System.IO.Pipes;
using System.Text.Json;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.Framing;
using XamlMcp.Protocol.JsonRpc;

namespace M14.WinUI.Spikes.Cases;

internal sealed class HostingBoundaryCase : ISpikeCase
{
    public string Id => "hosting-boundary";

    public async Task RunAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var hostingReferences = typeof(DesktopAgentServer).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .ToArray();
        SpikeAssert.True(hostingReferences.Contains("XamlMcp.Protocol"), "Hosting lost its protocol dependency.");
        SpikeAssert.True(!hostingReferences.Any(name => name.StartsWith("Microsoft.UI.Xaml", StringComparison.Ordinal) ||
            name.StartsWith("Avalonia", StringComparison.Ordinal) || name.StartsWith("Presentation", StringComparison.Ordinal)),
            "Framework-neutral Hosting references a UI framework.");

        var discovery = Path.Combine(Path.GetTempPath(), $"xamlmcp-m14-{Guid.NewGuid():N}");
        Directory.CreateDirectory(discovery);
        try
        {
            await using var server = DesktopAgentServer.Start(
                new FakeWinUiEndpoint(),
                new DesktopAgentServerOptions { DiscoveryDirectory = discovery });
            using var client = new NamedPipeClientStream(
                ".", server.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(5000, cancellationToken);

            var auth = await CallAsync(client, "authenticate", new { token = server.Token }, 1, cancellationToken);
            SpikeAssert.True(auth.GetProperty("result").GetProperty("capabilities")
                .GetProperty("frameworkId").GetString() == "winui", "Authentication returned the wrong framework.");
            var capabilities = await CallAsync(client, "getCapabilities", null, 2, cancellationToken);
            SpikeAssert.True(capabilities.GetProperty("result").GetProperty("tools")
                .GetProperty("tree").GetBoolean(), "Named-pipe endpoint lost WinUI capabilities.");
        }
        finally
        {
            if (Directory.Exists(discovery))
            {
                Directory.Delete(discovery, recursive: true);
            }
        }
    }

    private static async Task<JsonElement> CallAsync(
        Stream stream,
        string method,
        object? parameters,
        int id,
        CancellationToken cancellationToken)
    {
        await new FrameWriter(stream).WriteFrameAsync(
            JsonSerializer.SerializeToUtf8Bytes(
                new { jsonrpc = "2.0", id, method, @params = parameters },
                InspectorJson.Options),
            cancellationToken);
        var frame = await new FrameReader(stream, () => 1024 * 1024).ReadFrameAsync(cancellationToken)
            ?? throw new InvalidOperationException("Named-pipe host closed before responding.");
        return JsonSerializer.Deserialize<JsonElement>(frame, InspectorJson.Options);
    }

    private sealed class FakeWinUiEndpoint : IAgentEndpoint
    {
        private static readonly CapabilitiesDto Capabilities = new(
            "XamlMcp.WinUI.Research",
            "0.0.0",
            ProtocolInfo.ProtocolVersion,
            "winui",
            "3.0.0.0",
            new Dictionary<string, bool> { ["tree"] = true, ["input"] = false });

        public CapabilitiesDto BuildCapabilities() => Capabilities;

        public Task<object?> HandleAsync(JsonRpcRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return request.Method == "getCapabilities"
                ? Task.FromResult<object?>(Capabilities)
                : throw new InspectorRpcException(InspectorErrorCode.MethodNotFound, $"Unknown method '{request.Method}'.");
        }
    }
}
