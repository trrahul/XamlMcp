namespace XamlMcp.Protocol;

/// <summary>Directory-level discovery enumeration; skips and deletes files that fail parsing.</summary>
public static class DiscoveryCatalog
{
    /// <summary>All valid instances in <paramref name="directory"/>; invalid files are deleted.</summary>
    public static IReadOnlyList<DiscoveryInstanceDto> Read(string directory)
        => ReadEntries(directory).Select(entry => entry.Instance).ToList();

    /// <summary>Same as Read, paired with each instance file path; delete that path, not a reconstructed one.</summary>
    public static IReadOnlyList<DiscoveryEntry> ReadEntries(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var entries = new List<DiscoveryEntry>();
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
                    entries.Add(new DiscoveryEntry(path, instance));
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

        return entries;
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

/// <summary>One discovery entry: the parsed DTO paired with the exact file path it was read from.</summary>
public readonly record struct DiscoveryEntry(string Path, DiscoveryInstanceDto Instance);
