using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace XamlMcp.Server.Android;

internal sealed record AdbProcessRequest(
    string FileName,
    IReadOnlyList<string> Arguments,
    TimeSpan Timeout,
    int MaxOutputChars);

internal sealed record AdbProcessResult(int ExitCode, string StandardOutput, string StandardError);

internal interface IAdbProcessRunner
{
    Task<AdbProcessResult> RunAsync(
        AdbProcessRequest request,
        CancellationToken cancellationToken);
}

internal sealed class AdbClient : IAdbClient
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(8);
    private const int DefaultOutputLimit = 64 * 1024;
    private readonly string _adbPath;
    private readonly IAdbProcessRunner _runner;

    public AdbClient()
        : this(AdbPathResolver.Resolve(), new AdbProcessRunner())
    {
    }

    public AdbClient(string adbPath)
        : this(adbPath, new AdbProcessRunner())
    {
    }

    internal AdbClient(string adbPath, IAdbProcessRunner runner)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(adbPath);
        _adbPath = adbPath;
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    public async Task<IReadOnlyList<AdbDevice>> ListDevicesAsync(
        CancellationToken cancellationToken)
    {
        var output = await ExecuteAsync(
            ["devices", "-l"],
            "ADB could not enumerate devices.",
            DefaultOutputLimit,
            cancellationToken).ConfigureAwait(false);
        var devices = new List<AdbDevice>();
        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith("List of devices", StringComparison.Ordinal))
            {
                continue;
            }
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 2 || !IsSafeSerial(fields[0])) { continue; }
            var state = fields[1] switch
            {
                "device" => AdbDeviceState.Device,
                "offline" => AdbDeviceState.Offline,
                "unauthorized" => AdbDeviceState.Unauthorized,
                _ => AdbDeviceState.Unknown,
            };
            var modelField = fields.FirstOrDefault(field =>
                field.StartsWith("model:", StringComparison.Ordinal));
            var model = modelField is { Length: > 6 }
                ? SanitizeModel(modelField[6..])
                : null;
            devices.Add(new AdbDevice(fields[0], state, model));
        }
        return devices;
    }

    public Task<string> ReadPrivateDescriptorAsync(
        string serial,
        string package,
        CancellationToken cancellationToken)
    {
        Validate(serial, package);
        return ExecuteAsync(
            ["-s", serial, "exec-out", "run-as", package, "cat", "files/xamlmcp/android-agent.json"],
            "ADB could not read the configured debuggable package.",
            maxOutputChars: 16 * 1024,
            cancellationToken);
    }

    public Task<string> ReadProcessStatAsync(
        string serial,
        string package,
        int devicePid,
        CancellationToken cancellationToken)
    {
        Validate(serial, package);
        if (devicePid <= 0) { throw new ArgumentOutOfRangeException(nameof(devicePid)); }
        return ExecuteAsync(
            ["-s", serial, "exec-out", "run-as", package, "cat", $"/proc/{devicePid}/stat"],
            "ADB could not validate the Android agent process.",
            maxOutputChars: 4096,
            cancellationToken);
    }

    public async Task<int> CreateForwardAsync(
        string serial,
        int devicePort,
        CancellationToken cancellationToken)
    {
        AndroidServerOptions.ValidateSerial(serial);
        ValidatePort(devicePort, nameof(devicePort));
        var output = await ExecuteAsync(
            ["-s", serial, "forward", "tcp:0", $"tcp:{devicePort}"],
            "ADB could not create an Android agent forward.",
            maxOutputChars: 64,
            cancellationToken).ConfigureAwait(false);
        var value = output.Trim();
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var hostPort)
            || hostPort is < 1 or > 65535)
        {
            throw new InvalidOperationException("ADB returned an invalid forwarded port.");
        }
        return hostPort;
    }

    public async Task RemoveForwardAsync(
        string serial,
        int hostPort,
        CancellationToken cancellationToken)
    {
        AndroidServerOptions.ValidateSerial(serial);
        ValidatePort(hostPort, nameof(hostPort));
        _ = await ExecuteAsync(
            ["-s", serial, "forward", "--remove", $"tcp:{hostPort}"],
            "ADB could not remove an Android agent forward.",
            maxOutputChars: 64,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> ExecuteAsync(
        IReadOnlyList<string> arguments,
        string failureMessage,
        int maxOutputChars,
        CancellationToken cancellationToken)
    {
        AdbProcessResult result;
        try
        {
            result = await _runner.RunAsync(
                new AdbProcessRequest(_adbPath, arguments, s_timeout, maxOutputChars),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException("ADB executable is unavailable.", exception);
        }
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(failureMessage);
        }
        return result.StandardOutput;
    }

    private static void Validate(string serial, string package)
    {
        AndroidServerOptions.ValidateSerial(serial);
        AndroidServerOptions.ValidatePackage(package);
    }

    private static void ValidatePort(int port, string parameterName)
    {
        if (port is < 1 or > 65535) { throw new ArgumentOutOfRangeException(parameterName); }
    }

    private static bool IsSafeSerial(string serial)
    {
        try { AndroidServerOptions.ValidateSerial(serial); return true; }
        catch (ArgumentException) { return false; }
    }

    private static string? SanitizeModel(string model)
    {
        var value = model.Replace('_', ' ');
        if (value.Length is 0 or > 128 || value.Any(character =>
                char.IsControl(character) || character is '<' or '>' or '"'))
        {
            return null;
        }
        return value;
    }
}

internal static class AdbPathResolver
{
    public static string Resolve()
    {
        var executable = OperatingSystem.IsWindows() ? "adb.exe" : "adb";
        foreach (var root in CandidateSdkRoots())
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                continue;
            }
            var candidate = Path.Combine(root, "platform-tools", executable);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }
        return executable;
    }

    private static IEnumerable<string?> CandidateSdkRoots()
    {
        yield return Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
        yield return Environment.GetEnvironmentVariable("ANDROID_HOME");
        yield return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Android", "Sdk");
        if (OperatingSystem.IsWindows())
        {
            yield return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Android", "android-sdk");
            yield return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Android", "android-sdk");
        }
    }
}

