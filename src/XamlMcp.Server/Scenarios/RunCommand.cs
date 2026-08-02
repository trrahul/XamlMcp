using System.Reflection;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using XamlMcp.Protocol;
using XamlMcp.Server.Cli;

namespace XamlMcp.Server.Scenarios;

internal sealed class RunCommand : ICommandHandler
{
    public async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        if (args.Length == 0 || args[0].StartsWith("-", StringComparison.Ordinal))
        {
            await error.WriteLineAsync("usage: xamlmcp run <scenario.json> (--pid <pid>|--instance <id>) [--output <report.json>] [--artifacts <directory>]")
                .ConfigureAwait(false);
            return ExitCodes.Usage;
        }

        var scenarioPath = Path.GetFullPath(args[0]);
        int? pid = null;
        string? instanceId = null;
        string? outputPath = null;
        string? artifactDirectory = null;
        for (var index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--pid" when index + 1 < args.Length && int.TryParse(args[++index], out var parsedPid):
                    pid = parsedPid;
                    break;
                case "--instance" when index + 1 < args.Length:
                    instanceId = args[++index];
                    break;
                case "--output" when index + 1 < args.Length:
                    outputPath = Path.GetFullPath(args[++index]);
                    break;
                case "--artifacts" when index + 1 < args.Length:
                    artifactDirectory = Path.GetFullPath(args[++index]);
                    break;
                default:
                    await error.WriteLineAsync($"unknown option '{args[index]}'").ConfigureAwait(false);
                    return ExitCodes.Usage;
            }
        }
        if ((pid is null) == (instanceId is null))
        {
            await error.WriteLineAsync("run requires exactly one of --pid or --instance").ConfigureAwait(false);
            return ExitCodes.Usage;
        }

        ScenarioDocument document;
        try
        {
            document = JsonSerializer.Deserialize<ScenarioDocument>(
                await File.ReadAllTextAsync(scenarioPath, cancellationToken).ConfigureAwait(false),
                InspectorJson.Options)
                ?? throw new JsonException("Scenario document is null.");
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            await error.WriteLineAsync($"scenario could not be read: {exception.Message}").ConfigureAwait(false);
            return ExitCodes.Usage;
        }

        var serverDll = Assembly.GetEntryAssembly()?.Location
            ?? throw new InvalidOperationException("The server entry assembly has no location.");
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "xamlmcp-scenario",
            Command = "dotnet",
            Arguments = [serverDll],
            EnvironmentVariables = new Dictionary<string, string?>
            {
                ["XAML_MCP_DIR"] = Environment.GetEnvironmentVariable("XAML_MCP_DIR"),
            },
        });

        await using var client = await McpClient.CreateAsync(transport, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var attach = await client.CallToolAsync(
            "attach",
            pid is { } selectedPid
                ? new Dictionary<string, object?> { ["pid"] = selectedPid }
                : new Dictionary<string, object?> { ["instanceId"] = instanceId },
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (attach.IsError == true)
        {
            await error.WriteLineAsync(string.Join(
                Environment.NewLine,
                attach.Content.OfType<TextContentBlock>().Select(block => block.Text))).ConfigureAwait(false);
            return ExitCodes.Connection;
        }

        artifactDirectory ??= Path.Combine(
            Environment.CurrentDirectory,
            "artifacts",
            "scenarios",
            DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        var report = await new ScenarioRunner(new McpScenarioToolClient(client), artifactDirectory)
            .ExecuteAsync(document, cancellationToken).ConfigureAwait(false);
        var reportJson = JsonSerializer.Serialize(report, InspectorJson.Options);
        if (outputPath is null)
        {
            await output.WriteLineAsync(reportJson).ConfigureAwait(false);
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            await File.WriteAllTextAsync(outputPath, reportJson, cancellationToken).ConfigureAwait(false);
            await output.WriteLineAsync(outputPath).ConfigureAwait(false);
        }
        return report.Succeeded ? ExitCodes.Success : ExitCodes.ScenarioFailed;
    }
}
