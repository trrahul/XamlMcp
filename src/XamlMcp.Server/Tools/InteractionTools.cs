using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using XamlMcp.Driver.Contracts;
using XamlMcp.Protocol;

namespace XamlMcp.Server.Tools;

/// <summary>Four mutating tools: pseudo-class toggle, property write, input synthesis, automation invoke.</summary>
[McpServerToolType]
public sealed class InteractionTools
{
    // The shared observe-cycle caveat tail on every mutating tool description; the verb is
    // spliced between the two halves (attribute args must be const expressions).
    private const string CaveatPrefix =
        "Each call waits settleMs (default 250 ms) to observe effects; pass settleMs: 0 or " +
        "observe: false for rapid sequences. Requesting a non-\"none\" snapshot mints a fresh " +
        "scoped snapshot and invalidates every previously issued nodeId. The result may report " +
        "outcome-indeterminate if the ";
    private const string CaveatSuffix =
        " timed out after it started - the mutation may still have applied; re-query before " +
        "trusting state.";

    private const string ObserveDescription =
        "False skips the fingerprint/settle/diff observe cycle entirely.";
    private const string SettlePrefix = "Quiet period after the ";
    private const string SettleSuffix = " before the second fingerprint, in ms; 0..5000.";
    private const string SnapshotDescription =
        "\"none\" | \"targetSubtree\" | \"window\" - a value other than \"none\" mints a fresh " +
        "scoped snapshot and invalidates every previously issued nodeId.";
    private const string PixelHashDescription =
        "Also compare a per-window pixel hash via the render path.";

    private readonly AgentSession _session;
    private readonly IDriverHost _driver;

    /// <summary>Creates the tool, bound to the server's single <see cref="AgentSession"/>.</summary>
    public InteractionTools(AgentSession session, IDriverHost? driver = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _driver = driver ?? new NullDriverHost("no driver configured");
    }

    /// <summary>Writes one property on a node, optionally clearing it instead.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="SetPropResult"/>.</returns>
    /// <exception cref="McpException">No app attached, stale ref, or the agent rejected the request.</exception>
    [McpServerTool(Name = "set-prop")]
    [Description(
        "Writes one property on a node (from tree/search); unset clears the local value instead " +
        "of writing one. " + CaveatPrefix + "write" + CaveatSuffix)]
    public Task<string> SetProp(
        [Description("The node's snapshotId, from tree/search.")] long snapshotId,
        [Description("The node's id, from tree/search.")] int nodeId,
        [Description("The property name (ordinal match against the attached framework's property system).")] string name,
        [Description("Owner type short name; needed only when name is ambiguous across several distinct registered properties.")] string? owner = null,
        [Description("The value to write, as text; ignored when unset is true.")] string? value = null,
        [Description("The kind of value (e.g. \"string\", \"number\", \"boolean\", \"enum\", \"color\"); default \"string\".")] string valueKind = "string",
        [Description("True clears the local value (ClearValue) instead of writing value; wins over value/valueKind.")] bool unset = false,
        [Description(ObserveDescription)] bool observe = true,
        [Description(SettlePrefix + "write" + SettleSuffix)] int settleMs = 250,
        [Description(SnapshotDescription)] string snapshot = "none",
        [Description(PixelHashDescription)] bool pixelHash = false,
        CancellationToken cancellationToken = default)
    {
        var request = new SetPropRequest
        {
            Ref = new NodeRef(snapshotId, nodeId),
            Owner = owner,
            Name = name,
            Value = BuildValue(value, valueKind, unset),
            Observe = ToolCall.BuildObserve(observe, settleMs, snapshot, pixelHash),
        };
        return Forward("setProp", request, cancellationToken);
    }

