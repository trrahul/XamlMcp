using System.Text.Json;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Hosting;

/// <summary>The agent's discovery file, written on attach and deleted on shutdown; the token is the credential.</summary>
public sealed class DiscoveryFile : IDisposable
{
    // Serializes Rewrite against Dispose: the lazy title refresh is posted at Background
    // priority and can fire after (or race) disposal - a disposed-flag check alone would
    // still let a rewrite recreate the file between the check and the delete.
    private readonly object _gate = new();
    private bool _disposed;

    private DiscoveryFile(string path)
    {
        Path = path;
    }

    /// <summary>Full path of the written instance file.</summary>
    public string Path { get; }

    /// <summary>Resolves the instances directory from an override, XAML_MCP_DIR, or LocalApplicationData.</summary>
    public static string ResolveDirectory(string? directoryOverride = null)
        => DiscoveryPaths.ResolveDirectory(directoryOverride);

    /// <summary>Writes <paramref name="instance"/> as <c>&lt;pid&gt;.json</c> in the resolved directory.</summary>
    public static DiscoveryFile Write(DiscoveryInstanceDto instance, string? directoryOverride = null)
    {
        var directory = ResolveDirectory(directoryOverride);
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
        }
        else
        {
            // Owner-only permissions (design §9): the pipe's OS protection is weaker on Unix,
            // so the token file itself must not be world-readable.
            Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            // CreateDirectory does not tighten the mode of an already-existing directory, so
            // force it every time - otherwise a directory left behind with a looser mode by a
            // prior run (or another process) would let the token file inherit that looseness.
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var path = System.IO.Path.Combine(directory, $"{instance.Pid}.json");
        WriteInstanceFile(path, instance);

        return new DiscoveryFile(path);
    }

    /// <summary>Rewrites the same discovery file with an updated DTO (e.g. lazy <c>MainWindowTitle</c>); no-op once disposed.</summary>
    public void Rewrite(DiscoveryInstanceDto instance)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            WriteInstanceFile(Path, instance);
        }
    }

    /// <summary>Writes the instance JSON atomically via a temp file, then moves it into place.</summary>
    private static void WriteInstanceFile(string path, DiscoveryInstanceDto instance)
    {
        var json = JsonSerializer.Serialize(instance, InspectorJson.Options);
        // ".tmp" (not ".json") so a racing catalog listing never even reads the temp file.
        var temporary = path + ".tmp";
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(temporary, json);
        }
        else
        {
            // Must create the temp file already 0600 via UnixCreateMode - WriteAllText then
            // chmod would leave a window where the token is world-readable at the umask default.
            using var stream = new FileStream(temporary, new FileStreamOptions
            {
                Mode = FileMode.Create,
                Access = FileAccess.Write,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            });
            using var writer = new StreamWriter(stream);
            writer.Write(json);
        }

        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>Best-effort delete; missing file or IO failure at shutdown is not an error.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            try
            {
                File.Delete(Path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
