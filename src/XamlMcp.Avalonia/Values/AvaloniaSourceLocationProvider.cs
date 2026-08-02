using Avalonia.Markup.Xaml.Diagnostics;
using XamlMcp.Agent.Hosting.SourceLocations;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Values;

internal static class AvaloniaSourceLocationProvider
{
    public static SourceLocationDto? Get(object node)
    {
        var source = XamlSourceInfo.GetXamlSourceInfo(node);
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
