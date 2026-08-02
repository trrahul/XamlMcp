using ModelContextProtocol.Client;
using System.Text.Json;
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
            await AttachWhenDiscoverableAsync();
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    private async Task AttachWhenDiscoverableAsync()
    {
        var host = _host ?? throw new InvalidOperationException("The WPF sample is not running.");
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        string lastApps = "";
        while (DateTime.UtcNow < deadline)
        {
            if (host.Process.HasExited)
            {
                throw new InvalidOperationException(
                    $"The WPF sample exited with code {host.Process.ExitCode} before discovery.");
            }

            lastApps = await CallText(Client, "list-apps");
            using var document = JsonDocument.Parse(lastApps);
            var match = document.RootElement.GetProperty("apps").EnumerateArray()
                .FirstOrDefault(app => app.TryGetProperty("pid", out var pid)
                    && pid.GetInt32() == host.Process.Id);
            if (match.ValueKind != JsonValueKind.Undefined)
            {
                await CallText(Client, "attach", new()
                {
                    ["instanceId"] = match.GetProperty("instanceId").GetString(),
                });
                return;
            }
            await Task.Delay(100);
        }

        throw new TimeoutException(
            $"The WPF sample pid {host.Process.Id} was not discoverable. Last list-apps: {lastApps}");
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
