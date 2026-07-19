using System.Diagnostics;
using ModelContextProtocol.Client;
using XamlMcp.Tests.Mcp;
using Xunit;
using static XamlMcp.Tests.Mcp.LiveMcpSupport;

namespace XamlMcp.Tests.EndToEnd;

/// <summary>One SampleApp (headless) + one MCP server + one attach, shared by the matrix suite.</summary>
public sealed class SampleAppFixture : IAsyncLifetime
{
    private TempDiscoveryDirectory? _discovery;
    private Process? _app;

    public McpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _discovery = new TempDiscoveryDirectory();
        var repoRoot = LocateRepoRoot();
        var appDll = BuildOutputPath(repoRoot, "samples", "SampleApp", "SampleApp.dll");
        var serverDll = BuildOutputPath(repoRoot, "src", "XamlMcp.Server", "XamlMcp.Server.dll");

        var startInfo = new ProcessStartInfo("dotnet", $"\"{appDll}\" --headless")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.Environment["XAML_MCP"] = "1";
        startInfo.Environment["XAML_MCP_DIR"] = _discovery.Path;
        // A failure below must not leak the child process or the discovery directory - xunit
        // never calls DisposeAsync when InitializeAsync throws.
        try
        {
            _app = Process.Start(startInfo)
                ?? throw new InvalidOperationException("SampleApp failed to start.");
            // Drain the redirected pipes: this process lives for the whole collection, and a full
            // ~4KB stdout pipe would block its UI thread into cascading RPC timeouts.
            _app.BeginOutputReadLine();
            _app.BeginErrorReadLine();
            await PollForFileAsync(Path.Combine(_discovery.Path, $"{_app.Id}.json"), TimeSpan.FromSeconds(15));

            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "xamlmcp-matrix",
                Command = "dotnet",
                Arguments = [serverDll],
                EnvironmentVariables = new Dictionary<string, string?> { ["XAML_MCP_DIR"] = _discovery.Path },
            });
            Client = await McpClient.CreateAsync(transport);
            await CallText(Client, "attach", new() { ["pid"] = _app.Id });
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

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
            try
            {
                _app?.Kill(entireProcessTree: true);
                _app?.WaitForExit(5000);
            }
            catch (InvalidOperationException)
            {
                // Already exited.
            }
            finally
            {
                _app?.Dispose();
                _discovery?.Dispose();
            }
        }
    }
}

/// <summary>The matrix suite shares one booted SampleApp; xunit serializes tests in a collection.</summary>
[CollectionDefinition("sample-app-matrix")]
public sealed class SampleAppMatrixCollection : ICollectionFixture<SampleAppFixture>;
