using System.Text.Json;
using XamlMcp.Protocol;

namespace XamlMcp.Agent.Hosting;

/// <summary>The agent's discovery file, written on attach and deleted on shutdown; the token is the credential.</summary>
public sealed class DiscoveryFile : IDisposable
{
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
            Directory.CreateDirectory(
                directory,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.SetUnixFileMode(
                directory,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var path = System.IO.Path.Combine(directory, $"{instance.Pid}.json");
        WriteInstanceFile(path, instance);
        return new DiscoveryFile(path);
    }

    /// <summary>Rewrites the same discovery file with an updated DTO; no-op once disposed.</summary>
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

    private static void WriteInstanceFile(string path, DiscoveryInstanceDto instance)
    {
        var json = JsonSerializer.Serialize(instance, InspectorJson.Options);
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

    /// <summary>Deletes the discovery credential file on a best-effort basis.</summary>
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
