namespace XamlMcp.Protocol;

/// <summary>
/// Directory-level discovery enumeration (amendment A1): skips and deletes files that fail
/// <see cref="DiscoveryReader.TryRead"/>. Liveness pruning (pid reuse, dead pids) is the
/// M8 server's job — this layer only owns schema validity.
/// </summary>
public static class DiscoveryCatalog
{
    /// <summary>All valid instances in <paramref name="directory"/>; invalid files are deleted.</summary>
    public static IReadOnlyList<DiscoveryInstanceDto> Read(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var instances = new List<DiscoveryInstanceDto>();
        try
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            {
                string json;
                try
                {
                    json = File.ReadAllText(path);
                }
                catch (IOException)
                {
                    continue; // Racing writer/deleter: leave it for the next listing.
                }
                catch (UnauthorizedAccessException)
                {
                    continue;
                }

                if (DiscoveryReader.TryRead(json) is { } instance)
                {
                    instances.Add(instance);
                    continue;
                }

                TryDelete(path); // Skip-and-prune (amendment A1).
            }
        }
        catch (IOException)
        {
            // The directory vanished or the listing failed mid-iteration (racing cleanup):
            // return what was collected; the next pass sees the settled state.
        }
        catch (UnauthorizedAccessException)
        {
        }

        return instances;
    }

    private static void TryDelete(string path)
    {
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
}
