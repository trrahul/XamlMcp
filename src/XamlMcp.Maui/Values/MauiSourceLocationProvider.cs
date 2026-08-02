using Microsoft.Maui;
using XamlMcp.Agent.Hosting.SourceLocations;
using XamlMcp.Protocol;

namespace XamlMcp.Maui.Values;

internal static class MauiSourceLocationProvider
{
    private const string DiagnosticsSwitch = "Microsoft.Maui.RuntimeFeature.EnableDiagnostics";
    private const string MauiDiagnosticsSwitch = "Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics";

    public static bool DiagnosticsEnabled()
        => DiagnosticsEnabled(
            name => AppContext.TryGetSwitch(name, out var enabled) ? enabled : null,
            Environment.GetEnvironmentVariable("ENABLE_XAML_DIAGNOSTICS_SOURCE_INFO"));

    internal static bool DiagnosticsEnabled(
        Func<string, bool?> readSwitch,
        string? environmentValue)
    {
        ArgumentNullException.ThrowIfNull(readSwitch);
        var runtimeEnabled = readSwitch(MauiDiagnosticsSwitch)
            ?? readSwitch(DiagnosticsSwitch)
            ?? false;

        return runtimeEnabled || string.Equals(
            environmentValue,
            "1",
            StringComparison.Ordinal);
    }

    public static SourceLocationDto? Get(object node)
    {
        var source = VisualDiagnostics.GetSourceInfo(node);
        return source is null
            ? null
            : SourceLocationFormatter.Format(
                source.SourceUri,
                source.LineNumber,
                source.LinePosition,
                Environment.GetEnvironmentVariable("XAML_MCP_SOURCE_ROOT"),
                Environment.CurrentDirectory);
    }
}
