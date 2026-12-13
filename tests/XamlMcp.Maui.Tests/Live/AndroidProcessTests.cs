using Xunit;

namespace XamlMcp.Maui.Tests.Live;

public sealed class AndroidProcessTests
{
    [Fact]
    public async Task Failed_Build_Should_Report_Exit_Code_And_Both_Output_Streams()
    {
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RunCommandAsync(includeOutputOnFailure: true));

        Assert.Contains("Exit code: 7.", exception.Message, StringComparison.Ordinal);
        Assert.Contains("build-stdout", exception.Message, StringComparison.Ordinal);
        Assert.Contains("build-stderr", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failed_Adb_Command_Should_Keep_Output_Private_By_Default()
    {
        var (executable, arguments) = Command(wait: false);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AndroidAdbFixture.RunProcessAsync(
                executable, arguments, TimeSpan.FromSeconds(15), "ADB command failed."));

        Assert.Equal("ADB command failed.", exception.Message);
    }

    [Fact]
    public async Task Build_Timeout_Should_Retain_Output_And_Report_The_Process_State()
    {
        var exception = await Assert.ThrowsAsync<TimeoutException>(() =>
            RunCommandAsync(includeOutputOnFailure: true, wait: true));

        Assert.Contains("The process was still running", exception.Message, StringComparison.Ordinal);
        Assert.Contains("build-stdout", exception.Message, StringComparison.Ordinal);
        Assert.Contains("build-stderr", exception.Message, StringComparison.Ordinal);
    }

    private static Task<string> RunCommandAsync(bool includeOutputOnFailure, bool wait = false)
    {
        var (executable, arguments) = Command(wait);
        return AndroidAdbFixture.RunProcessAsync(
            executable, arguments, TimeSpan.FromSeconds(wait ? 3 : 15),
            "Build failed.", includeOutputOnFailure);
    }

    private static (string Executable, string[] Arguments) Command(bool wait)
    {
        if (OperatingSystem.IsWindows())
        {
            return (Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
                ["/d", "/c", "echo build-stdout & echo build-stderr 1>&2 & "
                    + (wait ? "ping -n 31 127.0.0.1 >nul & " : "") + "exit /b 7"]);
        }
        return ("/bin/sh",
            ["-c", "printf 'build-stdout\\n'; printf 'build-stderr\\n' >&2; "
                + (wait ? "sleep 30; " : "") + "exit 7"]);
    }
}
