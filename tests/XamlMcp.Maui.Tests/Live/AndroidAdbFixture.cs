using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.Framing;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

public sealed class AndroidAdbFixture : IAsyncLifetime
{
    public const string PackageId = "dev.xamlmcp.mauiandroidtesthost";
    private const int MaximumOutputCharacters = 1024 * 1024;
    private const int MaximumDiagnosticCharacters = 16 * 1024;
    private readonly string _packageId;
    private readonly bool _buildHost;
    private readonly HashSet<int> _forwards = [];
    private readonly HashSet<int> _createdForwards = [];
    private TcpClient? _client;
    private Stream? _stream;
    private int _requestId;

    public string AdbPath { get; private set; } = "";
    public string Serial { get; private set; } = "";
    public int ApiLevel { get; private set; }
    public string Abi { get; private set; } = "";
    public string Model { get; private set; } = "";
    public bool IsEmulator { get; private set; }
    public AndroidLiveDescriptor Descriptor { get; private set; } = null!;
    public List<string> EvidenceCommands { get; } = [];

    public AndroidAdbFixture()
        : this(PackageId, buildHost: true)
    {
    }

    internal AndroidAdbFixture(string packageId, bool buildHost)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        _packageId = packageId;
        _buildHost = buildHost;
    }

    public async Task InitializeAsync()
    {
        if (AndroidLivePrerequisites.GetSkipReason(requirePhysical: false) is not null)
        {
            return;
        }

        AdbPath = TryResolveAdbPath()
            ?? throw new InvalidOperationException("ADB is unavailable.");
        Serial = await SelectDeviceAsync();
        ApiLevel = int.Parse(await AdbAsync(
            ["-s", Serial, "shell", "getprop", "ro.build.version.sdk"], "read API level"),
            CultureInfo.InvariantCulture);
        Abi = (await AdbAsync(
            ["-s", Serial, "shell", "getprop", "ro.product.cpu.abi"], "read ABI")).Trim();
        Model = (await AdbAsync(
            ["-s", Serial, "shell", "getprop", "ro.product.model"], "read model")).Trim();
        IsEmulator = (await AdbAsync(
            ["-s", Serial, "shell", "getprop", "ro.kernel.qemu"], "read emulator property"))
            .Trim() == "1";

        if (_buildHost)
        {
            await BuildHostAsync();
            await InstallAndLaunchAsync();
        }
        else
        {
            await LaunchAsync();
            Descriptor = await PollForDescriptorAsync(previousPid: null);
        }
    }

    public async Task DisposeAsync()
    {
        await DisconnectAsync();
        foreach (var port in _forwards.ToArray())
        {
            await RemoveForwardBestEffortAsync(port);
        }
        if (AdbPath.Length != 0 && Serial.Length != 0)
        {
            try
            {
                await AdbAsync(
                    ["-s", Serial, "shell", "am", "force-stop", _packageId],
                    "stop test host");
            }
            catch (Exception) { }
        }
    }

    public async Task ConnectAsync(string? token = null, bool waitForTree = true)
    {
        if (_stream is not null)
        {
            throw new InvalidOperationException("The Android fixture is already connected.");
        }
        var portText = await AdbAsync(
            ["-s", Serial, "forward", "tcp:0", $"tcp:{Descriptor.DevicePort}"],
            "create agent forward");
        if (!int.TryParse(portText.Trim(), out var hostPort) || hostPort is < 1 or > 65535)
        {
            throw new InvalidOperationException("ADB returned an invalid forwarded port.");
        }
        _forwards.Add(hostPort);
        _createdForwards.Add(hostPort);
        try
        {
            _client = new TcpClient(AddressFamily.InterNetwork);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await _client.ConnectAsync(IPAddress.Loopback, hostPort, deadline.Token);
            _stream = _client.GetStream();
            await CallResultAsync("authenticate", new { token = token ?? Descriptor.Token });
            if (waitForTree)
            {
                await WaitForLogicalRootAsync();
            }
        }
        catch
        {
            await DisconnectAsync();
            throw;
        }
    }

    public async Task DisconnectAsync()
    {
        if (_stream is not null) { await _stream.DisposeAsync(); }
        _stream = null;
        _client?.Dispose();
        _client = null;
        foreach (var port in _forwards.ToArray())
        {
            await RemoveForwardBestEffortAsync(port);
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

    public async Task<JsonElement> ProbeAuthenticationAsync(string token)
    {
        if (_stream is not null) { throw new InvalidOperationException("Disconnect before probing."); }
        var portText = await AdbAsync(
            ["-s", Serial, "forward", "tcp:0", $"tcp:{Descriptor.DevicePort}"],
            "create authentication probe forward");
        var hostPort = int.Parse(portText.Trim(), CultureInfo.InvariantCulture);
        _forwards.Add(hostPort);
        try
        {
            using var client = new TcpClient(AddressFamily.InterNetwork);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await client.ConnectAsync(IPAddress.Loopback, hostPort, deadline.Token);
            await using var stream = client.GetStream();
            var request = new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "authenticate",
                @params = new { token },
            };
            await new FrameWriter(stream).WriteFrameAsync(
                JsonSerializer.SerializeToUtf8Bytes(request, InspectorJson.Options), deadline.Token);
            var frame = await new FrameReader(stream, () => 16 * 1024 * 1024)
                .ReadFrameAsync(deadline.Token);
            return frame is null
                ? throw new EndOfStreamException("Android agent closed before replying.")
                : JsonSerializer.Deserialize<JsonElement>(frame).Clone();
        }
        finally
        {
            await RemoveForwardBestEffortAsync(hostPort);
        }
    }

    public async Task<AndroidLiveDescriptor> RestartAsync()
    {
        await DisconnectAsync();
        var previous = Descriptor;
        await AdbAsync(
            ["-s", Serial, "shell", "am", "force-stop", _packageId], "stop test host");
        await LaunchAsync();
        Descriptor = await PollForDescriptorAsync(previous.DevicePid);
        return Descriptor;
    }

    public async Task BackgroundAsync()
    {
        await AdbAsync(
            ["-s", Serial, "shell", "input", "keyevent", "KEYCODE_HOME"],
            "background test host");
        await Task.Delay(500);
    }

    public async Task ResumeAsync()
    {
        await LaunchAsync();
        var currentPid = (await AdbAsync(
            ["-s", Serial, "shell", "pidof", _packageId], "read resumed test-host PID")).Trim();
        if (currentPid != Descriptor.DevicePid.ToString(CultureInfo.InvariantCulture))
        {
            throw new InvalidOperationException("The Android test host restarted during resume.");
        }
    }

    public async Task ReconnectDeviceAsync()
    {
        await AdbAsync(["-s", Serial, "reconnect"], "reconnect device");
        if (_stream is not null)
        {
            try { await _stream.DisposeAsync(); } catch (IOException) { }
        }
        _stream = null;
        _client?.Dispose();
        _client = null;
        _forwards.Clear();

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if ((await AdbAsync(["-s", Serial, "get-state"], "read device state")).Trim()
                    == "device")
                {
                    return;
                }
            }
            catch (InvalidOperationException) { }
            await Task.Delay(250);
        }
        throw new TimeoutException("The Android device did not reconnect through ADB.");
    }

    public async Task<bool> HasOwnedForwardAsync()
    {
        var output = await AdbAsync(["forward", "--list"], "list agent forwards");
        return output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Any(line => _createdForwards.Any(port => line.Contains(
                $"{Serial} tcp:{port} ", StringComparison.Ordinal)));
    }

    public string ServerOutputPath()
        => Path.Combine(RepoRoot(), "src", "XamlMcp.Server", "bin", "Debug", "net10.0",
            "XamlMcp.Server.dll");

    public static string? TryResolveAdbPath()
    {
        // The package proof can resolve ADB from PATH outside the standard SDK locations.
        if (Environment.GetEnvironmentVariable("XAMLMCP_ANDROID_ADB_PATH") is { Length: > 0 } adbPath)
        {
            return File.Exists(adbPath) ? adbPath : null;
        }

        var executable = OperatingSystem.IsWindows() ? "adb.exe" : "adb";
        var roots = new[]
        {
            Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
            Environment.GetEnvironmentVariable("ANDROID_HOME"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Android", "Sdk"),
            OperatingSystem.IsWindows()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    "Android", "android-sdk")
                : null,
        };
        return roots.Where(root => !string.IsNullOrWhiteSpace(root))
            .Select(root => Path.Combine(root!, "platform-tools", executable))
            .FirstOrDefault(File.Exists);
    }

    private async Task<string> SelectDeviceAsync()
    {
        var configured = Environment.GetEnvironmentVariable("XAMLMCP_ANDROID_DEVICE");
        var output = await AdbAsync(["devices"], "enumerate devices");
        var devices = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Skip(1)
            .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(fields => fields.Length >= 2 && fields[1] == "device")
            .Select(fields => fields[0])
            .ToArray();
        return configured is null
            ? devices.Single()
            : devices.Single(value => value == configured);
    }

    private async Task BuildHostAsync()
    {
        var root = RepoRoot();
        await RunProcessAsync(
            "dotnet",
            ["build", Path.Combine(root, "tests", "MauiAndroidTestHost", "MauiAndroidTestHost.csproj"),
                "-f", "net10.0-android", "-c", "Debug",
                "-p:XamlMcpMauiTargetFrameworks=net10.0-android", "--disable-build-servers",
                "-p:UseSharedCompilation=false", "-m:1"],
            TimeSpan.FromMinutes(5),
            "The MAUI Android test host did not build.", includeOutputOnFailure: true);
        await RunProcessAsync(
            "dotnet",
            ["build", Path.Combine(root, "src", "XamlMcp.Server", "XamlMcp.Server.csproj"),
                "-c", "Debug", "--disable-build-servers", "-p:UseSharedCompilation=false", "-m:1"],
            TimeSpan.FromMinutes(2),
            "The XamlMcp server did not build.", includeOutputOnFailure: true);
    }

    private async Task InstallAndLaunchAsync()
    {
        var apk = Path.Combine(
            RepoRoot(), "tests", "MauiAndroidTestHost", "bin", "Debug", "net10.0-android",
            _packageId + "-Signed.apk");
        if (!File.Exists(apk)) { throw new FileNotFoundException("Android test APK is missing."); }
        // API 24 streaming installs can remain unsealed after transfer. Match the
        // package-consumer proof's bounded package-manager install path.
        await AdbAsync(
            ["-s", Serial, "install", "--no-streaming", "--no-incremental", "-r", "-t", apk],
            "install test host",
            TimeSpan.FromMinutes(2));
        await LaunchAsync();
        Descriptor = await PollForDescriptorAsync(previousPid: null);
    }

    private async Task LaunchAsync()
    {
        var component = (await AdbAsync(
            ["-s", Serial, "shell", "cmd", "package", "resolve-activity", "--brief", "-c",
                "android.intent.category.LAUNCHER", _packageId],
            "resolve test activity")).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Last();
        await AdbAsync(
            ["-s", Serial, "shell", "am", "start", "-W", "-n", component],
            "launch test host");
    }

    private async Task<AndroidLiveDescriptor> PollForDescriptorAsync(int? previousPid)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(45);
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                var json = await AdbAsync(
                    ["-s", Serial, "exec-out", "run-as", _packageId, "cat",
                        "files/xamlmcp/android-agent.json"],
                    "read private descriptor");
                var descriptor = JsonSerializer.Deserialize<AndroidLiveDescriptor>(json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (descriptor is not null
                    && descriptor.DevicePid > 0
                    && descriptor.DevicePid != previousPid
                    && descriptor.DevicePort is >= 1 and <= 65535
                    && descriptor.FrameworkId == "maui")
                {
                    var currentPid = (await AdbAsync(
                        ["-s", Serial, "shell", "pidof", _packageId], "read test-host PID")).Trim();
                    if (currentPid == descriptor.DevicePid.ToString(CultureInfo.InvariantCulture))
                    {
                        return descriptor;
                    }
                }
            }
            catch (InvalidOperationException) { }
            catch (JsonException) { }
            await Task.Delay(250);
        }
        throw new TimeoutException("The Android test host did not publish a valid descriptor.");
    }

    private async Task WaitForLogicalRootAsync()
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            var tree = await CallResultAsync("getTree", new TreeRequest { Scope = "logical" });
            if (tree.GetProperty("roots").GetArrayLength() > 0) { return; }
            await Task.Delay(100);
        }
        throw new TimeoutException("The Android host did not publish a logical root.");
    }

    private async Task<JsonElement> CallAsync(string method, object? parameters)
    {
        var stream = _stream
            ?? throw new InvalidOperationException("The Android fixture is not connected.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var request = new
        {
            jsonrpc = "2.0",
            id = Interlocked.Increment(ref _requestId),
            method,
            @params = parameters,
        };
        await new FrameWriter(stream).WriteFrameAsync(
            JsonSerializer.SerializeToUtf8Bytes(request, InspectorJson.Options), deadline.Token);
        var frame = await new FrameReader(stream, () => 16 * 1024 * 1024)
            .ReadFrameAsync(deadline.Token);
        return frame is null
            ? throw new EndOfStreamException("The Android agent closed before replying.")
            : JsonSerializer.Deserialize<JsonElement>(frame).Clone();
    }

    private Task<string> AdbAsync(
        IReadOnlyList<string> arguments,
        string operation,
        TimeSpan? timeout = null)
    {
        EvidenceCommands.Add("adb " + string.Join(' ', arguments.Select(SanitizeArgument)));
        return RunProcessAsync(
            AdbPath,
            arguments,
            timeout ?? TimeSpan.FromSeconds(15),
            $"ADB could not {operation}.");
    }

    private async Task RemoveForwardBestEffortAsync(int port)
    {
        if (!_forwards.Remove(port)) { return; }
        try
        {
            await AdbAsync(
                ["-s", Serial, "forward", "--remove", $"tcp:{port}"],
                "remove agent forward");
        }
        catch (Exception) { }
    }

    internal static async Task<string> RunProcessAsync(
        string executable,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        string failureMessage,
        bool includeOutputOnFailure = false)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments) { start.ArgumentList.Add(argument); }
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException(failureMessage);
        using var deadline = new CancellationTokenSource(timeout);
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var stdoutRead = CaptureOutputAsync(process.StandardOutput, stdout, deadline.Token);
        var stderrRead = CaptureOutputAsync(process.StandardError, stderr, deadline.Token);
        try
        {
            await Task.WhenAll(process.WaitForExitAsync(deadline.Token), stdoutRead, stderrRead);
        }
        catch (OperationCanceledException)
        {
            var state = process.HasExited
                ? $"The process exited with code {process.ExitCode}, but redirected output remained open."
                : $"The process was still running after {timeout}.";
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw new TimeoutException(FailureWithOutput(state));
        }
        if (stdout.Length > MaximumOutputCharacters || stderr.Length > MaximumOutputCharacters)
        {
            throw new InvalidOperationException(FailureWithOutput("The command exceeded its output limit."));
        }
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(FailureWithOutput($"Exit code: {process.ExitCode}."));
        }
        return stdout.ToString();

        string FailureWithOutput(string reason)
        {
            // ADB output can contain private discovery tokens. Only build callers opt in.
            if (!includeOutputOnFailure) { return failureMessage; }
            return $"{failureMessage} {reason}{Environment.NewLine}"
                + $"stdout:{Environment.NewLine}{DiagnosticTail(stdout)}{Environment.NewLine}"
                + $"stderr:{Environment.NewLine}{DiagnosticTail(stderr)}";
        }
    }

    private static async Task CaptureOutputAsync(
        StreamReader reader, StringBuilder output, CancellationToken cancellationToken)
    {
        var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken)) != 0)
        {
            // Retain one overflow character so the original output-size gate still fails,
            // while continuing to drain the pipe without allocating unbounded memory.
            var remaining = MaximumOutputCharacters + 1 - output.Length;
            if (remaining > 0) { output.Append(buffer, 0, Math.Min(read, remaining)); }
        }
    }

    private static string DiagnosticTail(StringBuilder output)
    {
        var start = Math.Max(0, output.Length - MaximumDiagnosticCharacters);
        return (start == 0 ? "" : "[earlier output omitted]" + Environment.NewLine)
            + output.ToString(start, output.Length - start);
    }

    private string SanitizeArgument(string value)
    {
        if (value == Serial) { return "<device>"; }
        if (value.StartsWith("tcp:", StringComparison.Ordinal)) { return "tcp:<port>"; }
        return value.Contains("android-agent.json", StringComparison.Ordinal)
            ? "<private-descriptor>"
            : value;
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
}

public sealed record AndroidLiveDescriptor(
    int SchemaVersion,
    int DevicePort,
    int DevicePid,
    string ProcessStartMarker,
    DateTime StartedUtc,
    string FrameworkId,
    string FrameworkVersion,
    string Token);

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AndroidLiveCollection : ICollectionFixture<AndroidAdbFixture>
{
    public const string Name = "MAUI Android live";
}
