using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;

namespace XamlMcp.Avalonia.Compat;

/// <summary>Resolves Tier-S members against the loaded Avalonia version; delegates must run on the UI thread.</summary>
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

        var inputMembers = new ICompatMember[]
        {
            GetInputRoot, CreatePointerEvent, CreateKeyEvent, CreateTextEvent, SendRawInput,
        };
        var allMembers = inputMembers.Append<ICompatMember>(GetAppliedStyleFrames);
        Capabilities = new CompatCapabilities(
            AvaloniaVersion.ToString(),
            RawInput: inputMembers.All(m => m.IsResolved),
            StyleDiagnostics: GetAppliedStyleFrames.IsResolved,
            // Read-only wrapped: the snapshot is cached for the process lifetime, so a caller
            // down-casting IReadOnlyList must not be able to corrupt it.
            Failures: allMembers
                .Where(m => !m.IsResolved)
                .Select(m => $"{m.Name}: {m.FailureReason}")
                .ToList()
                .AsReadOnly());
    }

    /// <summary>Assembly version of the Avalonia.Base actually loaded in this process.</summary>
    public Version AvaloniaVersion { get; }

    /// <summary>Live input root of a shown TopLevel (11.x: the TopLevel itself; 12.x: reflection).</summary>
    public CompatMember<Func<TopLevel, IInputRoot>> GetInputRoot { get; }

    /// <summary>Factory for raw pointer events (mechanism B).</summary>
    public CompatMember<Func<IInputRoot, RawPointerKind, Point, RawInputModifiers, ulong, RawInputEventArgs>> CreatePointerEvent { get; }

    /// <summary>Factory for raw key events (mechanism B).</summary>
    public CompatMember<Func<IInputRoot, RawKeyKind, Key, RawInputModifiers, PhysicalKey, string?, ulong, RawInputEventArgs>> CreateKeyEvent { get; }

    /// <summary>Factory for raw text-input events (mechanism B).</summary>
    public CompatMember<Func<IInputRoot, string, ulong, RawInputEventArgs>> CreateTextEvent { get; }

    /// <summary>Dispatches a raw event into a TopLevel's real input pipeline.</summary>
    public CompatMember<Action<TopLevel, RawInputEventArgs>> SendRawInput { get; }

    /// <summary>Applied value frames (styles, themes, local values) of an AvaloniaObject.</summary>
    public CompatMember<Func<AvaloniaObject, IReadOnlyList<StyleFrameInfo>>> GetAppliedStyleFrames { get; }

    /// <summary>Flag snapshot for the GetCapabilities RPC; members resolve once, so this is computed once.</summary>
    public CompatCapabilities Capabilities { get; }

    /// <summary>Probes the loaded Avalonia and resolves all shim members.</summary>
    public static AvaloniaCompat Create()
    {
        var version = typeof(AvaloniaObject).Assembly.GetName().Version
            ?? throw new InvalidOperationException("Loaded Avalonia.Base has no assembly version.");
        return new AvaloniaCompat(version);
    }
}
