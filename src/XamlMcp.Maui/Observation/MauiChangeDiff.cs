using XamlMcp.Protocol;

namespace XamlMcp.Maui.Observation;

/// <summary>Thin adapter: maps two MAUI fingerprints and the transient logical journal onto the
/// canonical <see cref="ChangeDigestBuilder"/>.</summary>
internal static class MauiChangeDiff
{
    public static ChangeDigestDto Diff(
        MauiTreeFingerprint before,
        MauiTreeFingerprint after,
        IReadOnlyList<MauiLogicalJournalEntry> journal,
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
