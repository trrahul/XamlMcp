using System.Text.Json;
using ModelContextProtocol;
using XamlMcp.Protocol;

namespace XamlMcp.Server.Attachment;

internal sealed record ReplacementAnchor(
    string Platform,
    string FrameworkId,
    string ProcessName,
    string? Device,
    string? Package,
    IReadOnlySet<string> BaselineInstanceIds)
{
    public static ReplacementAnchor Create(
        Catalog.AgentCatalogItem selected,
        IReadOnlyList<Catalog.AgentCatalogItem> observed)
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(observed);
        var anchor = new ReplacementAnchor(
            selected.Platform,
            selected.FrameworkId,
            selected.ProcessName,
            selected.Device,
            selected.Package,
            new HashSet<string>(StringComparer.Ordinal));
        var baseline = observed
            .Where(anchor.Matches)
            .Select(item => item.InstanceId)
            .ToHashSet(StringComparer.Ordinal);
        return anchor with { BaselineInstanceIds = baseline };
    }

    public bool Matches(Catalog.AgentCatalogItem candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (!string.Equals(Platform, candidate.Platform, StringComparison.Ordinal)
            || !string.Equals(FrameworkId, candidate.FrameworkId, StringComparison.Ordinal)
            || !string.Equals(ProcessName, candidate.ProcessName, StringComparison.Ordinal))
        {
            return false;
        }

        return !string.Equals(Platform, "android", StringComparison.Ordinal)
            || string.Equals(Device, candidate.Device, StringComparison.Ordinal)
                && string.Equals(Package, candidate.Package, StringComparison.Ordinal);
    }
}

internal static class ReplacementErrors
{
    public static McpException InvalidQuery(string message)
        => Create("invalid-query", message, "correct-attach-arguments");

    public static McpException NoAnchor()
        => Create(
            "replacement-no-anchor",
            "Replacement attach requires a prior successful direct attachment in this server session.",
            "list-apps-then-attach");

    private static McpException Create(string code, string message, string recommendedAction)
        => new(JsonSerializer.Serialize(
            new
            {
                code,
                message,
                details = new { recommendedAction },
            },
            InspectorJson.Options));
}
