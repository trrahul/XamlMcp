using XamlMcp.Server.Android;
using System.ComponentModel;
using Xunit;

namespace XamlMcp.Tests.Mcp.Android;

public sealed class AdbClientTests
{
    [Fact]
    public async Task Commands_Should_Use_Exact_Argument_Arrays()
    {
        var runner = new RecordingRunner([
            Success("List of devices attached\nemulator-5554\tdevice product:sdk model:Pixel_9 device:emu transport_id:1\n"),
            Success("{\"schemaVersion\":1}"),
            Success("123 (app) S 1 2 3"),
            Success("43123\n"),
            Success(""),
        ]);
        var client = new AdbClient("adb-custom", runner);

        var devices = await client.ListDevicesAsync(CancellationToken.None);
        await client.ReadPrivateDescriptorAsync(
            "emulator-5554", "dev.xamlmcp.app", CancellationToken.None);
        await client.ReadProcessStatAsync(
            "emulator-5554", "dev.xamlmcp.app", 123, CancellationToken.None);
        Assert.Equal(43123, await client.CreateForwardAsync(
            "emulator-5554", 45678, CancellationToken.None));
        await client.RemoveForwardAsync("emulator-5554", 43123, CancellationToken.None);

        var device = Assert.Single(devices);
        Assert.Equal("emulator-5554", device.Serial);
        Assert.Equal(AdbDeviceState.Device, device.State);
        Assert.Equal("Pixel 9", device.Model);
        Assert.Equal([
            "devices", "-l",
        ], runner.Calls[0].Arguments);
        Assert.Equal([
            "-s", "emulator-5554", "exec-out", "run-as", "dev.xamlmcp.app",
            "cat", "files/xamlmcp/android-agent.json",
        ], runner.Calls[1].Arguments);
        Assert.Equal([
            "-s", "emulator-5554", "exec-out", "run-as", "dev.xamlmcp.app",
            "cat", "/proc/123/stat",
        ], runner.Calls[2].Arguments);
        Assert.Equal([
            "-s", "emulator-5554", "forward", "tcp:0", "tcp:45678",
        ], runner.Calls[3].Arguments);
        Assert.Equal([
            "-s", "emulator-5554", "forward", "--remove", "tcp:43123",
        ], runner.Calls[4].Arguments);
        Assert.All(runner.Calls, call => Assert.Equal("adb-custom", call.FileName));
    }

    [Fact]
    public async Task Device_List_Should_Preserve_Authorized_Offline_And_Unauthorized_States()
    {
        var runner = new RecordingRunner([Success("""
            List of devices attached
            good-device device product:foo model:Pixel_8 device:husky transport_id:1
            offline-device offline transport_id:2
            unauthorized-device unauthorized usb:1-2 transport_id:3

            """)]);

        var devices = await new AdbClient("adb", runner).ListDevicesAsync(CancellationToken.None);

        Assert.Equal(3, devices.Count);
        Assert.Equal(AdbDeviceState.Device, devices[0].State);
        Assert.Equal("Pixel 8", devices[0].Model);
        Assert.Equal(AdbDeviceState.Offline, devices[1].State);
        Assert.Equal(AdbDeviceState.Unauthorized, devices[2].State);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("43123 extra")]
    [InlineData("tcp:43123")]
    public async Task Forward_Should_Reject_Nonstrict_Allocated_Port_Output(string output)
    {
        var client = new AdbClient("adb", new RecordingRunner([Success(output)]));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.CreateForwardAsync("device", 45678, CancellationToken.None));

