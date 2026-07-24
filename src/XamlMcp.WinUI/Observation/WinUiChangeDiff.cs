using XamlMcp.Protocol;

namespace XamlMcp.WinUI.Observation;

/// <summary>Thin adapter: maps two WinUI fingerprints and a top-level journal slice onto the
/// canonical <see cref="ChangeDigestBuilder"/>.</summary>
public static class WinUiChangeDiff
{
    /// <summary>Builds one digest while preserving uncapped totals.</summary>
    public static ChangeDigestDto Diff(
        WinUiTreeFingerprint before,
        WinUiTreeFingerprint after,
        IReadOnlyList<WinUiTopLevelJournalEntry> journal,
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
