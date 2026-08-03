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

internal sealed record ReplacementCandidate(
    string InstanceId,
    string Platform,
    string ProcessName,
    string FrameworkId,
    string FrameworkVersion,
    string? MainWindowTitle,
    string? Device,
    string? Package,
    DateTime StartedUtc,
    string State)
{
    public static ReplacementCandidate From(Catalog.AgentCatalogItem item, string state)
        => new(
            item.InstanceId,
            item.Platform,
            item.ProcessName,
            item.FrameworkId,
            item.FrameworkVersion,
            item.MainWindowTitle,
            item.Device,
            item.Package,
            item.StartedUtc,
            state);
}

internal sealed record ReplacementFailureDetails(
    string RecommendedAction,
    int? TimeoutMs = null,
    int? PollCount = null,
    int? TotalObservedMatches = null,
    IReadOnlyList<ReplacementCandidate>? Candidates = null);

internal sealed record ReplacementConnection(
    Catalog.AgentCatalogItem Item,
    AgentClient Client,
    IReadOnlyList<Catalog.AgentCatalogItem> ObservedCatalog);

internal static class ReplacementErrors
{
    public static McpException InvalidQuery(string message)
        => Create(
            "invalid-query",
            message,
            new ReplacementFailureDetails("correct-attach-arguments"));

    public static McpException NoAnchor()
        => Create(
            "replacement-no-anchor",
            "Replacement attach requires a prior successful direct attachment in this server session.",
            new ReplacementFailureDetails("list-apps-then-attach"));

    public static McpException Ambiguous(
        int timeoutMs,
        int pollCount,
        int totalObservedMatches,
        IReadOnlyList<ReplacementCandidate> candidates)
        => Create(
            "replacement-ambiguous",
            "More than one new application matches the previous attachment.",
            new ReplacementFailureDetails(
                "attach-candidate-directly",
                timeoutMs,
                pollCount,
                totalObservedMatches,
                candidates.Take(5).ToArray()));

    public static McpException Timeout(
        int timeoutMs,
        int pollCount,
        int totalObservedMatches,
        IReadOnlyList<ReplacementCandidate> candidates)
        => Create(
            "replacement-timeout",
            "No matching replacement became ready before the deadline.",
            new ReplacementFailureDetails(
                "inspect-candidates-then-retry",
                timeoutMs,
                pollCount,
                totalObservedMatches,
                candidates.Take(5).ToArray()));

    public static McpException AttachmentChanged()
        => Create(
            "attachment-changed",
            "Another attachment operation superseded the replacement wait.",
            new ReplacementFailureDetails("use-current-attachment-or-retry"));

    private static McpException Create(
        string code,
        string message,
        ReplacementFailureDetails details)
        => new(JsonSerializer.Serialize(
            new
            {
                code,
                message,
                details,
            },
            InspectorJson.Options));
}
