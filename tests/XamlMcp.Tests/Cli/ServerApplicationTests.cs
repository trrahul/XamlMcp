using XamlMcp.Server.Cli;
using Xunit;

namespace XamlMcp.Tests.Cli;

public sealed class ServerApplicationTests
{
    [Fact]
    public async Task RunAsync_Should_Dispatch_Only_The_Selected_Handler()
    {
        var called = new List<string>();
        var application = new ServerApplication(
            "1.2.3",
            new Dictionary<ServerCommandKind, ICommandHandler>
            {
                [ServerCommandKind.Serve] = new RecordingHandler("serve", called),
                [ServerCommandKind.Doctor] = new RecordingHandler("doctor", called, 7),
            });

        var exitCode = await application.RunAsync(
            ["doctor", "--json"], TextWriter.Null, TextWriter.Null, default);

        Assert.Equal(7, exitCode);
        Assert.Equal(["doctor:--json"], called);
    }

    [Fact]
    public async Task RunAsync_Should_Return_Usage_For_An_Unknown_Command()
    {
        var error = new StringWriter();
        var application = new ServerApplication("1.2.3", new Dictionary<ServerCommandKind, ICommandHandler>());

        var exitCode = await application.RunAsync(
            ["wat"], TextWriter.Null, error, default);

        Assert.Equal(2, exitCode);
        Assert.Contains("unknown command", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class RecordingHandler(string name, List<string> calls, int exitCode = 0)
        : ICommandHandler
    {
        public Task<int> RunAsync(
            string[] args,
            TextWriter output,
            TextWriter error,
            CancellationToken cancellationToken)
        {
            calls.Add($"{name}:{string.Join(' ', args)}");
            return Task.FromResult(exitCode);
        }
    }
}
