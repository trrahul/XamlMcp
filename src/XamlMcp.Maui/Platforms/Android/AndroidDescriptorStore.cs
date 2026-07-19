using System.Text.Json;
using XamlMcp.Protocol;

namespace XamlMcp.Maui.Platforms.Android;

/// <summary>Atomically owns the descriptor beneath the application's private files directory.</summary>
internal sealed class AndroidDescriptorStore : IDisposable
{
    public const string RunAsRelativePath = "files/xamlmcp/android-agent.json";

    private readonly string _temporaryPath;
    private int _disposed;

    public AndroidDescriptorStore(string privateFilesDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(privateFilesDirectory);
        var root = Path.GetFullPath(privateFilesDirectory);
        DescriptorPath = Path.Combine(root, "xamlmcp", "android-agent.json");
        _temporaryPath = DescriptorPath + ".tmp";
    }

    public string DescriptorPath { get; }

    public void Write(AndroidAgentDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        var directory = Path.GetDirectoryName(DescriptorPath)!;
        Directory.CreateDirectory(directory);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(descriptor, InspectorJson.Options);
        try
        {
            using (var stream = new FileStream(
                _temporaryPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            RestrictToCurrentApp(_temporaryPath);
            File.Move(_temporaryPath, DescriptorPath, overwrite: true);
            RestrictToCurrentApp(DescriptorPath);
        }
        catch
        {
            TryDelete(_temporaryPath);
            throw;
        }
    }

    public void Delete()
    {
        TryDelete(_temporaryPath);
        TryDelete(DescriptorPath);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) { return; }
        Delete();
    }

    private static void RestrictToCurrentApp(string path)
    {
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (DirectoryNotFoundException) { }
    }
}
