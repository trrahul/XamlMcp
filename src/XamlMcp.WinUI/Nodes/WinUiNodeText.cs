using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using XamlMcp.Protocol;

namespace XamlMcp.WinUI.Nodes;

/// <summary>Extracts bounded display text from common public WinUI control surfaces.</summary>
public static class WinUiNodeText
{
    /// <summary>Returns untruncated searchable text when a public control surface exposes it.</summary>
    public static string? Extract(DependencyObject node)
        => node switch
        {
            TextBlock textBlock => textBlock.Text,
            TextBox textBox => textBox.Text,
            RichEditBox richEditBox => richEditBox.Document is null ? null : ReadRichText(richEditBox),
            NumberBox numberBox => numberBox.Text,
            AutoSuggestBox autoSuggestBox => autoSuggestBox.Text,
            ComboBox { IsEditable: true } comboBox => comboBox.Text,
            ContentControl { Content: string content } => content,
            _ => null,
        };

    /// <summary>Truncates display text without splitting a UTF-16 surrogate pair.</summary>
    public static string? Truncate(string? text) => ProtocolText.TruncateDisplay(text);

    private static string ReadRichText(RichEditBox richEditBox)
    {
        richEditBox.Document.GetText(global::Microsoft.UI.Text.TextGetOptions.None, out var text);
        return text;
    }
}
