using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using XamlMcp.Protocol;

namespace XamlMcp.Server.Tools;

/// <summary>
/// The four mutating tools (design §8.2/§8.3): toggling a pseudo-class, writing a property,
/// synthesizing input, and invoking an automation pattern. Each accepts the §8.5 observe
/// quartet (<c>observe</c>/<c>settleMs</c>/<c>snapshot</c>/<c>pixelHash</c>), mapped to an
/// <see cref="ObserveOptionsDto"/> that is omitted entirely from the wire request when every
/// quartet value is the default - the agent's dispatch treats a null <c>observe</c> as "observe
/// with defaults", so a null-vs-default distinction on the wire would be meaningless noise.
/// </summary>
[McpServerToolType]
public sealed class InteractionTools
{
    private readonly AgentSession _session;

    /// <summary>Creates the tool, bound to the server's single <see cref="AgentSession"/>.</summary>
    public InteractionTools(AgentSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    /// <summary>Writes one property on a node, optionally clearing it instead.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="SetPropResult"/>.</returns>
    /// <exception cref="McpException">
    /// No app is attached; the ref is stale; or the agent rejected the request (see <see cref="ToolCall"/>).
    /// </exception>
    [McpServerTool(Name = "set-prop")]
    [Description(
        "Writes one property on a node (from tree/search); unset clears the local value instead " +
        "of writing one. Each call waits settleMs (default 250 ms) to observe effects; pass " +
        "settleMs: 0 or observe: false for rapid sequences. Requesting a non-\"none\" snapshot " +
        "mints a fresh scoped snapshot and invalidates every previously issued nodeId. The " +
        "result may report outcome-indeterminate if the write timed out after it started - the " +
        "mutation may still have applied; re-query before trusting state.")]
    public Task<string> SetProp(
        [Description("The node's snapshotId, from tree/search.")] long snapshotId,
        [Description("The node's id, from tree/search.")] int nodeId,
        [Description("The property name (ordinal match against AvaloniaProperty.Name).")] string name,
        [Description("Owner type short name; needed only when name is ambiguous across several distinct registered properties.")] string? owner = null,
        [Description("The value to write, as text; ignored when unset is true.")] string? value = null,
        [Description("The kind of value (e.g. \"string\", \"number\", \"boolean\", \"enum\", \"color\"); default \"string\".")] string valueKind = "string",
        [Description("True clears the local value (ClearValue) instead of writing value; wins over value/valueKind.")] bool unset = false,
        [Description("False skips the fingerprint/settle/diff observe cycle entirely.")] bool observe = true,
        [Description("Quiet period after the write before the second fingerprint, in ms; 0..5000.")] int settleMs = 250,
        [Description("\"none\" | \"targetSubtree\" | \"window\" - a value other than \"none\" mints a fresh scoped snapshot and invalidates every previously issued nodeId.")] string snapshot = "none",
        [Description("Also compare a per-window pixel hash via the render path.")] bool pixelHash = false,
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
        return ToolCall.CallAsync(_session, "setProp", request, cancellationToken);
    }

    /// <summary>Adds or removes a pseudo-class on a node.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="PseudoClassResult"/>.</returns>
    /// <exception cref="McpException">
    /// No app is attached; the ref is stale; or the agent rejected the request (see <see cref="ToolCall"/>).
    /// </exception>
    [McpServerTool(Name = "pseudo-class")]
    [Description(
        "Adds or removes a pseudo-class (e.g. \":pressed\") on a node (from tree/search); a " +
        "missing leading ':' is added. Each call waits settleMs (default 250 ms) to observe " +
        "effects; pass settleMs: 0 or observe: false for rapid sequences. Requesting a " +
        "non-\"none\" snapshot mints a fresh scoped snapshot and invalidates every previously " +
        "issued nodeId. The result may report outcome-indeterminate if the toggle timed out " +
        "after it started - the mutation may still have applied; re-query before trusting state.")]
    public Task<string> PseudoClass(
        [Description("The node's snapshotId, from tree/search.")] long snapshotId,
        [Description("The node's id, from tree/search.")] int nodeId,
        [Description("The pseudo-class name, e.g. \":pressed\" or \"pressed\".")] string name,
        [Description("True adds the pseudo-class, false removes it.")] bool on,
        [Description("False skips the fingerprint/settle/diff observe cycle entirely.")] bool observe = true,
        [Description("Quiet period after the toggle before the second fingerprint, in ms; 0..5000.")] int settleMs = 250,
        [Description("\"none\" | \"targetSubtree\" | \"window\" - a value other than \"none\" mints a fresh scoped snapshot and invalidates every previously issued nodeId.")] string snapshot = "none",
        [Description("Also compare a per-window pixel hash via the render path.")] bool pixelHash = false,
        CancellationToken cancellationToken = default)
    {
        var request = new PseudoClassRequest
        {
            Ref = new NodeRef(snapshotId, nodeId),
            Name = name,
            On = on,
            Observe = ToolCall.BuildObserve(observe, settleMs, snapshot, pixelHash),
        };
        return ToolCall.CallAsync(_session, "pseudoClass", request, cancellationToken);
    }

    /// <summary>Synthesizes one pointer/keyboard/text input.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="InputResult"/>.</returns>
    /// <exception cref="McpException">
    /// No app is attached; <paramref name="snapshotId"/>/<paramref name="nodeId"/> were supplied
    /// one without the other; or the agent rejected the request (see <see cref="ToolCall"/>).
    /// </exception>
    [McpServerTool(Name = "input")]
    [Description(
        "Synthesizes one pointer/keyboard/text input: click/move/wheel need a ref or root x/y; " +
        "key/type act on keyboard focus. mechanism \"routed\" (default) hit-tests and RaiseEvents " +
        "on the target, reporting the ref'd node; mechanism \"raw\" (capability-gated) injects " +
        "through the real input pipeline and always attributes the input to the TopLevel, not the " +
        "leaf node. Each call waits settleMs (default 250 ms) to observe effects; pass settleMs: " +
        "0 or observe: false for rapid sequences. Requesting a non-\"none\" snapshot mints a " +
        "fresh scoped snapshot and invalidates every previously issued nodeId. The result may " +
        "report outcome-indeterminate if the input timed out after it started - the mutation may " +
        "still have applied; re-query before trusting state.")]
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
        [Description("Key: an Avalonia Key enum name, e.g. \"Enter\".")] string? key = null,
        [Description("Key: \"down\" | \"up\" | \"press\" (= down+up).")] string direction = "press",
        [Description("Type: the text to insert.")] string? text = null,
        [Description("Comma list of control|shift|alt|meta.")] string modifiers = "",
        [Description("\"routed\" (default) | \"raw\" (raw is capability-gated).")] string mechanism = "routed",
        [Description("False skips the fingerprint/settle/diff observe cycle entirely.")] bool observe = true,
        [Description("Quiet period after the input before the second fingerprint, in ms; 0..5000.")] int settleMs = 250,
        [Description("\"none\" | \"targetSubtree\" | \"window\" - a value other than \"none\" mints a fresh scoped snapshot and invalidates every previously issued nodeId.")] string snapshot = "none",
        [Description("Also compare a per-window pixel hash via the render path.")] bool pixelHash = false,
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
        return ToolCall.CallAsync(_session, "input", request, cancellationToken);
    }

