using System.Text.Json;
using XamlMcp.Server.Diagnostics;
using Xunit;

namespace XamlMcp.Tests.Diagnostics;

public sealed class DiagnosticsCommandTests
{
    [Fact]
    public async Task Requested_Checks_Should_Run_In_Stable_Order()
    {
        var probe = new FakeDiagnosticsProbe
        {
            Attachment =
            [
                new("attachment", DiagnosticsState.Pass, "attached"),
                new("source-location", DiagnosticsState.Warning, "missing", "enable diagnostics"),
            ],
            Driver = new("driver", DiagnosticsState.Fail, "unavailable", "use Windows"),
            Adb = new("adb", DiagnosticsState.Fail, "missing", "install platform-tools"),
        };
        var output = new StringWriter();
        var command = new DiagnosticsCommand("1.2.3", probe);

        var exitCode = await command.RunAsync(
            ["--json", "--pid", "42", "--source-name", "saveButton", "--driver", "--android"],
            output,
            TextWriter.Null,
            default);
        using var report = JsonDocument.Parse(output.ToString());

        Assert.Equal(1, exitCode);
        Assert.Equal(
            ["runtime", "server-version", "discovery-directory", "desktop-instances",
                "attachment", "source-location", "driver", "adb"],
            report.RootElement.GetProperty("checks").EnumerateArray()
                .Select(check => check.GetProperty("id").GetString()));
        Assert.Equal(new DiagnosticsSelector(42, null), probe.Selector);
        Assert.Equal("saveButton", probe.SourceName);
    }

    [Fact]
    public async Task Source_Name_Should_Require_Exactly_One_Attachment_Selector()
    {
        var error = new StringWriter();
        var command = new DiagnosticsCommand("1.2.3", new FakeDiagnosticsProbe());

        var exitCode = await command.RunAsync(
            ["--source-name", "saveButton"], TextWriter.Null, error, default);

        Assert.Equal(2, exitCode);
        Assert.Contains("requires --pid or --instance", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Json_Renderer_Should_Not_Expose_Probe_Secrets()
    {
        var probe = new FakeDiagnosticsProbe
        {
            SensitiveValues = ["secret-token", "secret-pipe", "C:\\private\\source"],
            Attachment =
            [
                new("attachment", DiagnosticsState.Fail,
                    "failed for token secret-token on pipe secret-pipe at C:\\private\\source",
                    "retry secret-token"),
            ],
        };
        var output = new StringWriter();
        var command = new DiagnosticsCommand("1.2.3", probe);

        var exitCode = await command.RunAsync(
            ["--json", "--pid", "42"], output, TextWriter.Null, default);

        Assert.Equal(1, exitCode);
        Assert.DoesNotContain("secret-token", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret-pipe", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("C:\\private", output.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Json_Report_Should_Warn_When_No_App_Is_Discovered_Without_Failing()
    {
        using var directory = new TempDirectory();
        var output = new StringWriter();
        var command = new DiagnosticsCommand("1.2.3", directory.Path);

        var exitCode = await command.RunAsync(["--json"], output, TextWriter.Null, default);
        using var report = JsonDocument.Parse(output.ToString());

        Assert.Equal(0, exitCode);
        Assert.Equal(1, report.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Contains(
            report.RootElement.GetProperty("checks").EnumerateArray(),
            check => check.GetProperty("id").GetString() == "desktop-instances"
                && check.GetProperty("state").GetString() == "warning");
        Assert.DoesNotContain(directory.Path, output.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Unknown_Option_Should_Return_Usage()
    {
        var error = new StringWriter();
        var command = new DiagnosticsCommand("1.2.3", directoryOverride: null);

        var exitCode = await command.RunAsync(["--wat"], TextWriter.Null, error, default);

        Assert.Equal(2, exitCode);
        Assert.Contains("unknown option", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"xamlmcp-diagnostics-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    private sealed class FakeDiagnosticsProbe : IDiagnosticsProbe
    {
        public IReadOnlyList<string> SensitiveValues { get; init; } = [];
        public IReadOnlyList<DiagnosticsCheck> Attachment { get; init; } =
            [new("attachment", DiagnosticsState.Pass, "attached")];
        public DiagnosticsCheck Driver { get; init; } = new("driver", DiagnosticsState.Pass, "available");
        public DiagnosticsCheck Adb { get; init; } = new("adb", DiagnosticsState.Pass, "available");
        public DiagnosticsSelector? Selector { get; private set; }
        public string? SourceName { get; private set; }

        public DiagnosticsCheck CheckRuntime()
            => new("runtime", DiagnosticsState.Pass, ".NET 10");

        public DiagnosticsCheck CheckDiscoveryDirectory()
            => new("discovery-directory", DiagnosticsState.Pass, "available");

        public DiagnosticsCheck CheckDesktopInstances()
            => new("desktop-instances", DiagnosticsState.Warning, "none", "start app");

        public Task<IReadOnlyList<DiagnosticsCheck>> CheckAttachmentAsync(
            DiagnosticsSelector selector,
            string? sourceName,
            CancellationToken cancellationToken)
        {
            Selector = selector;
            SourceName = sourceName;
            return Task.FromResult(Attachment);
        }

        public DiagnosticsCheck CheckDriver() => Driver;

        public Task<DiagnosticsCheck> CheckAdbAsync(CancellationToken cancellationToken)
            => Task.FromResult(Adb);
    }
}
