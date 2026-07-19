using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.Framing;

namespace XamlMcp.Maui.Tests.Live;

internal sealed class MauiProcessFixture : IAsyncDisposable
{
    private NamedPipeClientStream? _pipe;
    private int _requestId;

    private MauiProcessFixture(
        Process process, string discoveryDirectory, DiscoveryInstanceDto instance)
    {
        Process = process;
        DiscoveryDirectory = discoveryDirectory;
        Instance = instance;
    }

    public Process Process { get; }
    public string DiscoveryDirectory { get; }
    public DiscoveryInstanceDto Instance { get; }

    public static async Task<MauiProcessFixture> StartAsync(
        bool connect = true,
        string? hostPath = null)
    {
        var discoveryDirectory = Path.Combine(
            Path.GetTempPath(), "xamlmcp-maui-live-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(discoveryDirectory);
        var info = new ProcessStartInfo(hostPath ?? SampleOutputPath()) { UseShellExecute = false };
        info.Environment["XAML_MCP_DIR"] = discoveryDirectory;
        var process = Process.Start(info)
            ?? throw new InvalidOperationException("Failed to start MauiSampleApp.");

        try
        {
            var instance = await PollForDiscoveryAsync(discoveryDirectory, process);
            var fixture = new MauiProcessFixture(process, discoveryDirectory, instance);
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

    public static string ServerOutputPath()
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        return Path.Combine(
            RepoRoot(), "src", "XamlMcp.Server", "bin", configuration, "net10.0", "XamlMcp.Server.dll");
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

    public async Task ConnectAsync()
    {
        if (_pipe is not null)
        {
            throw new InvalidOperationException("The MAUI fixture is already connected.");
        }
        _pipe = new NamedPipeClientStream(
            ".", Instance.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await _pipe.ConnectAsync(15_000);
        await CallResultAsync("authenticate", new { token = Instance.Token });

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            var result = await CallResultAsync("getTree", new TreeRequest { Scope = "logical" });
            if (result.GetProperty("roots").GetArrayLength() > 0)
            {
                return;
            }
            await Task.Delay(100);
        }
        throw new TimeoutException("MauiSampleApp did not publish a logical root.");
    }

    public async Task DisconnectAsync()
    {
        if (_pipe is null) { return; }
        await _pipe.DisposeAsync();
        _pipe = null;
    }

    public async Task<JsonElement> AuthenticateSeparatelyAsync(string token)
    {
        await using var pipe = new NamedPipeClientStream(
            ".", Instance.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(15_000);
        var request = new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "authenticate",
            @params = new { token },
        };
        await new FrameWriter(pipe).WriteFrameAsync(
            JsonSerializer.SerializeToUtf8Bytes(request, InspectorJson.Options));
        var frame = await new FrameReader(pipe, () => 16 * 1024 * 1024).ReadFrameAsync();
        return frame is null
            ? throw new EndOfStreamException("MAUI agent closed before authentication replied.")
            : JsonSerializer.Deserialize<JsonElement>(frame).Clone();
    }

    private async Task<JsonElement> CallAsync(string method, object? parameters)
    {
        var pipe = _pipe
            ?? throw new InvalidOperationException("Fixture was started without a pipe client.");
        var request = new
        {
            jsonrpc = "2.0",
            id = Interlocked.Increment(ref _requestId),
            method,
            @params = parameters,
        };
        await new FrameWriter(pipe).WriteFrameAsync(
            JsonSerializer.SerializeToUtf8Bytes(request, InspectorJson.Options));
        var frame = await new FrameReader(pipe, () => 16 * 1024 * 1024).ReadFrameAsync();
        return frame is null
            ? throw new EndOfStreamException("MAUI agent closed the pipe before replying.")
            : JsonSerializer.Deserialize<JsonElement>(frame).Clone();
    }

    private static async Task<DiscoveryInstanceDto> PollForDiscoveryAsync(
        string directory, Process process)
    {
        var path = Path.Combine(directory, $"{process.Id}.json");
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            if (process.HasExited)
            {
                throw new InvalidOperationException(
                    $"MauiSampleApp exited before discovery with code {process.ExitCode}.");
            }
            if (File.Exists(path))
            {
                try
                {
                    var instance = DiscoveryReader.TryRead(await File.ReadAllTextAsync(path));
                    if (instance is not null && instance.Pid == process.Id)
                    {
                        return instance;
                    }
                }
                catch (IOException)
                {
                }
            }
            await Task.Delay(100);
        }
        throw new TimeoutException($"MAUI discovery file '{path}' did not become valid.");
    }

    private static string SampleOutputPath()
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        return Path.Combine(
            RepoRoot(), "samples", "MauiSampleApp", "bin", configuration,
            "net10.0-windows10.0.19041.0", "win-x64", "MauiSampleApp.exe");
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "XamlMcp.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate XamlMcp.slnx.");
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
