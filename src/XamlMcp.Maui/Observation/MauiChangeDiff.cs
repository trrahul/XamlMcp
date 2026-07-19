using XamlMcp.Protocol;

namespace XamlMcp.Maui.Observation;

/// <summary>Pure bounded diff for two MAUI fingerprints and transient journal entries.</summary>
internal static class MauiChangeDiff
{
    public const int MaximumEntriesPerCategory = ProtocolDigestRules.MaxEntriesPerCategory;
    public const string AttributionNote = ProtocolDigestRules.AttributionNote;

    public static ChangeDigestDto Diff(
        MauiTreeFingerprint before,
        MauiTreeFingerprint after,
        IReadOnlyList<MauiLogicalJournalEntry> journal,
        int journalTotal,
        IReadOnlyList<string>? renderChanged,
        int settleMs)
    {
        var added = new List<DigestNodeDto>();
        var addedTotal = 0;
        foreach (var (node, facts) in after.Nodes)
        {
            if (!before.Nodes.ContainsKey(node))
            {
                addedTotal++;
                AddBounded(added, Node(facts));
            }
        }

        var removed = new List<DigestNodeDto>();
        var removedTotal = 0;
        var changes = new List<DigestPropertyChangeDto>();
        var changesTotal = 0;
        foreach (var (node, beforeFacts) in before.Nodes)
        {
            if (!after.Nodes.TryGetValue(node, out var afterFacts))
            {
                removedTotal++;
                AddBounded(removed, Node(beforeFacts));
                continue;
            }
            Compare(beforeFacts, afterFacts, changes, ref changesTotal);
        }

        var topLevels = journal.Take(MaximumEntriesPerCategory)
            .Select(entry => new DigestTopLevelChangeDto(entry.Kind, entry.Type, entry.Name))
            .ToArray();
        return new ChangeDigestDto(
            added, addedTotal,
            removed, removedTotal,
            changes, changesTotal,
            topLevels, journalTotal,
            renderChanged,
            settleMs,
            AttributionNote,
            before.Truncated || after.Truncated);
    }

    private static void Compare(
        MauiNodeFacts before,
        MauiNodeFacts after,
        List<DigestPropertyChangeDto> changes,
        ref int total)
    {
        if (!string.Equals(before.Path, after.Path, StringComparison.Ordinal))
        {
            AddChange(before, "path", before.Path, after.Path, changes, ref total);
        }
        foreach (var name in before.Properties.Keys.Concat(after.Properties.Keys)
                     .Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal))
        {
            before.Properties.TryGetValue(name, out var oldValue);
            after.Properties.TryGetValue(name, out var newValue);
            if (string.Equals(oldValue, newValue, StringComparison.Ordinal))
            {
                continue;
            }
            if (name == "text")
            {
                (oldValue, newValue) = ProtocolDigestRules.DivergentDisplayPair(oldValue, newValue);
            }
            AddChange(before, name, oldValue, newValue, changes, ref total);
        }
    }

    private static void AddChange(
        MauiNodeFacts node,
        string property,
        string? oldValue,
        string? newValue,
        List<DigestPropertyChangeDto> changes,
        ref int total)
    {
        total++;
        if (changes.Count < MaximumEntriesPerCategory)
        {
            changes.Add(new DigestPropertyChangeDto(Node(node), property, oldValue, newValue));
        }
    }

    private static DigestNodeDto Node(MauiNodeFacts facts)
        => new(facts.Path, facts.Type, facts.Name);

    private static void AddBounded<T>(List<T> rows, T row)
    {
        if (rows.Count < MaximumEntriesPerCategory)
        {
            rows.Add(row);
        }
    }
}
