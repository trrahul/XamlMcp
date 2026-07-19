using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.Framing;

namespace XamlMcp.WinUI.Tests.Live;

internal sealed class WinUiProcessFixture : IAsyncDisposable
{
    private NamedPipeClientStream? _pipe;
    private readonly ConcurrentQueue<string> _standardError;
    private readonly ConcurrentQueue<string> _standardOutput;
    private bool _disposed;
    private int _requestId;

    private WinUiProcessFixture(
        Process process,
        string discoveryDirectory,
        DiscoveryInstanceDto instance,
        ConcurrentQueue<string> standardOutput,
        ConcurrentQueue<string> standardError)
    {
        Process = process;
        DiscoveryDirectory = discoveryDirectory;
        Instance = instance;
        _standardOutput = standardOutput;
        _standardError = standardError;
    }

    public Process Process { get; }
    public string DiscoveryDirectory { get; }
    public DiscoveryInstanceDto Instance { get; }
    public string StandardError => string.Join(Environment.NewLine, _standardError);
    public string StandardOutput => string.Join(Environment.NewLine, _standardOutput);

    public static async Task<WinUiProcessFixture> StartAsync(
        bool connect = true, string? hostPath = null, bool hidden = true,
        IReadOnlyDictionary<string, string?>? environment = null)
    {
        var discoveryDirectory = Path.Combine(
            Path.GetTempPath(), "xamlmcp-winui-live-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(discoveryDirectory);
        var info = new ProcessStartInfo(hostPath ?? HostPath(), hidden ? "--hidden" : "")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        info.Environment["XAML_MCP_DIR"] = discoveryDirectory;
        if (environment is not null)
        {
            foreach (var (name, value) in environment) info.Environment[name] = value;
        }
        var process = Process.Start(info)
            ?? throw new InvalidOperationException("Failed to start WinUiTestHost.");
        var standardOutput = new ConcurrentQueue<string>();
        var standardError = new ConcurrentQueue<string>();
        process.OutputDataReceived += (_, args) =>
        {
            if (args.Data is { } line) { standardOutput.Enqueue(line); }
        };
        process.ErrorDataReceived += (_, args) =>
        {
            if (args.Data is { } line) { standardError.Enqueue(line); }
        };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            var instance = await PollForDiscoveryAsync(discoveryDirectory, process.Id);
            var fixture = new WinUiProcessFixture(
                process, discoveryDirectory, instance, standardOutput, standardError);
            if (connect) { await fixture.ConnectAsync(); }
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

    public static Task<WinUiProcessFixture> StartSampleAsync(
        bool hidden = true,
        bool connect = false)
        => StartAsync(connect, SamplePath(), hidden);

    public async Task ConnectAsync()
    {
        var result = await ConnectAndAuthenticateAsync(Instance.Token);
        if (result.TryGetProperty("error", out var error))
        {
            throw new InvalidOperationException($"Authentication failed: {error}");
        }
        await WaitForRootAsync();
    }

    public async Task<JsonElement> ConnectExpectingAuthenticationErrorAsync(string token)
    {
        var response = await ConnectAndAuthenticateAsync(token);
        await _pipe!.DisposeAsync();
        _pipe = null;
        return response.GetProperty("error").Clone();
    }

    public async Task ReconnectAsync()
    {
        if (_pipe is not null)
        {
            await _pipe.DisposeAsync();
            _pipe = null;
        }
        await ConnectAsync();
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
        => (await CallAsync(method, parameters)).GetProperty("error").Clone();

    public async ValueTask DisposeAsync()
    {
        if (_disposed) { return; }
        _disposed = true;
        if (_pipe is not null) { await _pipe.DisposeAsync(); }
        var discoveryPath = Path.Combine(DiscoveryDirectory, $"{Process.Id}.json");
        var graceful = await TryCloseAsync(Process);
        if (!graceful)
        {
            TryKill(Process);
            await Process.WaitForExitAsync();
        }
        try
        {
            if (graceful && File.Exists(discoveryPath))
            {
                throw new InvalidOperationException(
                    $"WinUI process exited normally but left discovery credential '{discoveryPath}'.");
            }
        }
        finally
        {
            Process.Dispose();
            TryDelete(DiscoveryDirectory);
        }
    }

    private async Task<JsonElement> ConnectAndAuthenticateAsync(string token)
    {
        _pipe = new NamedPipeClientStream(
            ".", Instance.PipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await _pipe.ConnectAsync(15_000);
        return await CallAsync("authenticate", new { token });
    }

    private async Task WaitForRootAsync()
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            var tree = await CallResultAsync("getTree", new { scope = "visual" });
            if (tree.GetProperty("roots").GetArrayLength() > 0) { return; }
            await Task.Delay(50);
        }
        throw new TimeoutException("WinUiTestHost did not publish a visual root.");
    }

    private async Task<JsonElement> CallAsync(string method, object? parameters)
    {
        var pipe = _pipe ?? throw new InvalidOperationException("No WinUI agent connection is open.");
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
            ? throw new EndOfStreamException("WinUI agent closed the pipe before replying.")
            : JsonSerializer.Deserialize<JsonElement>(frame).Clone();
    }

    private static async Task<DiscoveryInstanceDto> PollForDiscoveryAsync(string directory, int pid)
    {
        var path = Path.Combine(directory, $"{pid}.json");
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(path))
            {
                try
                {
                    var instance = DiscoveryReader.TryRead(await File.ReadAllTextAsync(path));
                    if (instance is not null && instance.Pid == pid)
                    {
                        return instance;
                    }
                }
                catch (IOException) { }
            }
            if (processExited(pid))
            {
                throw new InvalidOperationException("WinUiTestHost exited before publishing discovery.");
            }
            await Task.Delay(100);
        }
        throw new TimeoutException($"WinUI discovery file '{path}' did not become valid.");

        static bool processExited(int processId)
        {
            try { return Process.GetProcessById(processId).HasExited; }
            catch (ArgumentException) { return true; }
        }
    }

    private static string HostPath()
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        return Path.Combine(
            RepoRoot(), "tests", "WinUiTestHost", "bin", configuration,
            "net10.0-windows10.0.26100.0", "win-x64", "WinUiTestHost.exe");
    }

    private static string SamplePath()
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        return Path.Combine(
            RepoRoot(), "samples", "WinUiSampleApp", "bin", configuration,
            "net10.0-windows10.0.26100.0", "win-x64", "WinUiSampleApp.exe");
    }

    public static string ServerOutputPath()
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        return Path.Combine(
            RepoRoot(), "src", "XamlMcp.Server", "bin", configuration,
            "net10.0", "XamlMcp.Server.dll");
    }

    public static string SampleSourceAssetsPath()
        => Path.Combine(RepoRoot(), "samples", "WinUiSampleApp", "Assets");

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
        try { if (!process.HasExited) { process.Kill(entireProcessTree: true); } }
        catch (InvalidOperationException) { }
    }

    private static async Task<bool> TryCloseAsync(Process process)
    {
        try
        {
            if (process.HasExited) { return true; }
            process.Refresh();
            if (process.MainWindowHandle == IntPtr.Zero || !process.CloseMainWindow())
            {
                return false;
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { return false; }
            return true;
        }
        catch (InvalidOperationException)
        {
            return process.HasExited;
        }
    }

    private static void TryDelete(string path)
    {
        try { Directory.Delete(path, recursive: true); }
        catch (DirectoryNotFoundException) { }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
