using System.Text.Json;

namespace XamlMcp.Wpf.Tests.Live;

internal sealed record WpfInvokeEvidence(
    string RunId,
    int Pid,
    int ManagedThreadId,
    string DispatcherSequence,
    long SnapshotId,
    int NodeId,
    DateTime StartedUtc,
    DateTime CompletedUtc,
    string ActionJson,
    string BeforeText,
    string AfterText)
{
    public const int MaximumFormattedCharacters = 64 * 1024;

    public string Format(IReadOnlyList<string> sensitiveValues)
    {
        var json = JsonSerializer.Serialize(this, XamlMcp.Protocol.InspectorJson.Options);
        foreach (var sensitive in sensitiveValues.Where(value => !string.IsNullOrWhiteSpace(value)))
        {
            json = json.Replace(sensitive, "[redacted]", StringComparison.OrdinalIgnoreCase);
        }
        return json.Length <= MaximumFormattedCharacters
            ? json
            : json[..MaximumFormattedCharacters];
    }
}
