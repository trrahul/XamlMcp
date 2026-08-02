using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using XamlMcp.Driver.Contracts;
using XamlMcp.Server.Android;
using XamlMcp.Server.Catalog;
using XamlMcp.Server.Tools;

namespace XamlMcp.Server.Cli;

internal sealed class McpHostRunner(string version) : ICommandHandler
{
    public async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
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
            .AddMcpServer(options => options.ServerInfo = new Implementation
            {
                Name = "XamlMcp",
                Version = version,
            })
            .WithStdioServerTransport()
            .WithTools<AppTools>()
            .WithTools<InspectionTools>()
            .WithTools<InteractionTools>();

        if (driverHost.Enabled)
        {
            mcp.WithTools<DriverTools>();
        }

        await builder.Build().RunAsync(cancellationToken).ConfigureAwait(false);
        return ExitCodes.Success;
    }
}