internal sealed class AdbProcessRunner : IAdbProcessRunner
{
    public async Task<AdbProcessResult> RunAsync(
        AdbProcessRequest request,
        CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(request.FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in request.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("ADB executable could not start.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(request.Timeout);
        var outputLimitExceeded = 0;
        void StopForOutputLimit()
        {
            Interlocked.Exchange(ref outputLimitExceeded, 1);
            TryKill(process);
            deadline.Cancel();
        }
        var stdout = ReadBoundedAsync(
            process.StandardOutput, request.MaxOutputChars, StopForOutputLimit, deadline.Token);
        var stderr = ReadBoundedAsync(
            process.StandardError, request.MaxOutputChars, StopForOutputLimit, deadline.Token);
        try
        {
            await Task.WhenAll(
                process.WaitForExitAsync(deadline.Token),
                stdout,
                stderr).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (Volatile.Read(ref outputLimitExceeded) != 0)
        {
            throw new InvalidOperationException("ADB command output exceeded its limit.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            throw new InvalidOperationException("ADB command timed out.");
        }
        catch (AdbOutputLimitException)
        {
            TryKill(process);
            throw new InvalidOperationException("ADB command output exceeded its limit.");
        }
        catch
        {
            TryKill(process);
            throw;
        }
        return new AdbProcessResult(process.ExitCode, stdout.Result, stderr.Result);
    }

    private static async Task<string> ReadBoundedAsync(
        StreamReader reader,
        int maximumCharacters,
        Action outputLimitExceeded,
        CancellationToken cancellationToken)
    {
        var result = new StringBuilder(Math.Min(maximumCharacters, 4096));
        var buffer = new char[4096];
        while (true)
        {
            var read = await reader.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0) { return result.ToString(); }
            if (result.Length + read > maximumCharacters)
            {
                outputLimitExceeded();
                throw new AdbOutputLimitException();
            }
            result.Append(buffer, 0, read);
        }
    }

    private static void TryKill(Process process)
    {
        try { if (!process.HasExited) { process.Kill(entireProcessTree: true); } }
        catch (InvalidOperationException) { }
    }

    private sealed class AdbOutputLimitException : Exception;
}
