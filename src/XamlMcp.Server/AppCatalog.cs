using XamlMcp.Protocol;

namespace XamlMcp.Server;

/// <summary>
/// Discovery listing plus the liveness pruning that <see cref="DiscoveryCatalog"/>'s doc
/// explicitly delegates to the M8 server (design §5.4): a file passing schema validation is not
/// proof the process that wrote it is still the one running under that pid. Three things make an
/// entry untrustworthy - a filename that does not match its own <c>Pid</c>, a pid nobody is
/// running, or a pid whose live process started at a different time (reuse) - and all three are
/// pruned: the file is deleted, and the instance is left out of <see cref="ListLive"/>.
/// </summary>
public static class AppCatalog
{
    /// <summary>
    /// All discovery entries in <paramref name="directoryOverride"/> (or the resolved default,
    /// see <see cref="DiscoveryPaths.ResolveDirectory"/>) whose pid is verifiably the same live
    /// process that wrote the file. Entries that fail that check are deleted (best-effort, same
    /// as <see cref="DiscoveryCatalog"/>); an entry whose liveness cannot be disproven (e.g. an
    /// access-denied reading its process start time) is kept - never delete a live agent's
    /// credential file on an inconclusive check.
    /// </summary>
    // TODO(M8 Task 2): implement liveness pruning - filename/pid mismatch, dead pid, pid reuse
    // (start-time drift beyond a 1 s tolerance), keep on access-denied.
    public static IReadOnlyList<DiscoveryInstanceDto> ListLive(string? directoryOverride = null)
        => throw new NotImplementedException();

    /// <summary>
    /// Deletes <paramref name="path"/> only if it still parses (via <see cref="DiscoveryReader"/>)
    /// to an instance matching both <paramref name="expectedPid"/> and <paramref
    /// name="expectedToken"/>. Guards the gap between a pruning decision and the actual delete: an
    /// agent's own rewrite only ever changes <c>MainWindowTitle</c>, but a pid-generation
    /// replacement (the old process died and a new one reused the pid between listing and delete)
    /// writes a new token at the same path and must not be deleted. Public so the guard itself is
    /// directly unit-testable; delete failures are best-effort ignored, same as <see
    /// cref="DiscoveryCatalog"/>.
    /// </summary>
    // TODO(M8 Task 2): implement the re-read-before-delete guard.
    public static void DeleteIfUnchanged(string path, int expectedPid, string expectedToken)
        => throw new NotImplementedException();
}
