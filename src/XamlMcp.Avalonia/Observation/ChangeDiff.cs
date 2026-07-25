using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Observation;

/// <summary>Thin adapter: maps two Avalonia fingerprints and the top-level journal onto the
/// canonical <see cref="ChangeDigestBuilder"/>.</summary>
public static class ChangeDiff
{
    /// <summary>Diffs two fingerprints into a capped digest; journalTotal is the real count, journal may be truncated.</summary>
    public static ChangeDigestDto Diff(
        TreeFingerprint before, TreeFingerprint after,
        IReadOnlyList<TopLevelJournalEntry> journal, int journalTotal,
        IReadOnlyList<string>? renderChanged, int settleMs)
    {
        var journalSlice = journal
            .Select(entry => new DigestTopLevelChangeDto(entry.Kind, entry.TypeName, entry.Name))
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
