using System.Text.Json;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Hosting;

/// <summary>
/// The agent's discovery file (design §4/§9): written on attach, deleted on graceful shutdown.
/// On Unix the directory is created owner-only (0700) and the file chmodded 0600 — the token
/// inside is the connection credential.
/// </summary>
public sealed class DiscoveryFile : IDisposable
{
    private DiscoveryFile(string path)
    {
        Path = path;
    }

    /// <summary>Full path of the written instance file.</summary>
    public string Path { get; }

    /// <summary>
    /// Resolves the instances directory: explicit override, then the
    /// <c>XAML_MCP_DIR</c> environment variable, then the default under
    /// LocalApplicationData.
    /// </summary>
    public static string ResolveDirectory(string? directoryOverride = null)
        => directoryOverride
           ?? Environment.GetEnvironmentVariable("XAML_MCP_DIR")
           ?? System.IO.Path.Combine(
               Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
               "XamlMcp",
               "instances");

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

    /// <summary>Rewrites the same discovery file with an updated DTO (e.g. lazy <c>MainWindowTitle</c>).</summary>
    public void Rewrite(DiscoveryInstanceDto instance)
        => WriteInstanceFile(Path, instance);

    /// <summary>
    /// Writes the instance JSON to <paramref name="path"/> atomically: the content lands in a
    /// same-directory temp file first, then moves over the published path — a concurrent
    /// <c>DiscoveryCatalog.Read</c> can never observe partial JSON (whose skip-and-prune would
    /// delete a live agent's file mid-rewrite). On Unix the temp file is born 0600 via
    /// <see cref="FileStreamOptions.UnixCreateMode"/> - creating with <c>File.WriteAllText</c>
    /// then chmodding afterward leaves a window where the file exists at the umask's (wider)
    /// permissions before the token inside it is actually protected.
    /// </summary>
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