    /// <summary>Adds or removes a pseudo-class on a node.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="PseudoClassResult"/>.</returns>
    /// <exception cref="McpException">No app attached, stale ref, or the agent rejected the request.</exception>
    [McpServerTool(Name = "pseudo-class")]
    [Description(
        "Adds or removes a pseudo-class (e.g. \":pressed\") on a node (from tree/search); a " +
        "missing leading ':' is added. " + CaveatPrefix + "toggle" + CaveatSuffix)]
    public Task<string> PseudoClass(
        [Description("The node's snapshotId, from tree/search.")] long snapshotId,
        [Description("The node's id, from tree/search.")] int nodeId,
        [Description("The pseudo-class name, e.g. \":pressed\" or \"pressed\".")] string name,
        [Description("True adds the pseudo-class, false removes it.")] bool on,
        [Description(ObserveDescription)] bool observe = true,
        [Description(SettlePrefix + "toggle" + SettleSuffix)] int settleMs = 250,
        [Description(SnapshotDescription)] string snapshot = "none",
        [Description(PixelHashDescription)] bool pixelHash = false,
        CancellationToken cancellationToken = default)
    {
        var request = new PseudoClassRequest
        {
            Ref = new NodeRef(snapshotId, nodeId),
            Name = name,
            On = on,
            Observe = ToolCall.BuildObserve(observe, settleMs, snapshot, pixelHash),
        };
        return Forward("pseudoClass", request, cancellationToken);
    }

    /// <summary>Synthesizes one pointer/keyboard/text input.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="InputResult"/>.</returns>
    /// <exception cref="McpException">No app attached, bad ref pair, or the request was rejected.</exception>
    [McpServerTool(Name = "input")]
    [Description(
        "Synthesizes one pointer/keyboard/text input: click/move/wheel need a ref or root x/y; " +
        "key/type act on keyboard focus. mechanism \"routed\" (default) hit-tests and RaiseEvents " +
        "on the target, reporting the ref'd node; mechanism \"raw\" (capability-gated) injects " +
        "through the real input pipeline and always attributes the input to the top-level root, not the " +
        "leaf node. " + CaveatPrefix + "input" + CaveatSuffix)]
    public Task<string> Input(
        [Description("\"click\" | \"move\" | \"wheel\" | \"key\" | \"type\".")] string kind,
        [Description("Target node's snapshotId, from tree/search; omit with nodeId to position on the primary root.")] long? snapshotId = null,
        [Description("Target node's id, from tree/search; omit with snapshotId to position on the primary root.")] int? nodeId = null,
        [Description("Root coordinates; required when no ref is given for click/move/wheel.")] double? x = null,
        [Description("Root coordinates; required when no ref is given for click/move/wheel.")] double? y = null,
        [Description("Click: \"left\" | \"right\" | \"middle\".")] string button = "left",
        [Description("Click: baked into the press args (no repeat loop).")] int clickCount = 1,
        [Description("Wheel delta on the X axis.")] double deltaX = 0,
        [Description("Wheel delta on the Y axis.")] double deltaY = 0,
        [Description("A protocol key name; agents map unavailable defined names to unsupported-capability.")] string? key = null,
        [Description("Key: \"down\" | \"up\" | \"press\" (= down+up).")] string direction = "press",
        [Description("Type: the text to insert.")] string? text = null,
        [Description("Comma list of control|shift|alt|meta.")] string modifiers = "",
        [Description("\"routed\" (default) | \"raw\" (raw is capability-gated).")] string mechanism = "routed",
        [Description(ObserveDescription)] bool observe = true,
        [Description(SettlePrefix + "input" + SettleSuffix)] int settleMs = 250,
        [Description(SnapshotDescription)] string snapshot = "none",
        [Description(PixelHashDescription)] bool pixelHash = false,
        CancellationToken cancellationToken = default)
    {
        var request = new InputRequest
        {
            Ref = ToolCall.OptionalRef(snapshotId, nodeId),
            Kind = kind,
            X = x,
            Y = y,
            Button = button,
            ClickCount = clickCount,
            DeltaX = deltaX,
            DeltaY = deltaY,
            Key = key,
            Direction = direction,
            Text = text,
            Modifiers = modifiers,
            Mechanism = mechanism,
            Observe = ToolCall.BuildObserve(observe, settleMs, snapshot, pixelHash),
        };
        return Forward("input", request, cancellationToken);
    }

