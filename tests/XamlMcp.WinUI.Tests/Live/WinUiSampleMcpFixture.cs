using System.Collections.Concurrent;
using System.Text.Json;
using ModelContextProtocol.Client;
using Xunit;

namespace XamlMcp.WinUI.Tests.Live;

public sealed class WinUiSampleMcpFixture : IAsyncLifetime
{
    public const string CollectionName = "winui-sample-matrix";

    private WinUiProcessFixture? _host;

    public McpClient Client { get; private set; } = null!;
    public JsonElement Capabilities { get; private set; }
    public int ProcessId => _host?.Process.Id
        ?? throw new InvalidOperationException("The WinUI sample has not started.");

    public async Task InitializeAsync()
    {
        var serverErrors = new ConcurrentQueue<string>();
        try
        {
            _host = await WinUiProcessFixture.StartSampleAsync();
            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "xamlmcp-winui-sample",
                Command = "dotnet",
                Arguments = [WinUiProcessFixture.ServerOutputPath()],
                EnvironmentVariables = new Dictionary<string, string?>
                {
                    ["XAML_MCP_DIR"] = _host.DiscoveryDirectory,
                },
                StandardErrorLines = line => serverErrors.Enqueue(line),
            });
            Client = await McpClient.CreateAsync(transport);
            Capabilities = JsonDocument.Parse(await LiveWinUiMcpTests.CallText(
                Client, "attach", new() { ["pid"] = _host.Process.Id })).RootElement.Clone();
        }
        catch (Exception exception)
        {
            var sampleDiagnostics = _host is null
                ? "Sample process was not created."
                : $"Sample exited: {_host.Process.HasExited}.{Environment.NewLine}" +
                  $"Sample stdout:{Environment.NewLine}{_host.StandardOutput}{Environment.NewLine}" +
                  $"Sample stderr:{Environment.NewLine}{_host.StandardError}";
            await DisposeAsync();
            throw new InvalidOperationException(
                $"WinUI sample MCP startup failed. Server stderr:{Environment.NewLine}" +
                string.Join(Environment.NewLine, serverErrors) + Environment.NewLine + sampleDiagnostics,
                exception);
        }
    }

    public async Task<JsonElement> TreeAsync()
        => JsonDocument.Parse(await LiveWinUiMcpTests.CallText(Client, "tree"))
            .RootElement.Clone();

    public async Task DisposeAsync()
    {
        try
        {
            if (Client is not null)
            {
                await Client.DisposeAsync();
            }
        }
        finally
        {
            if (_host is not null)
            {
                await _host.DisposeAsync();
            }
        }
    }
}

[CollectionDefinition(WinUiSampleMcpFixture.CollectionName)]
public sealed class WinUiSampleMcpCollection : ICollectionFixture<WinUiSampleMcpFixture>;
