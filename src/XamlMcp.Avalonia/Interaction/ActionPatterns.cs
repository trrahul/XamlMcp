using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace XamlMcp.Avalonia.Interaction;

/// <summary>The action-pattern vocabulary: discovery advertises exactly what dispatch accepts.</summary>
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
            (peer => ResolveWorkingScrollProvider(peer) is not null, [Scroll]),
        ];

    /// <summary>The scroll provider that will actually scroll, or null when there is none.</summary>
    // Upstream Avalonia gap (both the 11.3.18 and 12.x lines - see _reference/Avalonia{-11}/
    // src/Avalonia.Controls/Automation/Peers/ItemsControlAutomationPeer.cs): that peer's
    // Scroll/SetScrollPercent read a private _scroller field only its never-called Scroller
    // property would populate, so when the RESOLVED provider is the peer itself the verbs would
    // silently no-op. Keyed on the provider object, not the peer type: a subclass forwarding
    // IScrollProvider to a working object passes. Known residual (accepted at the M12 gate): a
    // subclass that fixes the base methods instead - evaluating the protected Scroller property
    // or re-implementing IScrollProvider on itself - still IS the peer and is misclassified as
    // dead (scroll omitted + typed cannot-execute); detecting "the field got populated" is not
    // possible from outside. Single-sourced here so discovery and dispatch cannot drift (A2:
    // props advertises exactly what action accepts).
    public static IScrollProvider? ResolveWorkingScrollProvider(AutomationPeer peer)
        => peer.GetProvider<IScrollProvider>() is { } provider
           && provider is not ItemsControlAutomationPeer
            ? provider
            : null;
}
