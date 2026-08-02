using System.Text.Json;
using XamlMcp.Server.Scenarios;
using Xunit;

namespace XamlMcp.Tests.Scenarios;

public sealed class ScenarioRunnerTests
{
    [Fact]
    public async Task Execute_Should_Run_Public_Tools_In_Order_And_Check_Text()
    {
        var client = new RecordingScenarioClient(
            new ScenarioToolResult(false, "{\"frameworkId\":\"avalonia\"}", []),
            new ScenarioToolResult(false, "{\"satisfied\":true}", []));
        var document = new ScenarioDocument(1, "smoke",
        [
            new ScenarioStep("attach", "attach", JsonSerializer.SerializeToElement(new { pid = 42 }),
                new ScenarioExpectation(false, "avalonia")),
            new ScenarioStep("wait", "wait-for", JsonSerializer.SerializeToElement(new { }),
                new ScenarioExpectation(false, "\"satisfied\":true")),
        ]);

        var report = await new ScenarioRunner(client).ExecuteAsync(document, default);

        Assert.True(report.Succeeded);
        Assert.Equal(["attach", "wait-for"], client.Calls);
        Assert.All(report.Steps, step => Assert.True(step.Succeeded));
    }

    [Fact]
    public async Task Execute_Should_Stop_On_A_Typed_Tool_Failure()
    {
        var client = new RecordingScenarioClient(
            new ScenarioToolResult(true, "invalid-query: missing target", []));
        var document = new ScenarioDocument(1, "failure",
        [
            new ScenarioStep("bad", "props", JsonSerializer.SerializeToElement(new { }),
                new ScenarioExpectation(false, null)),
            new ScenarioStep("unreached", "tree", JsonSerializer.SerializeToElement(new { }), null),
        ]);

        var report = await new ScenarioRunner(client).ExecuteAsync(document, default);

        Assert.False(report.Succeeded);
        Assert.Single(client.Calls);
        Assert.Equal("invalid-query", report.Steps[0].ErrorCode);
    }

    private sealed class RecordingScenarioClient(params ScenarioToolResult[] results) : IScenarioToolClient
    {
        private readonly Queue<ScenarioToolResult> _results = new(results);
        public List<string> Calls { get; } = [];

        public Task<ScenarioToolResult> CallAsync(
            string tool,
            JsonElement arguments,
            CancellationToken cancellationToken)
        {
            Calls.Add(tool);
            return Task.FromResult(_results.Dequeue());
        }
    }
}
