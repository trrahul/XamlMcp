using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Server.Android;

namespace XamlMcp.Server.Diagnostics;

internal sealed class DiagnosticsChecks(string? directoryOverride) : IDiagnosticsProbe
{
    private readonly string _directory = DiscoveryPaths.ResolveDirectory(directoryOverride);
    private readonly HashSet<string> _sensitive = new(StringComparer.Ordinal);

    public IReadOnlyList<string> SensitiveValues => _sensitive.ToArray();

    public DiagnosticsCheck CheckRuntime()
        => Environment.Version.Major >= 10
            ? new("runtime", DiagnosticsState.Pass, RuntimeInformation.FrameworkDescription)
            : new(
                "runtime",
                DiagnosticsState.Fail,
                RuntimeInformation.FrameworkDescription,
                "Install the .NET 10 runtime.");

    public DiagnosticsCheck CheckDiscoveryDirectory()
    {
        _sensitive.Add(_directory);
        if (!Directory.Exists(_directory))
        {
            return new(
                "discovery-directory",
                DiagnosticsState.Warning,
                "Discovery directory has not been created.",
                "Start an instrumented app once to create it.");
        }

        try
        {
            _ = Directory.EnumerateFileSystemEntries(_directory).Take(1).ToArray();
            return new("discovery-directory", DiagnosticsState.Pass, "Discovery directory is readable.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new(
                "discovery-directory",
                DiagnosticsState.Fail,
                "Discovery directory is not readable.",
                "Restore current-user read/write access to the XamlMcp discovery directory.");
        }
    }

    public DiagnosticsCheck CheckDesktopInstances()
    {
        if (!Directory.Exists(_directory))
        {
            return NoDesktopInstances();
        }

        var before = DiscoveryCatalog.ReadEntries(_directory);
        foreach (var entry in before)
        {
            _sensitive.Add(entry.Instance.Token);
            _sensitive.Add(entry.Instance.PipeName);
        }
        var live = AppCatalog.ListLive(_directory);
        var stale = Math.Max(0, before.Count - live.Count);
        if (stale > 0)
        {
            return new(
                "desktop-instances",
                DiagnosticsState.Warning,
                $"Removed {stale} stale discovery record(s); found {live.Count} live app(s).",
                "Restart the affected app if it should still be discoverable.");
        }
        return live.Count == 0
            ? NoDesktopInstances()
            : new("desktop-instances", DiagnosticsState.Pass, $"Found {live.Count} instrumented app(s).");
    }