    /// <summary>Invokes an automation pattern (or a command slot) on a node.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="ActionResult"/>.</returns>
    /// <exception cref="McpException">No app attached, stale ref, or the agent rejected the request.</exception>
    [McpServerTool(Name = "action")]
    [Description(
        "Invokes an automation pattern - invoke | toggle | value | rangeValue | expand | " +
        "collapse | select | addToSelection | removeFromSelection | scroll | command - on a node " +
        "(from tree/search); props reports which patterns and command slots a node supports. " +
        CaveatPrefix + "action" + CaveatSuffix)]
    public Task<string> Action(
        [Description("The node's snapshotId, from tree/search.")] long snapshotId,
        [Description("The node's id, from tree/search.")] int nodeId,
        [Description("invoke | toggle | value | rangeValue | expand | collapse | select | addToSelection | removeFromSelection | scroll | command.")] string pattern,
        [Description("value: the text to set; rangeValue: parsed as double; command: optional parameter override.")] string? args = null,
        [Description("The kind of args (e.g. \"string\", \"number\"); default \"string\".")] string argsKind = "string",
        [Description("Command-slot selection when ambiguous.")] string? commandProperty = null,
        [Description("Command-slot selection when ambiguous.")] string? commandOwner = null,
        [Description("scroll: horizontal percent 0..100; omit for no horizontal scroll.")] double? scrollHorizontal = null,
        [Description("scroll: vertical percent 0..100; omit for no vertical scroll.")] double? scrollVertical = null,
        [Description(ObserveDescription)] bool observe = true,
        [Description(SettlePrefix + "action" + SettleSuffix)] int settleMs = 250,
        [Description(SnapshotDescription)] string snapshot = "none",
        [Description(PixelHashDescription)] bool pixelHash = false,
        CancellationToken cancellationToken = default)
    {
        var request = new ActionRequest
        {
            Ref = new NodeRef(snapshotId, nodeId),
            Pattern = pattern,
            Args = args is null ? null : BuildValue(args, argsKind, unset: false),
            CommandProperty = commandProperty,
            CommandOwner = commandOwner,
            ScrollHorizontal = scrollHorizontal,
            ScrollVertical = scrollVertical,
            Observe = ToolCall.BuildObserve(observe, settleMs, snapshot, pixelHash),
        };
        return Forward("invokeAction", request, cancellationToken);
    }

    // The one chokepoint every mutating tool forwards through: the driver baseline must be
    // snapshotted BEFORE the agent call so dialog-wait can match only dialogs that appear after
    // it (design §dialog-wait, baseline-then-delta) - a tool bypassing this breaks that contract.
    private Task<string> Forward(string method, object request, CancellationToken cancellationToken)
    {
        _driver.NoteBaseline();
        return ToolCall.CallAsync(_session, method, request, cancellationToken);
    }

    /// <summary>Builds the wire ValueDto for set-prop/action; unset wins over kind/text.</summary>
    /// <exception cref="McpException">kind is numeric, names Unset, or isn't a defined ValueKind member.</exception>
    private static ValueDto BuildValue(string? text, string kind, bool unset)
    {
        if (unset)
        {
            return new ValueDto(ValueKind.Unset, null, null, null, false);
        }

        // ValueKind.Unset is a defined member, so IsDefined alone would wave it through; reject it
        // explicitly since valueKind: "unset" almost certainly meant the unset parameter instead.
        if (string.Equals(kind, nameof(ValueKind.Unset), StringComparison.OrdinalIgnoreCase))
        {
            throw new McpException(
                $"invalid-query: valueKind '{kind}' is not a settable kind - pass unset: true to clear the value instead.");
        }

        // Enum.TryParse accepts numeric strings and comma-separated member lists (summed, even for
        // non-[Flags] enums) that IsDefined alone wouldn't catch, so both must be rejected first.
        if (int.TryParse(kind, out _)
            || kind.Contains(',')
            || !Enum.TryParse<ValueKind>(kind, ignoreCase: true, out var parsed)
            || !Enum.IsDefined(parsed))
        {
            throw new McpException($"invalid-query: unknown valueKind '{kind}'");
        }

        return new ValueDto(parsed, text, null, null, false);
    }
}
