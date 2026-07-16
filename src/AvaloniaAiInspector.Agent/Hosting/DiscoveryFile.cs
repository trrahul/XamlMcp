using System.Text.Json;
using AvaloniaAiInspector.Protocol;

namespace AvaloniaAiInspector.Agent.Hosting;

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
    /// <c>AVALONIA_AI_INSPECTOR_DIR</c> environment variable, then the default under
    /// LocalApplicationData.
    /// </summary>
    public static string ResolveDirectory(string? directoryOverride = null)
        => directoryOverride
           ?? Environment.GetEnvironmentVariable("AVALONIA_AI_INSPECTOR_DIR")
           ?? System.IO.Path.Combine(
               Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
               "AvaloniaAiInspector",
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
        }

        var path = System.IO.Path.Combine(directory, $"{instance.Pid}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(instance, InspectorJson.Options));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        return new DiscoveryFile(path);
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