    public async Task<IReadOnlyList<DiagnosticsCheck>> CheckAttachmentAsync(
        DiagnosticsSelector selector,
        string? sourceName,
        CancellationToken cancellationToken)
    {
        var checks = new List<DiagnosticsCheck>();
        await using var session = new AgentSession(_directory);
        CapabilitiesDto capabilities;
        try
        {
            capabilities = selector.Pid is { } pid
                ? await session.AttachAsync(pid, cancellationToken).ConfigureAwait(false)
                : await session.AttachAsync(selector.InstanceId!, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return
            [
                new(
                "attachment",
                DiagnosticsState.Fail,
                "The selected app could not be authenticated.",
                "Run list-apps again and align the server and agent package versions."),
            ];
        }

        checks.Add(new(
            "attachment",
            DiagnosticsState.Pass,
            $"Authenticated to {capabilities.Product} protocol {capabilities.ProtocolVersion}."));
        try
        {
            checks.Add(await CheckSourceAsync(
                session.Require(), capabilities, sourceName, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            checks.Add(new(
                "source-location",
                DiagnosticsState.Fail,
                "The XAML source probe could not be completed.",
                "Choose a unique live framework name and retry --source-name."));
        }
        return checks;
    }

    public DiagnosticsCheck CheckDriver()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new(
                "driver",
                DiagnosticsState.Fail,
                "Native driver tools are Windows-only.",
                "Run the server on Windows or omit --driver.");
        }

        var driverPath = Path.Combine(AppContext.BaseDirectory, "driver", "XamlMcp.Driver.dll");
        _sensitive.Add(driverPath);
        return File.Exists(driverPath)
            ? new("driver", DiagnosticsState.Pass, "Native driver payload is available.")
            : new(
                "driver",
                DiagnosticsState.Fail,
                "Native driver payload is missing.",
                "Reinstall XamlMcp.Server and verify the tool package contents.");
    }

    public async Task<DiagnosticsCheck> CheckAdbAsync(CancellationToken cancellationToken)
    {
        try
        {
            var adbPath = AdbPathResolver.Resolve();
            if (Path.IsPathRooted(adbPath))
            {
                _sensitive.Add(adbPath);
            }
            var devices = await new AdbClient(adbPath).ListDevicesAsync(cancellationToken)
                .ConfigureAwait(false);
            var available = devices.Count(device => device.State == AdbDeviceState.Device);
            return available == 0
                ? new(
                    "adb",
                    DiagnosticsState.Warning,
                    "ADB is available, but no authorized Android device is online.",
                    "Start an emulator or authorize a connected device, then retry.")
                : new("adb", DiagnosticsState.Pass, $"ADB found {available} authorized device(s).");
        }
        catch (Exception exception) when (exception is Win32Exception
            or FileNotFoundException
            or InvalidOperationException)
        {
            return new(
                "adb",
                DiagnosticsState.Fail,
                "ADB could not be executed.",
                "Install Android SDK platform-tools and set ANDROID_SDK_ROOT.");
        }
    }

    private static DiagnosticsCheck NoDesktopInstances()
        => new(
            "desktop-instances",
            DiagnosticsState.Warning,
            "No instrumented desktop app is running.",
            "Start a supported app with its XamlMcp agent attached.");

    private static async Task<DiagnosticsCheck> CheckSourceAsync(
        AgentClient client,
        CapabilitiesDto capabilities,
        string? sourceName,
        CancellationToken cancellationToken)
    {
        var enabled = capabilities.Tools.TryGetValue("props.sourceLocation", out var value) && value;
        if (!enabled)
        {
            return new(
                "source-location",
                DiagnosticsState.Warning,
                "XAML source locations are unavailable for this attachment.",
                SourceRemediation(capabilities.FrameworkId));
        }
        if (sourceName is null)
        {
            return new(
                "source-location",
                DiagnosticsState.Pass,
                "The agent supports XAML source locations.");
        }

        var searchJson = await client.CallAsync(
            ProtocolMethods.Search,
            new SearchRequest { Name = sourceName, MaxResults = 2 },
            cancellationToken).ConfigureAwait(false);
        var search = searchJson.Deserialize<SearchResult>(InspectorJson.Options)
            ?? throw new JsonException("Search returned no result.");
        if (search.TotalMatches != 1 || search.Matches.Count != 1)
        {
            return new(
                "source-location",
                DiagnosticsState.Fail,
                $"Source probe name matched {search.TotalMatches} nodes.",
                "Choose a unique framework name and retry --source-name.");
        }

        var propsJson = await client.CallAsync(
            ProtocolMethods.GetProps,
            new PropsRequest
            {
                Target = new TargetDto
                {
                    SnapshotId = search.SnapshotId,
                    NodeId = search.Matches[0].NodeId,
                },
            },
            cancellationToken).ConfigureAwait(false);
        var props = propsJson.Deserialize<PropsResult>(InspectorJson.Options)
            ?? throw new JsonException("Props returned no result.");
        return props.SourceLocation is { } location
            ? new(
                "source-location",
                DiagnosticsState.Pass,
                $"Mapped the node to {location.Source}:{location.Line}:{location.Column}.")
            : new(
                "source-location",
                DiagnosticsState.Warning,
                "The selected node has no XAML source metadata.",
                SourceRemediation(capabilities.FrameworkId));
    }

    private static string SourceRemediation(string frameworkId) => frameworkId switch
    {
        "avalonia" => "Build Debug or set AvaloniaXamlCreateSourceInfo=true.",
        "maui" => "Enable Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics or set ENABLE_XAML_DIAGNOSTICS_SOURCE_INFO=1 before XAML objects are created.",
        _ => "Source mapping is not supported for this framework in this release.",
    };
}
