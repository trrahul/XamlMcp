// Stdio MCP host (design §5.4, amendment A1): a stateless dotnet-tool process that talks MCP to
// the AI client on stdio and JSON-RPC over a named pipe to exactly one attached agent at a time
// (XamlMcp.Server.AgentSession). Logging goes to stderr only - stdout is the MCP transport.

using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using XamlMcp.Server;
using XamlMcp.Server.Tools;

var serverVersion = Assembly.GetExecutingAssembly()
    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services.AddSingleton<AgentSession>();
builder.Services
    .AddMcpServer(options => options.ServerInfo = new Implementation { Name = "XamlMcp", Version = serverVersion })
    .WithStdioServerTransport()
    .WithTools<AppTools>()
    .WithTools<InspectionTools>()
    .WithTools<InteractionTools>();

await builder.Build().RunAsync();
