// Stdio MCP host: talks MCP to the AI client on stdio, JSON-RPC to one attached agent over a
// named pipe. Logging goes to stderr only - stdout is the MCP transport.

using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using XamlMcp.Driver.Contracts;
using XamlMcp.Server;
using XamlMcp.Server.Android;
using XamlMcp.Server.Catalog;
using XamlMcp.Server.Tools;

var serverVersion = Assembly.GetExecutingAssembly()
    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

var driverHost = DriverHostFactory.Create(
    DriverHostFactory.ParseEnableDriver(args),
    DriverHostFactory.ParseFileRoots(args));
var androidOptions = AndroidServerOptions.Parse(args);

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services.AddSingleton<IDriverHost>(driverHost);
builder.Services.AddSingleton<AgentSession>(_ =>
{
    var sources = new List<IAgentCatalogSource>
    {
        new DesktopDiscoveryCatalogSource(directoryOverride: null),
    };
    if (androidOptions.Enabled)
    {
        sources.Add(new AndroidAdbCatalogSource(new AdbClient(), androidOptions));
    }
    return new AgentSession(new CompositeAgentCatalog(sources), driverHost);
});
var mcp = builder.Services
    .AddMcpServer(options => options.ServerInfo = new Implementation { Name = "XamlMcp", Version = serverVersion })
    .WithStdioServerTransport()
    .WithTools<AppTools>()
    .WithTools<InspectionTools>()
    .WithTools<InteractionTools>();

// Driver tools are statically advertised only when --enable-driver produced a live driver;
// per-call failures stay typed errors, never tool-list changes (design §Capabilities).
if (driverHost.Enabled)
{
    mcp.WithTools<DriverTools>();
}

await builder.Build().RunAsync();
