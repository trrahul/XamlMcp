using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;

namespace XamlMcp.Avalonia.Compat;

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

/// <summary>Resolves the raw-input surface via reflection; callers must pass real, monotonic timestamps.</summary>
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
            // It returns the TopLevel's single cached _source field, so the instance is stable
            // per window - the per-root device cache below relies on that.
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
                // [PrivateApi] RawPointerEventArgs + MouseDevice (ctors ref-internal, lib-public
                // on both 11.x and 12.x, same signatures): constructor and name mapping resolve
                // here at probe time, so drift in a future line clears the capability flag
                // instead of throwing on first dispatch.
                var eventPlan = ConstructorPlan.Resolve(typeof(RawPointerEventArgs),
                    typeof(MouseDevice), typeof(ulong), typeof(IInputRoot),
                    typeof(RawPointerEventType), typeof(Point), typeof(RawInputModifiers));
                var devicePlan = ConstructorPlan.Resolve(typeof(MouseDevice));
                var eventTypes = MapKinds<RawPointerKind>(typeof(RawPointerEventType));

                // Platform impls own one MouseDevice per window (HeadlessWindowImpl, X11Window,
                // ...); mirror that per input root so device-local click-count/capture state
                // cannot leak across windows. Never dispose these devices - a disposed
                // MouseDevice silently swallows every subsequent ProcessRawEvent.
                var devices = new ConditionalWeakTable<IInputRoot, object>();
                return (root, kind, position, modifiers, timestamp) =>
                {
                    var device = devices.GetValue(root, _ => devicePlan.Invoke());
                    return (RawInputEventArgs)eventPlan.Invoke(
                        device, timestamp, root, eventTypes[kind], position, modifiers);
                };
            });

    public static CompatMember<Func<IInputRoot, RawKeyKind, Key, RawInputModifiers, PhysicalKey, string?, ulong, RawInputEventArgs>>
        ResolveKeyEventFactory()
        => CompatMember<Func<IInputRoot, RawKeyKind, Key, RawInputModifiers, PhysicalKey, string?, ulong, RawInputEventArgs>>
            .Probe("rawKeyEvent", () =>
            {
                // [PrivateApi] RawKeyEventArgs ctor drift: 11.x has three overloads (widest puts
                // KeyDeviceType before keySymbol), 12.x collapses to one with a trailing optional
                // KeyDeviceType - absorbed by the by-type slot mapping, validated at probe time.
                var eventPlan = ConstructorPlan.Resolve(typeof(RawKeyEventArgs),
                    typeof(IKeyboardDevice), typeof(ulong), typeof(IInputRoot),
                    typeof(RawKeyEventType), typeof(Key), typeof(RawInputModifiers),
                    typeof(PhysicalKey), typeof(string));
                var eventTypes = MapKinds<RawKeyKind>(typeof(RawKeyEventType));
                var keyboard = ResolveKeyboardDeviceAccessor();

                return (root, kind, key, modifiers, physicalKey, keySymbol, timestamp) =>
                    (RawInputEventArgs)eventPlan.Invoke(
                        keyboard(), timestamp, root, eventTypes[kind], key, modifiers, physicalKey, keySymbol);
            });

    public static CompatMember<Func<IInputRoot, string, ulong, RawInputEventArgs>> ResolveTextEventFactory()
        => CompatMember<Func<IInputRoot, string, ulong, RawInputEventArgs>>.Probe("rawTextEvent", () =>
        {
            // [PrivateApi] RawTextInputEventArgs: single ctor, identical on 11.x and 12.x.
            var eventPlan = ConstructorPlan.Resolve(typeof(RawTextInputEventArgs),
                typeof(IKeyboardDevice), typeof(ulong), typeof(IInputRoot), typeof(string));
            var keyboard = ResolveKeyboardDeviceAccessor();

            return (root, text, timestamp) =>
                (RawInputEventArgs)eventPlan.Invoke(keyboard(), timestamp, root, text);
        });

    public static CompatMember<Action<TopLevel, RawInputEventArgs>> ResolveSendRawInput()
        => CompatMember<Action<TopLevel, RawInputEventArgs>>.Probe("sendRawInput", () =>
        {
            // TopLevel.PlatformImpl is resolved reflectively so a future line that removes or
            // renames it flags this member off instead of surprising at call time.
            var platformImplProperty = typeof(TopLevel).GetProperty("PlatformImpl")
                ?? throw new MissingMemberException("TopLevel.PlatformImpl not found.");
            // ITopLevelImpl members are ref-hidden (*Impl interface); public in lib/.
            var inputProperty = CompatReflection.RequireProperty(platformImplProperty.PropertyType, "Input");

            return (topLevel, rawEvent) =>
            {
                var impl = platformImplProperty.GetValue(topLevel)
                    ?? throw new InvalidOperationException("TopLevel has no PlatformImpl - window closed?");
                var handler = inputProperty.GetValue(impl) as Action<RawInputEventArgs>
                    ?? throw new InvalidOperationException(
                        $"{impl.GetType().Name}.Input has no handler - window not initialized or already closed.");
                handler(rawEvent);
            };
        });

    /// <summary>Builds an accessor for the app's registered <see cref="IKeyboardDevice"/>.</summary>
    private static Func<IKeyboardDevice> ResolveKeyboardDeviceAccessor()
    {
        var currentProperty = CompatReflection.RequireProperty(typeof(AvaloniaLocator), "Current");
        var getService = currentProperty.PropertyType.GetMethod("GetService", new[] { typeof(Type) })
            ?? throw new MissingMemberException($"{currentProperty.PropertyType.Name}.GetService not found.");

        // Must return the shared registered device, not a fresh KeyboardDevice - a fresh
        // device never sees focus changes, so its events would be silently dropped.
        return () =>
        {
            var locator = currentProperty.GetValue(null)
                ?? throw new InvalidOperationException("AvaloniaLocator.Current is null.");
            return getService.Invoke(locator, new object[] { typeof(IKeyboardDevice) }) as IKeyboardDevice
                ?? throw new InvalidOperationException(
                    "No IKeyboardDevice is registered - is the Avalonia app initialized?");
        };
    }

    /// <summary>Maps every TKind member to the same-named Avalonia enum member, resolved once.</summary>
    private static Dictionary<TKind, object> MapKinds<TKind>(Type avaloniaEnum)
        where TKind : struct, Enum
    {
        var map = new Dictionary<TKind, object>();
        foreach (var kind in Enum.GetValues<TKind>())
        {
            map[kind] = Enum.Parse(avaloniaEnum, kind.ToString());
        }

        return map;
    }
}