        Assert.Equal("ADB returned an invalid forwarded port.", exception.Message);
    }

    [Fact]
    public async Task Command_Failure_Should_Not_Expose_Raw_Output_Or_Command_Details()
    {
        const string secret = "SECRET_TOKEN_VALUE";
        const string privatePath = "files/xamlmcp/android-agent.json";
        var runner = new RecordingRunner([
            new AdbProcessResult(1, secret, $"failure {privatePath} tcp:43123 tcp:45678"),
        ]);
        var client = new AdbClient("adb", runner);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.ReadPrivateDescriptorAsync("device", "dev.xamlmcp.app", CancellationToken.None));
        var text = exception.ToString();

        Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        Assert.DoesNotContain(privatePath, text, StringComparison.Ordinal);
        Assert.DoesNotContain("43123", text, StringComparison.Ordinal);
        Assert.DoesNotContain("45678", text, StringComparison.Ordinal);
        Assert.Equal("ADB could not read the configured debuggable package.", exception.Message);
    }

    [Fact]
    public void Process_Runner_Should_Use_ProcessStartInfo_ArgumentList_And_Bounded_Output()
    {
        var source = File.ReadAllText(Path.Combine(
            RepoRoot(), "src", "XamlMcp.Server", "Android", "AdbClient.cs"));

        Assert.Contains("ProcessStartInfo", source, StringComparison.Ordinal);
        Assert.Contains("ArgumentList.Add", source, StringComparison.Ordinal);
        Assert.Contains("MaxOutputChars", source, StringComparison.Ordinal);
        Assert.DoesNotContain("cmd.exe", source, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("powershell", source, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Missing_Adb_Should_Produce_A_Sanitized_Actionable_Error()
    {
        var client = new AdbClient("missing-adb", new ThrowingRunner(new Win32Exception("secret path")));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.ListDevicesAsync(CancellationToken.None));

        Assert.Equal("ADB executable is unavailable.", exception.Message);
        Assert.DoesNotContain("secret path", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Caller_Cancellation_Should_Propagate()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var client = new AdbClient("adb", new CancellingRunner());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.ListDevicesAsync(cancellation.Token));
    }

    [Fact]
    public async Task Process_Runner_Should_Enforce_The_Output_Limit()
    {
        var runner = new AdbProcessRunner();
        var request = new AdbProcessRequest(
            "dotnet", ["--info"], TimeSpan.FromSeconds(10), MaxOutputChars: 1);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            runner.RunAsync(request, CancellationToken.None));

        Assert.Equal("ADB command output exceeded its limit.", exception.Message);
    }

    [Fact]
    public async Task Process_Runner_Should_Enforce_The_Runtime_Limit()
    {
        var configuration = AppContext.BaseDirectory.Contains(
            $"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}",
            StringComparison.OrdinalIgnoreCase)
            ? "Release"
            : "Debug";
        var host = Path.Combine(
            RepoRoot(), "tests", "TestHost", "bin", configuration, "net10.0", "TestHost.dll");
        Assert.True(File.Exists(host), $"Expected test host at {host}");
        var runner = new AdbProcessRunner();
        var request = new AdbProcessRequest(
            "dotnet", [host, "--headless"], TimeSpan.FromMilliseconds(250), MaxOutputChars: 64 * 1024);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            runner.RunAsync(request, CancellationToken.None));

        Assert.Equal("ADB command timed out.", exception.Message);
    }

    private static AdbProcessResult Success(string output) => new(0, output, "");

    private sealed class RecordingRunner(IEnumerable<AdbProcessResult> results) : IAdbProcessRunner
    {
        private readonly Queue<AdbProcessResult> _results = new(results);
        public List<AdbProcessRequest> Calls { get; } = [];

        public Task<AdbProcessResult> RunAsync(
            AdbProcessRequest request,
            CancellationToken cancellationToken)
        {
            Calls.Add(request);
            return Task.FromResult(_results.Dequeue());
        }
    }

    private sealed class ThrowingRunner(Exception exception) : IAdbProcessRunner
    {
        public Task<AdbProcessResult> RunAsync(
            AdbProcessRequest request,
            CancellationToken cancellationToken)
            => Task.FromException<AdbProcessResult>(exception);
    }

    private sealed class CancellingRunner : IAdbProcessRunner
    {
        public Task<AdbProcessResult> RunAsync(
            AdbProcessRequest request,
            CancellationToken cancellationToken)
            => Task.FromCanceled<AdbProcessResult>(cancellationToken);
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