    /// <summary>Invokes an automation pattern (or a command slot) on a node.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="ActionResult"/>.</returns>
    /// <exception cref="McpException">
    /// No app is attached; the ref is stale; or the agent rejected the request (see <see cref="ToolCall"/>).
    /// </exception>
    [McpServerTool(Name = "action")]
    [Description(
        "Invokes an automation pattern - invoke | toggle | value | rangeValue | expand | " +
        "collapse | select | addToSelection | removeFromSelection | scroll | command - on a node " +
        "(from tree/search); props reports which patterns and command slots a node supports. " +
        "Each call waits settleMs (default 250 ms) to observe effects; pass settleMs: 0 or " +
        "observe: false for rapid sequences. Requesting a non-\"none\" snapshot mints a fresh " +
        "scoped snapshot and invalidates every previously issued nodeId. The result may report " +
        "outcome-indeterminate if the action timed out after it started - the mutation may still " +
        "have applied; re-query before trusting state.")]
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
        [Description("False skips the fingerprint/settle/diff observe cycle entirely.")] bool observe = true,
        [Description("Quiet period after the action before the second fingerprint, in ms; 0..5000.")] int settleMs = 250,
        [Description("\"none\" | \"targetSubtree\" | \"window\" - a value other than \"none\" mints a fresh scoped snapshot and invalidates every previously issued nodeId.")] string snapshot = "none",
        [Description("Also compare a per-window pixel hash via the render path.")] bool pixelHash = false,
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
        return ToolCall.CallAsync(_session, "invokeAction", request, cancellationToken);
    }

    /// <summary>
    /// Builds the wire <see cref="ValueDto"/> for <c>set-prop</c>/<c>action</c>: <paramref
    /// name="unset"/> wins over everything else (design §7.1 - clearing a local value never
    /// needs a payload), otherwise <paramref name="kind"/> selects the <see cref="ValueKind"/>
    /// and <paramref name="text"/> becomes its text form.
    /// </summary>
    /// <exception cref="McpException">
    /// <paramref name="kind"/> parses as a number, names <see cref="ValueKind.Unset"/>, or does
    /// not otherwise name a defined <see cref="ValueKind"/> member.
    /// </exception>
    private static ValueDto BuildValue(string? text, string kind, bool unset)
    {
        if (unset)
        {
            return new ValueDto(ValueKind.Unset, null, null, null, false);
        }

        // ValueKind.Unset is a defined member, so IsDefined alone would wave it through - but a
        // caller passing valueKind: "unset" almost certainly meant the unset parameter, not this
        // kind, and deserves a message that says so rather than the generic one below.
        if (string.Equals(kind, nameof(ValueKind.Unset), StringComparison.OrdinalIgnoreCase))
        {
            throw new McpException(
                $"invalid-query: valueKind '{kind}' is not a settable kind - pass unset: true to clear the value instead.");
        }

        // Enum.TryParse also accepts numeric strings (e.g. "20" -> the undefined member
        // (ValueKind)20, or "3" -> the defined-but-surely-unintended ValueKind.String) without
        // ever consulting IsDefined, so a bare integral string must be rejected before the parse
        // even runs - IsDefined alone would still let a numeric string matching a real member
        // (like "3") through. It ALSO accepts comma-separated member lists even for non-[Flags]
        // enums, summing their values ("Boolean, Number" -> 3 == the defined String member), so
        // composites must be rejected too - only a single member name is a valid input.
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
