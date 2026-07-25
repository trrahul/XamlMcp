using XamlMcp.Protocol;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf.Observation;

/// <summary>Thin adapter: maps two WPF fingerprints and a top-level journal slice onto the
/// canonical <see cref="ChangeDigestBuilder"/>.</summary>
public static class WpfChangeDiff
{
    /// <summary>Builds one digest while preserving uncapped totals.</summary>
    public static ChangeDigestDto Diff(
        WpfTreeFingerprint before,
        WpfTreeFingerprint after,
        IReadOnlyList<WpfTopLevelJournalEntry> journal,
        int journalTotal,
        IReadOnlyList<string>? renderChanged,
        int settleMs)
    {
        var journalSlice = journal
            .Select(entry => new DigestTopLevelChangeDto(entry.Kind, entry.Type, entry.Name))
            .ToArray();
        return ChangeDigestBuilder.Diff(
            before.Nodes,
            after.Nodes,
            journalSlice,
            journalTotal,
            renderChanged,
            settleMs,
            before.Truncated || after.Truncated);
    }
}
