using System.IO;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace XamlMcp.PackageConsumerSupport;

public sealed class PackagedServerMcp : IAsyncDisposable
{
    private readonly McpClient _client;

    private PackagedServerMcp(McpClient client)
    {
        _client = client;
    }

    public static async Task<PackagedServerMcp> CreateAsync(
        string? discoveryDirectory,
        IReadOnlyList<string>? serverArguments = null)
    {
        var feed = RequireEnvironment("XAMLMCP_PACKAGE_FEED");
        var version = RequireEnvironment("XAMLMCP_PACKAGE_VERSION");
        var config = RequireEnvironment("XAMLMCP_PACKAGE_NUGET_CONFIG");
        if (!Directory.Exists(feed))
        {
            throw new DirectoryNotFoundException($"Package feed does not exist: {feed}");
        }
        if (!File.Exists(config))
        {
            throw new FileNotFoundException("Package NuGet config does not exist.", config);
        }

        serverArguments ??= [];
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "xamlmcp-package-consumer",
            // Launch dotnet directly instead of the Windows dnx.cmd shim. The MCP transport
            // can then own and stop the real process tree rather than orphaning the dnx host.
            Command = "dotnet",
            Arguments =
            [
                "dnx",
                $"XamlMcp.Server@{version}",
                "--configfile", config,
                ..serverArguments,
            ],
            EnvironmentVariables = new Dictionary<string, string?>
            {
                ["XAML_MCP_DIR"] = discoveryDirectory,
            },
        });
        return new PackagedServerMcp(await McpClient.CreateAsync(transport));
    }

    public async Task<CallToolResult> CallAsync(
        string tool,
        IReadOnlyDictionary<string, object?>? arguments = null)
        => await _client.CallToolAsync(tool, arguments);

    public async Task<string> CallTextAsync(
        string tool,
        IReadOnlyDictionary<string, object?>? arguments = null)
    {
        var result = await CallAsync(tool, arguments);
        if (result.IsError == true)
        {
            throw new InvalidOperationException(
                $"{tool} failed: {string.Join(Environment.NewLine,
                    result.Content.OfType<TextContentBlock>().Select(block => block.Text))}");
        }
        return string.Join(
            Environment.NewLine,
            result.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            // Stdio transports may terminate the server after a bounded wait. Explicitly detach
            // first so external resources such as ADB forwards are released deterministically.
            await _client.CallToolAsync("detach");
        }
        catch (Exception)
        {
            // Disposal must still stop the package process if initialization or transport failed.
        }
        await _client.DisposeAsync();
    }

    private static string RequireEnvironment(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"{name} is required.")
            : value;
    }
}
