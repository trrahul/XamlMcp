using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Observation;

/// <summary>Diffs two fingerprints and the journal into one size-capped digest; pure and thread-agnostic.</summary>
public static class ChangeDiff
{
    /// <summary>First-N cap per digest category; the *Total counts carry the real magnitude.</summary>
    public const int MaxEntriesPerCategory = 20;

    /// <summary>The attribution reminder carried on every digest.</summary>
    public const string AttributionNote =
        "Changes are correlated by settle window, not proven causality: unrelated app "
        + "activity (timers, async work) inside the window is reported too.";

    /// <summary>Diffs two fingerprints into a capped digest; journalTotal is the real count, journal may be truncated.</summary>
    public static ChangeDigestDto Diff(
        TreeFingerprint before, TreeFingerprint after,
        IReadOnlyList<TopLevelJournalEntry> journal, int journalTotal,
        IReadOnlyList<string>? renderChanged, int settleMs)
    {
        var added = new List<DigestNodeDto>();
        var addedTotal = 0;
        foreach (var (node, facts) in after.Nodes)
        {
            if (before.Nodes.ContainsKey(node))
            {
                continue;
            }

            addedTotal++;
            if (added.Count < MaxEntriesPerCategory)
            {
                added.Add(new DigestNodeDto(facts.Path, facts.Type, facts.Name));
            }
        }

        var removed = new List<DigestNodeDto>();
        var removedTotal = 0;
        var propertyChanges = new List<DigestPropertyChangeDto>();
        var propertyChangesTotal = 0;
        foreach (var (node, beforeFacts) in before.Nodes)
        {
            if (!after.Nodes.TryGetValue(node, out var afterFacts))
            {
                removedTotal++;
                if (removed.Count < MaxEntriesPerCategory)
                {
                    removed.Add(new DigestNodeDto(beforeFacts.Path, beforeFacts.Type, beforeFacts.Name));
                }

                continue;
            }

            CompareFacts(beforeFacts, afterFacts, propertyChanges, ref propertyChangesTotal);
        }

        var topLevelChanges = new List<DigestTopLevelChangeDto>();
        foreach (var entry in journal)
        {
            if (topLevelChanges.Count < MaxEntriesPerCategory)
            {
                topLevelChanges.Add(new DigestTopLevelChangeDto(entry.Kind, entry.TypeName, entry.Name));
            }
        }

        return new ChangeDigestDto(
            added, addedTotal,
            removed, removedTotal,
            propertyChanges, propertyChangesTotal,
            topLevelChanges, journalTotal,
            renderChanged,
            settleMs,
            AttributionNote,
            before.Truncated || after.Truncated);
    }

    private static void CompareFacts(
        NodeFacts before, NodeFacts after, List<DigestPropertyChangeDto> changes, ref int total)
    {
        // The digest identifies the node by its before path: that is the location the caller's
        // mental model (and any prior tree/snapshot) knows it by.
        var node = new DigestNodeDto(before.Path, before.Type, before.Name);

        AddIfChanged(node, "isVisible", Bool(before.IsVisible), Bool(after.IsVisible), changes, ref total);
        AddIfChanged(node, "isEnabled", Bool(before.IsEnabled), Bool(after.IsEnabled), changes, ref total);
        AddIfChanged(node, "bounds", before.Bounds, after.Bounds, changes, ref total);
        AddIfChanged(node, "classes", before.Classes, after.Classes, changes, ref total);
        // Text compares untruncated (a tail-only change past the display cap must still
        // count) but reports display-truncated values to keep the digest bounded.
        if (!string.Equals(before.Text, after.Text, StringComparison.Ordinal))
        {
            var (oldText, newText) = DisplayTextPair(before.Text, after.Text);
            Add(node, "text", oldText, newText, changes, ref total);
        }
    }

    // When the difference lies entirely past the display cap, plain prefix truncation would
    // report identical old/new values - shift the window to the first differing character.
    private static (string? Old, string? New) DisplayTextPair(string? before, string? after)
    {
        var oldText = NodeText.Truncate(before);
        var newText = NodeText.Truncate(after);
        if (!string.Equals(oldText, newText, StringComparison.Ordinal))
        {
            return (oldText, newText);
        }

        // Identical truncations of unequal texts imply both are non-null and diverge at or
        // past the cap.
        var divergence = FirstDifference(before!, after!);
        return (WindowFrom(before!, divergence), WindowFrom(after!, divergence));
    }

    private static int FirstDifference(string before, string after)
    {
        var shared = Math.Min(before.Length, after.Length);
        for (var i = 0; i < shared; i++)
        {
            if (before[i] != after[i])
            {
                return i;
            }
        }

        return shared;
    }

    private static string WindowFrom(string text, int start)
        => "…" + (text.Length - start <= NodeText.MaxDisplayLength
            ? text[start..]
            : string.Concat(text.AsSpan(start, NodeText.MaxDisplayLength), "…"));

    private static void AddIfChanged(
        DigestNodeDto node, string property, string? oldValue, string? newValue,
        List<DigestPropertyChangeDto> changes, ref int total)
    {
        if (!string.Equals(oldValue, newValue, StringComparison.Ordinal))
        {
            Add(node, property, oldValue, newValue, changes, ref total);
        }
    }

    private static void Add(
        DigestNodeDto node, string property, string? oldValue, string? newValue,
        List<DigestPropertyChangeDto> changes, ref int total)
    {
        total++;
        if (changes.Count < MaxEntriesPerCategory)
        {
            changes.Add(new DigestPropertyChangeDto(node, property, oldValue, newValue));
        }
    }

    private static string Bool(bool value) => value ? "true" : "false";
}
