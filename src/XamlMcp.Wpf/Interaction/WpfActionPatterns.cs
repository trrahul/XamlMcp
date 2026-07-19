using System.Windows;
using System.Windows.Automation.Peers;

namespace XamlMcp.Wpf.Interaction;

/// <summary>Single source of truth for WPF action discovery and dispatch names.</summary>
internal static class WpfActionPatterns
{
    public const string Invoke = "invoke";
    public const string Toggle = "toggle";
    public const string Value = "value";
    public const string RangeValue = "rangeValue";
    public const string Expand = "expand";
    public const string Collapse = "collapse";
    public const string Select = "select";
    public const string AddToSelection = "addToSelection";
    public const string RemoveFromSelection = "removeFromSelection";
    public const string Scroll = "scroll";
    public const string Command = "command";

    private static readonly (PatternInterface Pattern, string[] Verbs)[] s_providerVerbs =
    [
        (PatternInterface.Invoke, [Invoke]),
        (PatternInterface.Toggle, [Toggle]),
        (PatternInterface.Value, [Value]),
        (PatternInterface.RangeValue, [RangeValue]),
        (PatternInterface.ExpandCollapse, [Expand, Collapse]),
        (PatternInterface.SelectionItem, [Select, AddToSelection, RemoveFromSelection]),
        (PatternInterface.Scroll, [Scroll]),
    ];

    /// <summary>Returns the public peer patterns that dispatch can execute.</summary>
    public static IReadOnlyList<string> Discover(UIElement element)
    {
        var peer = UIElementAutomationPeer.CreatePeerForElement(element);
        var result = new List<string>();
        if (peer is not null)
        {
            foreach (var (pattern, verbs) in s_providerVerbs)
            {
                try
                {
                    if (peer.GetPattern(pattern) is not null)
                    {
                        result.AddRange(verbs);
                    }
                }
                catch (Exception)
                {
                    // Third-party peers must not abort props enumeration.
                }
            }
        }
        if (WpfCommandSlots.Discover(element).Count != 0)
        {
            result.Add(Command);
        }
        return result;
    }
}
