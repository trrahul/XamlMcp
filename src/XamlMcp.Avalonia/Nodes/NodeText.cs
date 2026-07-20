using Avalonia;
using Avalonia.Controls;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>Defines what counts as a node's text content and how it is truncated for display.</summary>
internal static class NodeText
{
    // Cap on displayed text values; extraction stays untruncated so search matching and
    // change detection see the full string - truncating first hides tail-only differences.
    public const int MaxDisplayLength = ProtocolText.DisplayLength;

    public static string? Extract(AvaloniaObject node)
        => node switch
        {
            TextBlock textBlock => textBlock.Text,
            TextBox textBox => textBox.Text,
            ContentControl { Content: string content } => content,
            _ => null,
        };

    public static string? Truncate(string? text) => ProtocolText.TruncateDisplay(text);
}
