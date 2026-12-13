namespace XamlMcp.Protocol;

/// <summary>The JSON-RPC wire method names shared by the server's call sites and every agent's
/// routing table. Values are wire contract - never rename, only add.</summary>
public static class ProtocolMethods
{
    /// <summary>Walks the visual or logical tree, minting a new snapshot.</summary>
    public const string GetTree = "getTree";

    /// <summary>Searches the current tree by type/name/class/text, minting a new snapshot.</summary>
    public const string Search = "search";

    /// <summary>Returns the visual-parent chain of one node, nearest ancestor first.</summary>
    public const string GetAncestors = "getAncestors";

    /// <summary>Enumerates a node's properties, automation patterns, and command slots.</summary>
    public const string GetProps = "getProps";

    /// <summary>Writes one property on a node, optionally clearing it instead.</summary>
    public const string SetProp = "setProp";

    /// <summary>Returns the resolved style frames applied to a node.</summary>
    public const string GetStyles = "getStyles";

    /// <summary>Returns active bindings, DataContext origin, and template identity for one node.</summary>
    public const string GetBindings = "getBindings";

    /// <summary>Returns bounded binding and dispatcher failures after an attachment-scoped cursor.</summary>
    public const string GetFailures = "getFailures";

    /// <summary>Enumerates resources visible to a node (or the whole app if no node is given).</summary>
    public const string GetResources = "getResources";

    /// <summary>Renders a node (or the first app root) to PNG.</summary>
    public const string Screenshot = "screenshot";

    /// <summary>Waits for a target state without blocking the framework dispatcher.</summary>
    public const string WaitFor = "waitFor";

    /// <summary>Returns the ordered visual stack at root-logical coordinates.</summary>
    public const string HitTest = "hitTest";

    /// <summary>Returns declared and currently active pseudo-classes on a node.</summary>
    public const string GetPseudoClasses = "getPseudoClasses";

    /// <summary>Adds or removes a pseudo-class on a node.</summary>
    public const string PseudoClass = "pseudoClass";

    /// <summary>Synthesizes one pointer/keyboard/text input.</summary>
    public const string Input = "input";

    /// <summary>Invokes an automation pattern (or a command slot) on a node.</summary>
    public const string InvokeAction = "invokeAction";

    /// <summary>Lists the opaque asset identifiers discoverable through the attached agent.</summary>
    public const string GetAssets = "getAssets";

    /// <summary>Reads one asset by the opaque identifier returned from <see cref="GetAssets"/>.</summary>
    public const string OpenAsset = "openAsset";

    /// <summary>Returns the agent's capabilities descriptor; handled outside each routing table.</summary>
    public const string GetCapabilities = "getCapabilities";
}
