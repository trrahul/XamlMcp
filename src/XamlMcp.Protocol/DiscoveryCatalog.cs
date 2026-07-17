using System.Text.Json;

namespace XamlMcp.Protocol;

/// <summary>
/// Discovery-directory enumeration (amendment A1): yields every instance file that parses at
/// the current schema, and deletes files that are malformed or carry an unknown schema version
/// — stale formats never accumulate. Liveness pruning (dead pid / pid-reuse guard) is the MCP
/// server's job (M8) on top of this catalog.
/// </summary>
public static class DiscoveryCatalog
{
    /// <summary>Readable current-schema instances in <paramref name="directory"/> (empty when absent).</summary>
    public static IReadOnlyList<DiscoveryInstanceDto> Enumerate(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return Array.Empty<DiscoveryInstanceDto>();
        }

        var instances = new List<DiscoveryInstanceDto>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
        {
            DiscoveryInstanceDto? instance = null;
            try
            {
                instance = DiscoveryReader.TryRead(File.ReadAllText(path));
            }
            catch (IOException)
            {
                // Writer may be mid-write; leave the file alone and skip this pass.
                continue;
            }

            if (instance is null)
            {
                TryDelete(path);
                continue;
            }

            instances.Add(instance);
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
