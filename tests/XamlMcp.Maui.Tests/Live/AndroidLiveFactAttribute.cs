using System.Diagnostics;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

public sealed class AndroidLiveFactAttribute : FactAttribute
{
    public AndroidLiveFactAttribute()
        => Skip = AndroidLivePrerequisites.GetSkipReason(requirePhysical: false);
}

internal static class AndroidLivePrerequisites
{
    public static string? GetSkipReason(bool requirePhysical)
    {
        if (Environment.GetEnvironmentVariable("XAMLMCP_ANDROID_LIVE") != "1")
        {
            return "Set XAMLMCP_ANDROID_LIVE=1 to run the live MAUI Android tests.";
        }
        if (requirePhysical
            && Environment.GetEnvironmentVariable("XAMLMCP_ANDROID_PHYSICAL") != "1")
        {
            return "Set XAMLMCP_ANDROID_PHYSICAL=1 to run physical-device tests.";
        }
        if (!OperatingSystem.IsWindows())
        {
            return "The host-side MAUI Android live workflow currently requires Windows.";
        }

        var adb = AndroidAdbFixture.TryResolveAdbPath();
        if (adb is null)
        {
            return "ADB was not found in ANDROID_SDK_ROOT, ANDROID_HOME, or a standard SDK path.";
        }
        try
        {
            var devices = Run(adb, ["devices"])
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Skip(1)
                .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .Where(fields => fields.Length >= 2 && fields[1] == "device")
                .Select(fields => fields[0])
                .ToArray();
            var configured = Environment.GetEnvironmentVariable("XAMLMCP_ANDROID_DEVICE");
            var serial = configured is null
                ? devices.SingleOrDefault()
                : devices.SingleOrDefault(value => value == configured);
            if (serial is null)
            {
                return configured is null
                    ? "Exactly one authorized Android device is required, or set XAMLMCP_ANDROID_DEVICE."
                    : "The configured Android device is not authorized and online.";
            }
            var api = Run(adb, ["-s", serial, "shell", "getprop", "ro.build.version.sdk"]).Trim();
            if (!int.TryParse(api, out var apiLevel) || apiLevel < 24)
            {
                return "The selected Android device must run API 24 or later.";
            }
            if (requirePhysical)
            {
                var qemu = Run(adb, ["-s", serial, "shell", "getprop", "ro.kernel.qemu"]).Trim();
                if (qemu == "1" || serial.StartsWith("emulator-", StringComparison.Ordinal))
                {
                    return "Physical-device tests reject emulator devices.";
                }
            }
            return null;
        }
        catch (Exception)
        {
            return "ADB could not validate an authorized Android device.";
        }
    }

    private static string Run(string executable, IReadOnlyList<string> arguments)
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
            ?? throw new InvalidOperationException("ADB could not start.");
        if (!process.WaitForExit(5_000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException();
        }
        var output = process.StandardOutput.ReadToEnd();
        if (process.ExitCode != 0) { throw new InvalidOperationException(); }
        return output;
    }
}

public sealed class AndroidScreenshotExpectationTests
{
    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    public void Screenshot_Expectation_Should_Be_Explicit(string value, bool expected)
    {
        Assert.Equal(expected, AndroidScreenshotExpectation.Parse(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("true")]
    public void Screenshot_Expectation_Should_Reject_Ambiguity(string? value)
    {
        Assert.Throws<InvalidOperationException>(
            () => AndroidScreenshotExpectation.Parse(value));
    }
}
