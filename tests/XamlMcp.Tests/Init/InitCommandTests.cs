using XamlMcp.Server.Init;
using XamlMcp.Server.Processes;
using Xunit;

namespace XamlMcp.Tests.Init;

public sealed class InitCommandTests
{
    [Fact]
    public async Task Codex_Dnx_Should_Use_The_Running_Package_Version_Without_A_Shell()
    {
        var runner = new RecordingRunner();
        var command = new InitCommand("1.0.0-preview.3", runner);

        var exitCode = await command.RunAsync(
            ["--client", "codex", "--scope", "user"],
            TextWriter.Null,
            TextWriter.Null,
            default);

        Assert.Equal(0, exitCode);
        var call = Assert.Single(runner.Calls);
        Assert.Equal("codex", call.FileName);
        Assert.Equal(
            ["mcp", "add", "xamlmcp", "--", "dnx", "XamlMcp.Server@1.0.0-preview.3"],
            call.Arguments);
        Assert.False(call.UseShellExecute);
    }

    [Fact]
    public async Task Dry_Run_Should_Not_Start_A_Process()
    {
        var runner = new RecordingRunner();
        var output = new StringWriter();
        var command = new InitCommand("1.0.0-preview.3", runner);

        var exitCode = await command.RunAsync(
            ["--client", "claude", "--scope", "project", "--dry-run"],
            output,
            TextWriter.Null,
            default);

        Assert.Equal(0, exitCode);
        Assert.Empty(runner.Calls);
        Assert.Contains("claude mcp add --scope project", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Checkout_Inventory_Should_Supply_The_Default_Dnx_Version()
    {
        using var directory = new TempDirectory();
        var inventory = Path.Combine(directory.Path, "release-packages.json");
        await File.WriteAllTextAsync(inventory, """{"candidateVersion":"1.2.3-preview.4"}""");
        var runner = new RecordingRunner();
        var command = new InitCommand("0.1.0-dev+commit", runner, inventory);

        var exitCode = await command.RunAsync(
            ["--client", "codex", "--scope", "user"],
            TextWriter.Null,
            TextWriter.Null,
            default);

        Assert.Equal(0, exitCode);
        Assert.Equal("XamlMcp.Server@1.2.3-preview.4", Assert.Single(runner.Calls).Arguments[^1]);
    }

    [Fact]
    public async Task Requested_Dnx_Version_Should_Have_To_Match_The_Selected_Package()
    {
        var runner = new RecordingRunner();
        var error = new StringWriter();
        var command = new InitCommand("1.0.0-preview.3", runner, inventoryPath: null);

        var exitCode = await command.RunAsync(
            ["--client", "codex", "--scope", "user", "--version", "1.0.0-preview.1"],
            TextWriter.Null,
            error,
            default);

        Assert.Equal(2, exitCode);
        Assert.Empty(runner.Calls);
        Assert.Contains("must match", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Codex_Project_Scope_Should_Be_Refused_Because_The_Cli_Has_No_Scope_Option()
    {
        var runner = new RecordingRunner();
        var error = new StringWriter();
        var command = new InitCommand("1.0.0-preview.3", runner, inventoryPath: null);

        var exitCode = await command.RunAsync(
            ["--client", "codex", "--scope", "project"],
            TextWriter.Null,
            error,
            default);

        Assert.Equal(2, exitCode);
        Assert.Empty(runner.Calls);
        Assert.Contains("does not expose project scope", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class RecordingRunner : IProcessRunner
    {
        public List<ProcessSpec> Calls { get; } = [];

        public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken cancellationToken)
        {
            Calls.Add(spec);
            return Task.FromResult(new ProcessResult(0, "", ""));
        }
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"xamlmcp-init-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
