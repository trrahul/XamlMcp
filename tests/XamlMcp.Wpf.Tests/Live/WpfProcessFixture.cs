using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.Framing;

namespace XamlMcp.Wpf.Tests.Live;

internal sealed class WpfProcessFixture : IAsyncDisposable
{
    private readonly string _applicationName;
    private NamedPipeClientStream? _pipe;
    private int _requestId;

    private WpfProcessFixture(
        Process process,
        string discoveryDirectory,
        DiscoveryInstanceDto instance,
        string applicationName)
    {
        Process = process;
        DiscoveryDirectory = discoveryDirectory;
        Instance = instance;
        _applicationName = applicationName;
    }

    public Process Process { get; }
    public string DiscoveryDirectory { get; }
    public DiscoveryInstanceDto Instance { get; }

    public static Task<WpfProcessFixture> StartAsync(bool hidden = true, bool connect = true)
        => StartCoreAsync("tests", "WpfTestHost", "WpfTestHost.dll", hidden, connect);

    public static Task<WpfProcessFixture> StartSampleAsync(
        bool hidden = true,
        bool connect = false)
        => StartCoreAsync("samples", "WpfSampleApp", "WpfSampleApp.dll", hidden, connect);

    private static async Task<WpfProcessFixture> StartCoreAsync(
        string area,
        string project,
        string dll,
        bool hidden,
        bool connect)
    {
        var discoveryDirectory = Path.Combine(
            Path.GetTempPath(), "xamlmcp-wpf-live-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(discoveryDirectory);
        var host = OutputPath(area, project, dll);
        var info = new ProcessStartInfo("dotnet", $"\"{host}\"{(hidden ? " --hidden" : "")}")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.Environment["XAML_MCP_DIR"] = discoveryDirectory;
        var process = Process.Start(info)
            ?? throw new InvalidOperationException($"Failed to start {project}.");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            var instance = await PollForDiscoveryAsync(discoveryDirectory, process.Id);
            var fixture = new WpfProcessFixture(process, discoveryDirectory, instance, project);
            if (connect)
            {
                await fixture.ConnectAsync();
            }
            return fixture;
        }
        catch
        {
            TryKill(process);
            process.Dispose();
            TryDelete(discoveryDirectory);
            throw;
        }
    }

    public async Task<JsonElement> CallResultAsync(string method, object? parameters = null)
    {
        var response = await CallAsync(method, parameters);
        if (response.TryGetProperty("error", out var error))
        {
            throw new InvalidOperationException($"{method} failed: {error}");
        }
        return response.GetProperty("result").Clone();
    }

    public async Task<JsonElement> CallErrorAsync(string method, object? parameters = null)
    {
        var response = await CallAsync(method, parameters);
        return response.GetProperty("error").Clone();
    }

    public static string OutputPath(string area, string project, string dll)
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        return Path.Combine(RepoRoot(), area, project, "bin", configuration, "net10.0-windows", dll);
    }

    public static string ServerOutputPath()
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        return Path.Combine(RepoRoot(), "src", "XamlMcp.Server", "bin", configuration, "net10.0", "XamlMcp.Server.dll");
    }

    public async ValueTask DisposeAsync()
    {
        if (_pipe is not null)
        {
            await _pipe.DisposeAsync();
        }
        TryKill(Process);
        await Process.WaitForExitAsync();
        Process.Dispose();
        TryDelete(DiscoveryDirectory);
    }

    private async Task ConnectAsync()
    {
        _pipe = new NamedPipeClientStream(
            ".", Instance.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await _pipe.ConnectAsync(15_000);
        await CallResultAsync("authenticate", new { token = Instance.Token });
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var tree = await CallResultAsync("getTree", new { scope = "visual" });
            if (tree.GetProperty("roots").GetArrayLength() > 0)
            {
                return;
            }
            await Task.Delay(50);
        }
        throw new TimeoutException($"{_applicationName} did not publish a visual root.");
    }

    private async Task<JsonElement> CallAsync(string method, object? parameters)
    {
        var pipe = _pipe ?? throw new InvalidOperationException("Fixture was started without a pipe client.");
        var request = new { jsonrpc = "2.0", id = Interlocked.Increment(ref _requestId), method, @params = parameters };
        await new FrameWriter(pipe).WriteFrameAsync(
            JsonSerializer.SerializeToUtf8Bytes(request, InspectorJson.Options));
        var frame = await new FrameReader(pipe, () => 16 * 1024 * 1024).ReadFrameAsync();
        return frame is null
            ? throw new EndOfStreamException("Agent closed the pipe before replying.")
            : JsonSerializer.Deserialize<JsonElement>(frame).Clone();
    }

    private static async Task<DiscoveryInstanceDto> PollForDiscoveryAsync(string directory, int pid)
    {
        var path = Path.Combine(directory, $"{pid}.json");
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(path))
            {
                try
                {
                    var instance = DiscoveryReader.TryRead(await File.ReadAllTextAsync(path));
                    if (instance is not null && instance.Pid == pid)
                    {
                        var processStart = Process.GetProcessById(pid).StartTime.ToUniversalTime();
                        if (Math.Abs((instance.ProcessStartedUtc - processStart).TotalSeconds) < 2)
                        {
                            return instance;
                        }
                    }
                }
                catch (IOException)
                {
                }
            }
            await Task.Delay(100);
        }
        throw new TimeoutException($"WPF discovery file '{path}' did not become valid.");
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "XamlMcp.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("Could not locate XamlMcp.slnx.");
    }

    private static void TryKill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
    }

    private static void TryDelete(string path)
    {
        try { Directory.Delete(path, recursive: true); }
        catch (DirectoryNotFoundException) { }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
