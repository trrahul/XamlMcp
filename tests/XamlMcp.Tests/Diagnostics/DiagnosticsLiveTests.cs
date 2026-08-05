using System.Diagnostics;
using System.Text.Json;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Server.Diagnostics;
using Xunit;

namespace XamlMcp.Tests.Diagnostics;

public sealed class DiagnosticsLiveTests
{
    [Fact]
    public async Task Broken_Discovery_Host_Should_Fail_Without_Leaking_Credentials()
    {
        using var directory = new TempDirectory();
        using var process = Process.GetCurrentProcess();
        var token = "diagnostics-secret-token";
        var pipe = "diagnostics-secret-pipe-" + Guid.NewGuid().ToString("N");
        var instance = new DiscoveryInstanceDto(
            ProtocolInfo.DiscoverySchemaVersion,
            process.Id,
            process.StartTime.ToUniversalTime(),
            pipe,
            token,
            process.ProcessName,
            null,
            DateTime.UtcNow,
            "avalonia",
            "11.3.18");
        using var discovery = DiscoveryFile.Write(instance, directory.Path);
        var output = new StringWriter();

        var exitCode = await new DiagnosticsCommand("1.2.3", directory.Path).RunAsync(
            ["--json", "--pid", process.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)],
            output,
            TextWriter.Null,
            default);
        using var report = JsonDocument.Parse(output.ToString());

        Assert.Equal(1, exitCode);
        Assert.Contains(
            report.RootElement.GetProperty("checks").EnumerateArray(),
            check => check.GetProperty("id").GetString() == "attachment"
                && check.GetProperty("state").GetString() == "fail"
                && check.TryGetProperty("remediation", out _));
        Assert.DoesNotContain(token, output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(pipe, output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(directory.Path, output.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"xamlmcp-diagnostics-live-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
