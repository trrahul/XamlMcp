using ModelContextProtocol.Client;
using Xunit;
using static XamlMcp.Wpf.Tests.Live.LiveWpfMcpTests;

namespace XamlMcp.Wpf.Tests.Live;

/// <summary>Hosts one hidden WpfSampleApp and a real MCP server, shared across the collection's tests.</summary>
public sealed class WpfSampleMcpFixture : IAsyncLifetime
{
    private WpfProcessFixture? _host;

    public McpClient Client { get; private set; } = null!;
    public int ProcessId => _host?.Process.Id
        ?? throw new InvalidOperationException("The WPF sample is not running.");
    public IReadOnlyList<string> SensitiveValues => _host is null
        ? []
        : [_host.Instance.Token, _host.Instance.PipeName, _host.DiscoveryDirectory];

    public async Task InitializeAsync()
    {
        try
        {
            _host = await WpfProcessFixture.StartSampleAsync();
            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "xamlmcp-wpf-matrix",
                Command = "dotnet",
                Arguments = [WpfProcessFixture.ServerOutputPath()],
                EnvironmentVariables = new Dictionary<string, string?>
                {
                    ["XAML_MCP_DIR"] = _host.DiscoveryDirectory,
                },
            });
            Client = await McpClient.CreateAsync(transport);
            await CallText(Client, "attach", new() { ["pid"] = _host.Process.Id });
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        if (Client is not null)
        {
            await Client.DisposeAsync();
        }
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }
}

/// <summary>Serializes tests that share the one mutable sample process.</summary>
[CollectionDefinition("wpf-sample-matrix")]
public sealed class WpfSampleMatrixCollection : ICollectionFixture<WpfSampleMcpFixture>;
