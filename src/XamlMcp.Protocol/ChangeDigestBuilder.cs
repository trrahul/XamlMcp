namespace XamlMcp.Protocol;

/// <summary>Structural identity (path + type + name) plus the tracked property values for one
/// fingerprinted node. Framework-neutral: every agent maps its own facts onto this shape.</summary>
public sealed record DigestNodeFacts(
    string Path,
    string Type,
    string? Name,
    IReadOnlyDictionary<string, string?> Properties);

/// <summary>The one canonical bounded change-digest algorithm, shared by every agent. It diffs two
/// reference-keyed fingerprints and a pre-mapped journal slice into a single size-capped
/// <see cref="ChangeDigestDto"/> while the *Total counts carry the uncapped magnitudes. Pure and
/// thread-agnostic; nodes are identified structurally, never by node id.</summary>
public static class ChangeDigestBuilder
{
    /// <summary>Builds one digest. <paramref name="before"/> and <paramref name="after"/> are keyed by
    /// node reference (use a reference-equality comparer). <paramref name="journalSlice"/> is the
    /// caller's already-mapped top-level lifecycle events; it is capped to
    /// <see cref="ProtocolDigestRules.MaxEntriesPerCategory"/> here while
    /// <paramref name="journalTotal"/> carries the real count. <paramref name="truncated"/> is the
    /// fingerprint truncation flag (typically before-or-after).</summary>
    public static ChangeDigestDto Diff<TNode>(
        IReadOnlyDictionary<TNode, DigestNodeFacts> before,
        IReadOnlyDictionary<TNode, DigestNodeFacts> after,
        IReadOnlyList<DigestTopLevelChangeDto> journalSlice,
        int journalTotal,
        IReadOnlyList<string>? renderChanged,
        int settleMs,
        bool truncated)
        where TNode : class
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(journalSlice);

        var added = new List<DigestNodeDto>();
        var addedTotal = 0;
        foreach (var (node, facts) in after)
        {
            if (before.ContainsKey(node))
            {
                continue;
            }
            addedTotal++;
            AddBounded(added, Node(facts));
        }

        var removed = new List<DigestNodeDto>();
        var removedTotal = 0;
        var changes = new List<DigestPropertyChangeDto>();
        var changesTotal = 0;
        foreach (var (node, beforeFacts) in before)
        {
            if (!after.TryGetValue(node, out var afterFacts))
            {
                removedTotal++;
                AddBounded(removed, Node(beforeFacts));
                continue;
            }
            Compare(beforeFacts, afterFacts, changes, ref changesTotal);
        }

        var topLevels = journalSlice
            .Take(ProtocolDigestRules.MaxEntriesPerCategory)
            .ToArray();
        return new ChangeDigestDto(
            added, addedTotal,
            removed, removedTotal,
            changes, changesTotal,
            topLevels, journalTotal,
            renderChanged,
            settleMs,
            ProtocolDigestRules.AttributionNote,
            truncated);
    }

    private static void Compare(
        DigestNodeFacts before,
        DigestNodeFacts after,
        List<DigestPropertyChangeDto> changes,
        ref int total)
    {
        // The digest identifies the node by its before path: that is the location the caller's
        // mental model (and any prior tree/snapshot) knows it by.
        var node = Node(before);
        var names = before.Properties.Keys
            .Concat(after.Properties.Keys)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal);
        foreach (var name in names)
        {
            before.Properties.TryGetValue(name, out var oldValue);
            after.Properties.TryGetValue(name, out var newValue);
            if (string.Equals(oldValue, newValue, StringComparison.Ordinal))
            {
                continue;
            }
            if (name == "text")
            {
                // Text compares untruncated (a tail-only change past the display cap must still
                // count) but reports display-truncated values to keep the digest bounded.
                (oldValue, newValue) = ProtocolDigestRules.DivergentDisplayPair(oldValue, newValue);
            }
            total++;
            if (changes.Count < ProtocolDigestRules.MaxEntriesPerCategory)
            {
                changes.Add(new DigestPropertyChangeDto(node, name, oldValue, newValue));
            }
        }
    }

    private static DigestNodeDto Node(DigestNodeFacts facts)
        => new(facts.Path, facts.Type, facts.Name);

    private static void AddBounded<T>(List<T> rows, T row)
    {
        if (rows.Count < ProtocolDigestRules.MaxEntriesPerCategory)
        {
            rows.Add(row);
        }
    }
}
