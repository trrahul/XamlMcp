using System.ComponentModel;
using System.Diagnostics;
using XamlMcp.Protocol;

namespace XamlMcp.Server;

/// <summary>Discovery listing plus liveness pruning: mismatched, dead, or reused pid entries are deleted.</summary>
public static class AppCatalog
{
    /// <summary>Tolerance for a process's start time vs the discovery file's; absorbs Unix procfs jitter.</summary>
    private static readonly TimeSpan s_startTimeTolerance = TimeSpan.FromSeconds(1);

    /// <summary>All discovery entries whose pid is verifiably the same process; failing entries are deleted.</summary>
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

    /// <summary>Deletes path only if it still matches both expectedPid and expectedToken.</summary>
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

    /// <summary>True if path's filename stem is instance's pid and its start time matches within tolerance.</summary>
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
