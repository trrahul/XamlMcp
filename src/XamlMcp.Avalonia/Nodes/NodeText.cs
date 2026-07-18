using Avalonia;
using Avalonia.Controls;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>The shared text-ish content rule for tree walks and fingerprints.</summary>
internal static class NodeText
{
    // Cap on displayed text values; extraction stays untruncated so search matching and
    // change detection see the full string - truncating first hides tail-only differences.
    public const int MaxDisplayLength = 256;

    public static string? Extract(AvaloniaObject node)
        => node switch
        {
            TextBlock textBlock => textBlock.Text,
            TextBox textBox => textBox.Text,
            ContentControl { Content: string content } => content,
            _ => null,
        };

    public static string? Truncate(string? text)
        => text is { Length: > MaxDisplayLength }
            ? string.Concat(text.AsSpan(0, MaxDisplayLength), "…")
            : text;
}
