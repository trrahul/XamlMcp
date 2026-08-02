using System.ComponentModel;
using System.Text.Json;
using System.Text.RegularExpressions;
using XamlMcp.Server.Cli;
using XamlMcp.Server.Processes;

namespace XamlMcp.Server.Init;

internal sealed class InitCommand : ICommandHandler
{
    private static readonly Regex s_packageVersion = new(
        @"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$",
        RegexOptions.CultureInvariant);

    private readonly string _selectedVersion;
    private readonly IProcessRunner _processes;

    public InitCommand(string serverVersion, IProcessRunner processes)
        : this(serverVersion, processes, FindInventory())
    {
    }

    internal InitCommand(string serverVersion, IProcessRunner processes, string? inventoryPath)
    {
        _processes = processes;
        _selectedVersion = inventoryPath is null
            ? PackageVersion(serverVersion)
            : ReadInventoryVersion(inventoryPath);
        if (!s_packageVersion.IsMatch(_selectedVersion))
        {
            throw new InvalidOperationException("The selected XamlMcp package version is invalid.");
        }
    }

    public async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        string? client = null;
        string? scope = null;
        string? requestedVersion = null;
        var transport = "dnx";
        var dryRun = false;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--client" when index + 1 < args.Length:
                    client = args[++index];
                    break;
                case "--scope" when index + 1 < args.Length:
                    scope = args[++index];
                    break;
                case "--transport" when index + 1 < args.Length:
                    transport = args[++index];
                    break;
                case "--version" when index + 1 < args.Length:
                    requestedVersion = args[++index];
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                default:
                    await error.WriteLineAsync($"unknown option '{args[index]}'").ConfigureAwait(false);
                    return ExitCodes.Usage;
            }
        }

        if (client is not ("claude" or "codex") || scope is not ("project" or "user")
            || transport is not ("dnx" or "global"))
        {
            await WriteUsageAsync(error).ConfigureAwait(false);
            return ExitCodes.Usage;
        }
        if (client == "codex" && scope == "project")
        {
            await error.WriteLineAsync(
                "Codex CLI does not expose project scope for 'mcp add'; use --scope user or configure trusted-project .codex/config.toml explicitly.")
                .ConfigureAwait(false);
            return ExitCodes.Usage;
        }
        if (requestedVersion is not null && transport == "global")
        {
            await error.WriteLineAsync("--version is valid only with --transport dnx.")
                .ConfigureAwait(false);
            return ExitCodes.Usage;
        }
        if (requestedVersion is not null
            && !string.Equals(requestedVersion, _selectedVersion, StringComparison.Ordinal))
        {
            await error.WriteLineAsync(
                $"Requested version must match the selected XamlMcp package version {_selectedVersion}.")
                .ConfigureAwait(false);
            return ExitCodes.Usage;
        }

        var server = transport == "dnx"
            ? new[] { "dnx", $"XamlMcp.Server@{_selectedVersion}" }
            : new[] { "xamlmcp" };
        var arguments = client == "claude"
            ? new[] { "mcp", "add", "--scope", scope, "xamlmcp", "--" }.Concat(server).ToArray()
            : new[] { "mcp", "add", "xamlmcp", "--" }.Concat(server).ToArray();

        if (dryRun)
        {
            await output.WriteLineAsync(client + " " + string.Join(' ', arguments)).ConfigureAwait(false);
            return ExitCodes.Success;
        }

        try
        {
            var result = await _processes.RunAsync(
                new ProcessSpec(client, arguments), cancellationToken).ConfigureAwait(false);
            if (result.ExitCode == 0)
            {
                await output.WriteLineAsync("Registered XamlMcp.").ConfigureAwait(false);
                return ExitCodes.Success;
            }
            await error.WriteLineAsync(string.IsNullOrWhiteSpace(result.StandardError)
                ? $"{client} exited with code {result.ExitCode}."
                : result.StandardError.Trim()).ConfigureAwait(false);
            return ExitCodes.Failure;
        }
        catch (Win32Exception)
        {
            await error.WriteLineAsync($"'{client}' was not found. Install that client and retry.")
                .ConfigureAwait(false);
            return ExitCodes.Failure;
        }
    }

    private static Task WriteUsageAsync(TextWriter error)
        => error.WriteLineAsync(
            "usage: xamlmcp init --client claude|codex --scope project|user [--transport dnx|global] [--version <version>] [--dry-run]");

    private static string? FindInventory()
    {
        foreach (var start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            var directory = new DirectoryInfo(start);
            while (directory is not null)
            {
                var candidate = Path.Combine(directory.FullName, "eng", "release-packages.json");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
                directory = directory.Parent;
            }
        }
        return null;
    }

    private static string ReadInventoryVersion(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("candidateVersion").GetString()
            ?? throw new InvalidDataException("Release inventory has no candidateVersion.");
    }

    private static string PackageVersion(string informationalVersion)
    {
        var metadata = informationalVersion.IndexOf('+');
        return metadata < 0 ? informationalVersion : informationalVersion[..metadata];
    }
}
