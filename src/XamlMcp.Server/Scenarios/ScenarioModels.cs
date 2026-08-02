using System.Text.Json;

namespace XamlMcp.Server.Scenarios;

internal sealed record ScenarioDocument(
    int SchemaVersion,
    string Name,
    IReadOnlyList<ScenarioStep> Steps);

internal sealed record ScenarioStep(
    string Id,
    string Tool,
    JsonElement Arguments,
    ScenarioExpectation? Expect = null);

internal sealed record ScenarioExpectation(bool IsError = false, string? Contains = null);

internal sealed record ScenarioImage(string MimeType, byte[] Data);

internal sealed record ScenarioToolResult(
    bool IsError,
    string Text,
    IReadOnlyList<ScenarioImage> Images);

internal sealed record ScenarioStepReport(
    string Id,
    string Tool,
    bool Succeeded,
    bool IsError,
    string? ErrorCode,
    double DurationMs,
    string Text,
    IReadOnlyList<string> Artifacts,
    JsonElement? Digest);

internal sealed record ScenarioReport(
    int SchemaVersion,
    string Name,
    bool Succeeded,
    DateTime StartedUtc,
    double DurationMs,
    IReadOnlyList<ScenarioStepReport> Steps);

internal interface IScenarioToolClient
{
    Task<ScenarioToolResult> CallAsync(
        string tool,
        JsonElement arguments,
        CancellationToken cancellationToken);
}
