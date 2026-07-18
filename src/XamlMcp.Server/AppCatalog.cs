using System.ComponentModel;
using System.Diagnostics;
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
    /// Tolerance for comparing a live process's <see cref="Process.StartTime"/> against the
    /// discovery file's recorded <c>ProcessStartedUtc</c>. The agent records its own start time,
    /// so on Windows the two values match to serialization precision; this window exists only to
    /// absorb procfs read jitter on Unix, not to allow genuine pid reuse to slip through.
    /// </summary>
    private static readonly TimeSpan s_startTimeTolerance = TimeSpan.FromSeconds(1);

    /// <summary>
    /// All discovery entries in <paramref name="directoryOverride"/> (or the resolved default,
    /// see <see cref="DiscoveryPaths.ResolveDirectory"/>) whose pid is verifiably the same live
    /// process that wrote the file. Entries that fail that check are deleted (best-effort, same
    /// as <see cref="DiscoveryCatalog"/>); an entry whose liveness cannot be disproven (e.g. an
    /// access-denied reading its process start time) is kept - never delete a live agent's
    /// credential file on an inconclusive check.
    /// </summary>
    public static IReadOnlyList<DiscoveryInstanceDto> ListLive(string? directoryOverride = null)
    {
        var directory = DiscoveryPaths.ResolveDirectory(directoryOverride);
        var entries = DiscoveryCatalog.ReadEntries(directory);
        var live = new List<DiscoveryInstanceDto>(entries.Count);

        foreach (var entry in entries)
        {
            if (IsLive(entry.Path, entry.Instance))
            {
                live.Add(entry.Instance);
            }
            else
            {
                DeleteIfUnchanged(entry.Path, entry.Instance.Pid, entry.Instance.Token);
            }
        }

        return live;
    }

    /// <summary>
    /// Deletes <paramref name="path"/> only if it still parses (via <see cref="DiscoveryReader"/>)
    /// to an instance matching both <paramref name="expectedPid"/> and <paramref
    /// name="expectedToken"/>. Guards the gap between a pruning decision and the actual delete: an
    /// agent's own rewrite only ever changes <c>MainWindowTitle</c>, but a pid-generation
    /// replacement (the old process died and a new one reused the pid between listing and delete)
    /// writes a new token at the same path and must not be deleted. Public - a deliberate test
    /// seam, not an oversight: this repo's policy (established M6) is public+XML-doc'd members
    /// over <c>InternalsVisibleTo</c>, so the guard is directly unit-testable without granting the
    /// test assembly blanket access to internals. Delete failures are best-effort ignored, same as
    /// <see cref="DiscoveryCatalog"/>.
    /// </summary>
    public static void DeleteIfUnchanged(string path, int expectedPid, string expectedToken)
    {
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        if (DiscoveryReader.TryRead(json) is not { } current
            || current.Pid != expectedPid
            || current.Token != expectedToken)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// True if <paramref name="path"/>'s filename stem is <paramref name="instance"/>'s own pid
    /// (DiscoveryFile always writes <c>&lt;pid&gt;.json</c> - a mismatch is a stale or foreign
    /// file) and that pid is a currently running process whose start time matches within <see
    /// cref="s_startTimeTolerance"/>.
    /// </summary>
    private static bool IsLive(string path, DiscoveryInstanceDto instance)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        if (!int.TryParse(stem, out var stemPid) || stemPid != instance.Pid)
        {
            return false;
        }

        try
        {
            using var process = Process.GetProcessById(instance.Pid);
            var drift = (process.StartTime.ToUniversalTime() - instance.ProcessStartedUtc).Duration();
            return drift <= s_startTimeTolerance;
        }
        catch (ArgumentException)
        {
            // No process with this pid - dead.
            return false;
        }
        catch (InvalidOperationException)
        {
            // The process exited between GetProcessById and reading StartTime.
            return false;
        }
        catch (Win32Exception)
        {
            // StartTime unreadable (e.g. access denied) - cannot disprove liveness.
            return true;
        }
    }
}
