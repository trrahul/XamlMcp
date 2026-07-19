using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace XamlMcp.Maui.Nodes;

internal static class MauiNodeText
{
    private const int MaximumLength = 256;

    public static string? Extract(IVisualTreeElement node)
        => node switch
        {
            Label label => Text(label.Text, label.FormattedText),
            Button button => button.Text,
            Entry entry => entry.Text,
            Editor editor => editor.Text,
            SearchBar searchBar => searchBar.Text,
            Span span => span.Text,
            _ => null,
        };

    public static string? Truncate(string? text)
        => string.IsNullOrEmpty(text)
            ? text
            : text.Length <= MaximumLength ? text : text[..MaximumLength];

    private static string? Text(string? plain, FormattedString? formatted)
        => formatted is null
            ? plain
            : string.Concat(formatted.Spans.Select(span => span.Text));
}
