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
    {
        if (text is not { Length: > MaxDisplayLength })
        {
            return text;
        }

        // Back off one unit when the cut would strand a high surrogate - an unpaired
        // surrogate serializes as mojibake.
        var cut = char.IsHighSurrogate(text[MaxDisplayLength - 1]) ? MaxDisplayLength - 1 : MaxDisplayLength;
        return string.Concat(text.AsSpan(0, cut), "…");
    }
}
