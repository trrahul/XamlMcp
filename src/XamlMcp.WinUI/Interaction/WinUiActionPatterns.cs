using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;

namespace XamlMcp.WinUI.Interaction;

internal static class WinUiActionPatterns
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

    public static IReadOnlyList<string> Discover(UIElement element, bool hasCommandSlot)
    {
        var peer = FrameworkElementAutomationPeer.CreatePeerForElement(element);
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
                catch (Exception) { }
            }
        }
        if (hasCommandSlot)
        {
            result.Add(Command);
        }
        return result;
    }
}
