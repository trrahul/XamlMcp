using System.Reflection;
using XamlMcp.Server.Diagnostics;
using XamlMcp.Server.Init;
using XamlMcp.Server.Processes;
using XamlMcp.Server.Scenarios;

namespace XamlMcp.Server.Cli;

internal interface ICommandHandler
{
    Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken);
}

internal static class ExitCodes
{
    public const int Success = 0;
    public const int Failure = 1;
    public const int Usage = 2;
    public const int Connection = 3;
    public const int ScenarioFailed = 4;
}

internal sealed class ServerApplication(
    string version,
    IReadOnlyDictionary<ServerCommandKind, ICommandHandler> handlers)
{
    public static ServerApplication CreateDefault()
    {
        var version = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? "0.0.0";
        return new ServerApplication(version, new Dictionary<ServerCommandKind, ICommandHandler>
        {
            [ServerCommandKind.Serve] = new McpHostRunner(version),
            [ServerCommandKind.Check] = new DiagnosticsCommand(version, directoryOverride: null),
            [ServerCommandKind.Init] = new InitCommand(version, new ProcessRunner()),
            [ServerCommandKind.Run] = new RunCommand(),
        });
    }

    public async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        ServerCommandInvocation invocation;
        try
        {
            invocation = CommandLine.Parse(args);
        }
        catch (ArgumentException exception)
        {
            await error.WriteLineAsync(exception.Message).ConfigureAwait(false);
            return ExitCodes.Usage;
        }

        if (invocation.Kind == ServerCommandKind.Version)
        {
            await output.WriteLineAsync(version).ConfigureAwait(false);
            return ExitCodes.Success;
        }
        if (invocation.Kind == ServerCommandKind.Help)
        {
            await output.WriteLineAsync("xamlmcp [serve|check|init|run] [options]").ConfigureAwait(false);
            return ExitCodes.Success;
        }
        if (!handlers.TryGetValue(invocation.Kind, out var handler))
        {
            await error.WriteLineAsync($"command '{invocation.Kind.ToString().ToLowerInvariant()}' is unavailable").ConfigureAwait(false);
            return ExitCodes.Usage;
        }

        return await handler.RunAsync(
            invocation.Arguments, output, error, cancellationToken).ConfigureAwait(false);
    }
}
