using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;

namespace AvaloniaAiInspector.Agent.Compat;

/// <summary>Pointer raw-event kinds; names mirror Avalonia's RawPointerEventType members.</summary>
public enum RawPointerKind
{
    /// <summary>Pointer moved.</summary>
    Move,
    /// <summary>Left button pressed.</summary>
    LeftButtonDown,
    /// <summary>Left button released.</summary>
    LeftButtonUp,
    /// <summary>Right button pressed.</summary>
    RightButtonDown,
    /// <summary>Right button released.</summary>
    RightButtonUp,
    /// <summary>Middle button pressed.</summary>
    MiddleButtonDown,
    /// <summary>Middle button released.</summary>
    MiddleButtonUp,
}

/// <summary>Key raw-event kinds; names mirror Avalonia's RawKeyEventType members.</summary>
public enum RawKeyKind
{
    /// <summary>Key pressed.</summary>
    KeyDown,
    /// <summary>Key released.</summary>
    KeyUp,
}

/// <summary>
/// Resolves the raw-input Tier-S surface (design §8.3 mechanism B). Everything here is public
/// in Avalonia's lib/ assemblies but hidden in ref/ ([PrivateApi] types, *Impl interfaces), so
/// access goes through cached reflection; version forks are noted per member.
/// </summary>
internal static class InputCompat
{
    public static CompatMember<Func<TopLevel, IInputRoot>> ResolveInputRoot()
        => CompatMember<Func<TopLevel, IInputRoot>>.Probe("inputRoot", () =>
        {
            // 11.x: TopLevel publicly implements IInputRoot - a direct cast suffices.
            if (typeof(IInputRoot).IsAssignableFrom(typeof(TopLevel)))
            {
                return static topLevel => (IInputRoot)(object)topLevel;
            }

            // 12.x: the root moved to the internal PresentationSource, reachable only through
            // the internal TopLevel.InputRoot property (the one true-internal reflection read).
            var property = typeof(TopLevel).GetProperty(
                    "InputRoot", BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new MissingMemberException(
                    "TopLevel neither implements IInputRoot (11.x) nor has an InputRoot property (12.x).");
            return topLevel => (IInputRoot)(property.GetValue(topLevel)
                ?? throw new InvalidOperationException("TopLevel.InputRoot is null - window not initialized."));
        });

    public static CompatMember<Func<IInputRoot, RawPointerKind, Point, RawInputModifiers, ulong, RawInputEventArgs>>
        ResolvePointerEventFactory()
        => CompatMember<Func<IInputRoot, RawPointerKind, Point, RawInputModifiers, ulong, RawInputEventArgs>>
            .Probe("rawPointerEvent", () =>
            {
                // [PrivateApi] MouseDevice (ctor ref-internal, lib-public on both 11.x and 12.x):
                // construct a dedicated synthetic device, as platform window impls do - pointer
                // state is per-device, so this keeps synthetic input from fighting the real mouse.
                var device = InvokeBestConstructor(typeof(MouseDevice));
                return (root, kind, position, modifiers, timestamp) =>
                {
                    var eventType = Enum.Parse(typeof(RawPointerEventType), kind.ToString());
                    return (RawInputEventArgs)InvokeBestConstructor(
                        typeof(RawPointerEventArgs), device, timestamp, root, eventType, position, modifiers);
                };
            });

    public static CompatMember<Func<IInputRoot, RawKeyKind, Key, RawInputModifiers, PhysicalKey, string?, ulong, RawInputEventArgs>>
        ResolveKeyEventFactory()
        => CompatMember<Func<IInputRoot, RawKeyKind, Key, RawInputModifiers, PhysicalKey, string?, ulong, RawInputEventArgs>>
            .Probe("rawKeyEvent", () =>
            {
                var keyboard = ResolveKeyboardDeviceAccessor();
                return (root, kind, key, modifiers, physicalKey, keySymbol, timestamp) =>
                {
                    var eventType = Enum.Parse(typeof(RawKeyEventType), kind.ToString());
                    return (RawInputEventArgs)InvokeBestConstructor(
                        typeof(RawKeyEventArgs), keyboard(), timestamp, root, eventType, key, modifiers, physicalKey, keySymbol);
                };
            });

    public static CompatMember<Func<IInputRoot, string, ulong, RawInputEventArgs>> ResolveTextEventFactory()
        => CompatMember<Func<IInputRoot, string, ulong, RawInputEventArgs>>.Probe("rawTextEvent", () =>
        {
            var keyboard = ResolveKeyboardDeviceAccessor();
            return (root, text, timestamp) => (RawInputEventArgs)InvokeBestConstructor(
                typeof(RawTextInputEventArgs), keyboard(), timestamp, root, text);
        });

    public static CompatMember<Action<TopLevel, RawInputEventArgs>> ResolveSendRawInput()
        => CompatMember<Action<TopLevel, RawInputEventArgs>>.Probe("sendRawInput", () =>
        {
            // TopLevel.PlatformImpl is resolved reflectively so a future line that removes or
            // renames it flags this member off instead of surprising at call time.
            var platformImplProperty = typeof(TopLevel).GetProperty("PlatformImpl")
                ?? throw new MissingMemberException("TopLevel.PlatformImpl not found.");
            // ITopLevelImpl members are ref-hidden (*Impl interface); public in lib/.
            var inputProperty = platformImplProperty.PropertyType.GetProperty("Input")
                ?? throw new MissingMemberException($"{platformImplProperty.PropertyType.Name}.Input not found.");

            return (topLevel, rawEvent) =>
            {
                var impl = platformImplProperty.GetValue(topLevel)
                    ?? throw new InvalidOperationException("TopLevel has no PlatformImpl - window closed?");
                if (inputProperty.GetValue(impl) is Action<RawInputEventArgs> handler)
                {
                    handler(rawEvent);
                }
            };
        });

    /// <summary>
    /// Builds an accessor for the app's registered <see cref="IKeyboardDevice"/>. Raw key/text
    /// events are routed by InputManager to <c>e.Device.ProcessRawEvent</c>, and KeyboardDevice
    /// targets its own FocusedElement - so events must carry the shared registered device; a
    /// fresh KeyboardDevice would never see focus changes and its events would be dropped.
    /// AvaloniaLocator members are [PrivateApi] (ref-internal, lib-public) on both 11.x and
    /// 12.x, hence reflection; the lookup is deferred to call time because the compat layer
    /// may be created before the Avalonia app has registered its services.
    /// </summary>
    private static Func<IKeyboardDevice> ResolveKeyboardDeviceAccessor()
    {
        var currentProperty = typeof(AvaloniaLocator).GetProperty("Current")
            ?? throw new MissingMemberException("AvaloniaLocator.Current not found.");
        var getService = currentProperty.PropertyType.GetMethod("GetService", new[] { typeof(Type) })
            ?? throw new MissingMemberException($"{currentProperty.PropertyType.Name}.GetService not found.");

        return () =>
        {
            var locator = currentProperty.GetValue(null)
                ?? throw new InvalidOperationException("AvaloniaLocator.Current is null.");
            return getService.Invoke(locator, new object[] { typeof(IKeyboardDevice) }) as IKeyboardDevice
                ?? throw new InvalidOperationException(
                    "No IKeyboardDevice is registered - is the Avalonia app initialized?");
        };
    }

    /// <summary>
    /// Invokes the constructor of <paramref name="type"/> that consumes all canonical args
    /// (matched by assignability, in order) and fills remaining parameters from defaults.
    /// Absorbs signature drift between Avalonia lines (added optional params, reordering).
    /// </summary>
    private static object InvokeBestConstructor(Type type, params object?[] canonicalArgs)
    {
        var failures = new List<string>();
        foreach (var ctor in type.GetConstructors().OrderBy(c => c.GetParameters().Length))
        {
            if (TryMapArguments(ctor, canonicalArgs, out var mapped))
            {
                return ctor.Invoke(mapped);
            }

            failures.Add(ctor.ToString() ?? type.Name);
        }

        throw new MissingMethodException(
            $"No constructor of {type.Name} matches ({string.Join(", ", canonicalArgs.Select(a => a?.GetType().Name ?? "null"))}). " +
            $"Tried: {string.Join(" | ", failures)}");
    }

    private static bool TryMapArguments(ConstructorInfo ctor, object?[] canonicalArgs, out object?[] mapped)
    {
        var parameters = ctor.GetParameters();
        mapped = new object?[parameters.Length];
        var used = new bool[canonicalArgs.Length];

        for (var p = 0; p < parameters.Length; p++)
        {
            var matched = false;
            for (var a = 0; a < canonicalArgs.Length; a++)
            {
                if (used[a])
                {
                    continue;
                }

                var arg = canonicalArgs[a];
                var fits = arg is null
                    ? !parameters[p].ParameterType.IsValueType
                    : parameters[p].ParameterType.IsInstanceOfType(arg);
                if (fits)
                {
                    mapped[p] = arg;
                    used[a] = true;
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                if (!parameters[p].HasDefaultValue)
                {
                    return false;
                }

                mapped[p] = parameters[p].DefaultValue;
            }
        }

        return Array.TrueForAll(used, u => u);
    }
}
