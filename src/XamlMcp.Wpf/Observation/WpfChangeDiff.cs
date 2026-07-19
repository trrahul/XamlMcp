using XamlMcp.Protocol;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf.Observation;

/// <summary>Pure bounded diff for two WPF fingerprints and a top-level journal slice.</summary>
public static class WpfChangeDiff
{
    /// <summary>Maximum retained entries in each digest category.</summary>
    public const int MaxEntriesPerCategory = 20;

    /// <summary>Correlation warning carried by every digest.</summary>
    public const string AttributionNote =
        "Changes are correlated by settle window, not proven causality: unrelated app "
        + "activity (timers, async work) inside the window is reported too.";

    /// <summary>Builds one digest while preserving uncapped totals.</summary>
    public static ChangeDigestDto Diff(
        WpfTreeFingerprint before,
        WpfTreeFingerprint after,
        IReadOnlyList<WpfTopLevelJournalEntry> journal,
        int journalTotal,
        IReadOnlyList<string>? renderChanged,
        int settleMs)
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
            AddBounded(added, Node(facts));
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

        var topLevels = journal
            .Take(MaxEntriesPerCategory)
            .Select(entry => new DigestTopLevelChangeDto(entry.Kind, entry.Type, entry.Name))
            .ToArray();
        return new ChangeDigestDto(
            added,
            addedTotal,
            removed,
            removedTotal,
            changes,
            changesTotal,
            topLevels,
            journalTotal,
            renderChanged,
            settleMs,
            AttributionNote,
            before.Truncated || after.Truncated);
    }

    private static void Compare(
        WpfNodeFacts before,
        WpfNodeFacts after,
        List<DigestPropertyChangeDto> changes,
        ref int total)
    {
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
                (oldValue, newValue) = DisplayTextPair(oldValue, newValue);
            }
            total++;
            if (changes.Count < MaxEntriesPerCategory)
            {
                changes.Add(new DigestPropertyChangeDto(
                    Node(before), name, oldValue, newValue));
            }
        }
    }

    private static (string? Old, string? New) DisplayTextPair(string? before, string? after)
    {
        var oldText = WpfNodeText.Truncate(before);
        var newText = WpfNodeText.Truncate(after);
        if (!string.Equals(oldText, newText, StringComparison.Ordinal)
            || before is null
            || after is null)
        {
            return (oldText, newText);
        }
        var divergence = FirstDifference(before, after);
        return (Window(before, divergence), Window(after, divergence));
    }

    private static int FirstDifference(string before, string after)
    {
        var shared = Math.Min(before.Length, after.Length);
        for (var index = 0; index < shared; index++)
        {
            if (before[index] != after[index])
            {
                return index;
            }
        }
        return shared;
    }

    private static string Window(string text, int start)
        => "…" + WpfNodeText.Truncate(text[start..]);

    private static DigestNodeDto Node(WpfNodeFacts facts)
        => new(facts.Path, facts.Type, facts.Name);

    private static void AddBounded<T>(List<T> rows, T row)
    {
        if (rows.Count < MaxEntriesPerCategory)
        {
            rows.Add(row);
        }
    }
}
