using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using XamlMcp.Protocol;

namespace XamlMcp.Wpf.Nodes;

/// <summary>Extracts bounded display text from common public WPF control surfaces.</summary>
public static class WpfNodeText
{
    /// <summary>Maximum UTF-16 units exposed in tree key properties.</summary>
    public const int DisplayLimit = ProtocolText.DisplayLength;

    /// <summary>Returns untruncated searchable text when a public control surface exposes it.</summary>
    public static string? Extract(DependencyObject node)
        => node switch
        {
            TextBlock textBlock => textBlock.Text,
            TextBox textBox => textBox.Text,
            AccessText accessText => accessText.Text,
            Run run => run.Text,
            HeaderedItemsControl { Header: string header } => header,
            HeaderedContentControl { Header: string header } => header,
            ContentControl { Content: string content } => content,
            _ => null,
        };

    /// <summary>Truncates display text without splitting a UTF-16 surrogate pair.</summary>
    public static string? Truncate(string? text) => ProtocolText.TruncateDisplay(text);

    /// <summary>Returns the public x:Name of a FrameworkElement or FrameworkContentElement, or null.</summary>
    public static string? Name(DependencyObject node)
        => node switch
        {
            FrameworkElement frameworkElement => frameworkElement.Name,
            FrameworkContentElement contentElement => contentElement.Name,
            _ => null,
        };

    /// <summary>Returns "TypeName" or "TypeName#Name" when the node carries an x:Name.</summary>
    public static string Describe(DependencyObject node)
    {
        var typeName = node.GetType().Name;
        var name = Name(node);
        return string.IsNullOrEmpty(name) ? typeName : $"{typeName}#{name}";
    }
}
