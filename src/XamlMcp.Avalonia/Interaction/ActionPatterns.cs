using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace XamlMcp.Avalonia.Interaction;

/// <summary>The action-pattern vocabulary: discovery advertises exactly what dispatch accepts (design A2).</summary>
internal static class ActionPatterns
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

    // GetProvider is generic-only, so the table is (probe, verbs) rather than (Type, verbs).
    public static readonly IReadOnlyList<(Func<AutomationPeer, bool> IsSupported, string[] Verbs)>
        ProviderVerbs =
        [
            (peer => peer.GetProvider<IInvokeProvider>() is not null, [Invoke]),
            (peer => peer.GetProvider<IToggleProvider>() is not null, [Toggle]),
            (peer => peer.GetProvider<IValueProvider>() is not null, [Value]),
            (peer => peer.GetProvider<IRangeValueProvider>() is not null, [RangeValue]),
            (peer => peer.GetProvider<IExpandCollapseProvider>() is not null, [Expand, Collapse]),
            (peer => peer.GetProvider<ISelectionItemProvider>() is not null,
                [Select, AddToSelection, RemoveFromSelection]),
            (peer => peer.GetProvider<IScrollProvider>() is not null, [Scroll]),
        ];
}
