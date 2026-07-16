using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;

namespace AvaloniaAiInspector.Agent.Compat;

/// <summary>
/// The Compat shim layer (design §5.3): resolves every Tier-S member once against the
/// <b>loaded</b> Avalonia version and exposes the outcome as delegates + capability flags.
/// Created once per attach.
/// </summary>
public sealed class AvaloniaCompat
{
    private AvaloniaCompat(Version avaloniaVersion)
    {
        AvaloniaVersion = avaloniaVersion;
        GetInputRoot = InputCompat.ResolveInputRoot();
        CreatePointerEvent = InputCompat.ResolvePointerEventFactory();
        CreateKeyEvent = InputCompat.ResolveKeyEventFactory();
        CreateTextEvent = InputCompat.ResolveTextEventFactory();
        SendRawInput = InputCompat.ResolveSendRawInput();
        GetAppliedStyleFrames = StyleDiagnosticsCompat.ResolveGetAppliedStyleFrames();
    }

    /// <summary>Assembly version of the Avalonia.Base actually loaded in this process.</summary>
    public Version AvaloniaVersion { get; }

    /// <summary>Live input root of a shown TopLevel (11.x: the TopLevel itself; 12.x: reflection).</summary>
    public CompatMember<Func<TopLevel, IInputRoot>> GetInputRoot { get; }

    /// <summary>Factory for raw pointer events (mechanism B, design §8.3).</summary>
    public CompatMember<Func<IInputRoot, RawPointerKind, Point, RawInputModifiers, ulong, RawInputEventArgs>> CreatePointerEvent { get; }

    /// <summary>Factory for raw key events (mechanism B, design §8.3).</summary>
    public CompatMember<Func<IInputRoot, RawKeyKind, Key, RawInputModifiers, PhysicalKey, string?, ulong, RawInputEventArgs>> CreateKeyEvent { get; }

    /// <summary>Factory for raw text-input events (mechanism B, design §8.3).</summary>
    public CompatMember<Func<IInputRoot, string, ulong, RawInputEventArgs>> CreateTextEvent { get; }

    /// <summary>Dispatches a raw event into a TopLevel's real input pipeline.</summary>
    public CompatMember<Action<TopLevel, RawInputEventArgs>> SendRawInput { get; }

    /// <summary>Applied value frames (styles, themes, local values) of an AvaloniaObject.</summary>
    public CompatMember<Func<AvaloniaObject, IReadOnlyList<StyleFrameInfo>>> GetAppliedStyleFrames { get; }

    /// <summary>Flag snapshot for the GetCapabilities RPC (M3).</summary>
    public CompatCapabilities Capabilities => new(
        AvaloniaVersion.ToString(),
        RawInput: GetInputRoot.IsResolved && CreatePointerEvent.IsResolved && CreateKeyEvent.IsResolved
                  && CreateTextEvent.IsResolved && SendRawInput.IsResolved,
        StyleDiagnostics: GetAppliedStyleFrames.IsResolved,
        Failures: FailureReasons());

    /// <summary>Probes the loaded Avalonia and resolves all shim members.</summary>
    public static AvaloniaCompat Create()
    {
        var version = typeof(AvaloniaObject).Assembly.GetName().Version
            ?? throw new InvalidOperationException("Loaded Avalonia.Base has no assembly version.");
        return new AvaloniaCompat(version);
    }

    private IReadOnlyList<string> FailureReasons()
    {
        var failures = new List<string>();
        Collect(GetInputRoot.Name, GetInputRoot.IsResolved, GetInputRoot.FailureReason);
        Collect(CreatePointerEvent.Name, CreatePointerEvent.IsResolved, CreatePointerEvent.FailureReason);
        Collect(CreateKeyEvent.Name, CreateKeyEvent.IsResolved, CreateKeyEvent.FailureReason);
        Collect(CreateTextEvent.Name, CreateTextEvent.IsResolved, CreateTextEvent.FailureReason);
        Collect(SendRawInput.Name, SendRawInput.IsResolved, SendRawInput.FailureReason);
        Collect(GetAppliedStyleFrames.Name, GetAppliedStyleFrames.IsResolved, GetAppliedStyleFrames.FailureReason);
        return failures;

        void Collect(string name, bool resolved, string? reason)
        {
            if (!resolved)
            {
                failures.Add($"{name}: {reason}");
            }
        }
    }
}
