using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace XamlMcp.Wpf.Nodes;

/// <summary>Extracts bounded display text from common public WPF control surfaces.</summary>
public static class WpfNodeText
{
    /// <summary>Maximum UTF-16 units exposed in tree key properties.</summary>
    public const int DisplayLimit = 256;

    /// <summary>Returns untruncated searchable text when a public control surface exposes it.</summary>
    public static string? Extract(DependencyObject node)
        => node switch
        {
            TextBlock textBlock => textBlock.Text,
            TextBox textBox => textBox.Text,
            AccessText accessText => accessText.Text,
            Run run => run.Text,
            HeaderedContentControl { Header: string header } => header,
            ContentControl { Content: string content } => content,
            _ => null,
        };

    /// <summary>Truncates display text without splitting a UTF-16 surrogate pair.</summary>
    public static string? Truncate(string? text)
    {
        if (text is null || text.Length <= DisplayLimit)
        {
            return text;
        }

        var length = DisplayLimit;
        if (length > 0
            && char.IsHighSurrogate(text[length - 1])
            && length < text.Length
            && char.IsLowSurrogate(text[length]))
        {
            length--;
        }

        return text[..length] + "…";
    }
}
