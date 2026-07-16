using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;

namespace AvaloniaAiInspector.Agent.Compat;

/// <summary>
/// The Compat shim layer (design §5.3): resolves every Tier-S member once against the
/// <b>loaded</b> Avalonia version and exposes the outcome as delegates + capability flags.
/// Created once per attach. Every resolved delegate touches live UI state and must be
/// invoked on the Avalonia UI thread (M3's serialized dispatcher owns that guarantee);
/// resolution itself is thread-agnostic.
/// </summary>
public sealed class AvaloniaCompat
{
    private readonly ICompatMember[] _inputMembers;
    private readonly ICompatMember[] _allMembers;

    private AvaloniaCompat(Version avaloniaVersion)
    {
        AvaloniaVersion = avaloniaVersion;
        GetInputRoot = InputCompat.ResolveInputRoot();
        CreatePointerEvent = InputCompat.ResolvePointerEventFactory();
        CreateKeyEvent = InputCompat.ResolveKeyEventFactory();
        CreateTextEvent = InputCompat.ResolveTextEventFactory();
        SendRawInput = InputCompat.ResolveSendRawInput();
        GetAppliedStyleFrames = StyleDiagnosticsCompat.ResolveGetAppliedStyleFrames();

        _inputMembers = new ICompatMember[]
        {
            GetInputRoot, CreatePointerEvent, CreateKeyEvent, CreateTextEvent, SendRawInput,
        };
        _allMembers = new ICompatMember[]
        {
            GetInputRoot, CreatePointerEvent, CreateKeyEvent, CreateTextEvent, SendRawInput,
            GetAppliedStyleFrames,
        };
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
        RawInput: _inputMembers.All(m => m.IsResolved),
        StyleDiagnostics: GetAppliedStyleFrames.IsResolved,
        Failures: _allMembers
            .Where(m => !m.IsResolved)
            .Select(m => $"{m.Name}: {m.FailureReason}")
            .ToList());

    /// <summary>Probes the loaded Avalonia and resolves all shim members.</summary>
    public static AvaloniaCompat Create()
    {
        var version = typeof(AvaloniaObject).Assembly.GetName().Version
            ?? throw new InvalidOperationException("Loaded Avalonia.Base has no assembly version.");
        return new AvaloniaCompat(version);
    }
}
