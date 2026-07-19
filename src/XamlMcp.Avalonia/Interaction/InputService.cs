using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Rendering.Composition;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Interaction;

/// <summary>Implements the input RPC via routed injection (default) or raw injection through the compat shim.</summary>
public sealed class InputService(NodeRegistry nodes, IRootsProvider roots, AvaloniaCompat compat)
{
    // Bound on the pre-hit-test scene flush: a stalled render loop degrades pointer input to
    // the old stale-scene behavior instead of hanging the RPC.
    private static readonly TimeSpan SceneFlushTimeout = TimeSpan.FromMilliseconds(500);

    /// <summary>Executes one synthesized input and reports the mechanism and element used.</summary>
    public async Task<InputResult> InputAsync(InputRequest request)
    {
        // Mechanism/capability validation stays ahead of the flush so those errors report
        // themselves, not whatever the flush's root resolution happens to throw first (m11
        // error precedence).
        if (request.Mechanism is not ("routed" or "raw"))
        {
            throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                $"Unknown input mechanism '{request.Mechanism}'; expected 'routed' or 'raw'.");
        }

        if (request.Mechanism is "raw")
        {
            EnsureRawInputAvailable(compat.Capabilities);
            if (request.Kind is "wheel")
            {
                throw new InspectorRpcException(InspectorErrorCode.UnsupportedCapability,
                    "input-raw does not support wheel: the M2 shim has no raw-wheel constructor. Use mechanism 'routed'.");
            }
        }

        if (request.Kind is "click" or "move" or "wheel")
        {
            // Pointer input hit-tests the compositor's SERVER-side scene, which lags the UI
            // thread until a commit is applied. A mutation followed immediately by a click (the
            // documented settleMs:0 rapid sequence) would hit-test the pre-mutation scene and
            // silently route the click to a stale element - flush before aiming.
            await FlushSceneAsync(ResolveRawRoot(request));
        }

        return request.Mechanism switch
        {
            "routed" => RoutedInput(request),
            _ => RawInput(request),
        };
    }

    // Synchronous layout pass so the commit carries current bounds, then await the commit batch
    // being applied. Both APIs are Tier P on 11.3.18 and 12.x.
    private static async Task FlushSceneAsync(TopLevel root)
    {
        root.UpdateLayout();
        if (ElementComposition.GetElementVisual(root)?.Compositor is { } compositor)
        {
            var commit = compositor.RequestCommitAsync();
            // Best-effort flush: observe an abandoned/faulted commit so it can never surface as
            // UnobservedTaskException, and cancel the timeout timer on the fast path.
            _ = commit.ContinueWith(static t => _ = t.Exception,
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            using var timeoutCts = new CancellationTokenSource();
            await Task.WhenAny(commit, Task.Delay(SceneFlushTimeout, timeoutCts.Token));
            timeoutCts.Cancel();
        }
    }

    /// <summary>Throws when raw input is unavailable on this Avalonia line's compat shim.</summary>
    public static void EnsureRawInputAvailable(CompatCapabilities capabilities)
    {
        if (!capabilities.RawInput)
        {
            throw new InspectorRpcException(InspectorErrorCode.UnsupportedCapability,
                "input-raw is unavailable: the compat shim could not resolve raw input on this Avalonia line.");
        }
    }

    /// <summary>Raw events through the compat shim's real input pipeline (mechanism B), using real monotonic timestamps.</summary>
    private InputResult RawInput(InputRequest request)
    {
        EnsureRawInputAvailable(compat.Capabilities);
        var modifiers = ToRawModifiers(ParseModifiers(request.Modifiers));
        switch (request.Kind)
        {
            case "click":
            {
                var (root, point, _) = ResolvePointerTarget(request);
                var inputRoot = compat.GetInputRoot.Require()(root);
                var (down, up) = ParseButton(request.Button) switch
                {
                    MouseButton.Left => (RawPointerKind.LeftButtonDown, RawPointerKind.LeftButtonUp),
                    MouseButton.Right => (RawPointerKind.RightButtonDown, RawPointerKind.RightButtonUp),
                    _ => (RawPointerKind.MiddleButtonDown, RawPointerKind.MiddleButtonUp),
                };
                compat.SendRawInput.Require()(root, compat.CreatePointerEvent.Require()(
                    inputRoot, down, point, modifiers, (ulong)Environment.TickCount64));
                compat.SendRawInput.Require()(root, compat.CreatePointerEvent.Require()(
                    inputRoot, up, point, modifiers, (ulong)Environment.TickCount64));
                return Describe("raw", request.Kind, root);
            }
            case "move":
            {
                var (root, point, _) = ResolvePointerTarget(request);
                var inputRoot = compat.GetInputRoot.Require()(root);
                compat.SendRawInput.Require()(root, compat.CreatePointerEvent.Require()(
                    inputRoot, RawPointerKind.Move, point, modifiers, (ulong)Environment.TickCount64));
                return Describe("raw", request.Kind, root);
            }
            case "key":
            {
                var root = ResolveRawRoot(request);
                var inputRoot = compat.GetInputRoot.Require()(root);
                var key = ParseKey(request.Key);
                // Best-effort physical key: Key and PhysicalKey enums share names for the common
                // range; unmatched names degrade to None (the shim passes it through untouched).
                Enum.TryParse<PhysicalKey>(request.Key, ignoreCase: true, out var physicalKey);
                DispatchKeyDirection(request.Direction,
                    down: () => compat.SendRawInput.Require()(root, compat.CreateKeyEvent.Require()(
                        inputRoot, RawKeyKind.KeyDown, key, modifiers, physicalKey, null,
                        (ulong)Environment.TickCount64)),
                    up: () => compat.SendRawInput.Require()(root, compat.CreateKeyEvent.Require()(
                        inputRoot, RawKeyKind.KeyUp, key, modifiers, physicalKey, null,
                        (ulong)Environment.TickCount64)));
                return Describe("raw", request.Kind, root);
            }
            case "type":
            {
                var root = ResolveRawRoot(request);
                var inputRoot = compat.GetInputRoot.Require()(root);
                compat.SendRawInput.Require()(root, compat.CreateTextEvent.Require()(
                    inputRoot, request.Text ?? "", (ulong)Environment.TickCount64));
                return Describe("raw", request.Kind, root);
            }
            case "wheel":
                throw new InspectorRpcException(InspectorErrorCode.UnsupportedCapability,
                    "input-raw does not support wheel: the M2 shim has no raw-wheel constructor. Use mechanism 'routed'.");
            default:
                throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                    $"Unknown input kind '{request.Kind}'; expected click, move, wheel, key or type.");
        }
    }

    // Validates the direction, then fires the matching leg(s); "press" fires both.
    private static void DispatchKeyDirection(string? direction, Action down, Action up)
    {
        if (direction is not ("down" or "up" or "press"))
        {
            throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                $"Unknown key direction '{direction}'; expected 'down', 'up' or 'press'.");
        }

        if (direction is "down" or "press")
        {
            down();
        }

        if (direction is "up" or "press")
        {
            up();
        }
    }

    /// <summary>The request's TopLevel (raw routing, scene flush) - the ref'd node's TopLevel, or the primary root.</summary>
    private TopLevel ResolveRawRoot(InputRequest request)
    {
        if (request.Ref is { } nodeRef)
        {
            return TopLevel.GetTopLevel(ResolveInteractive(nodeRef))
                ?? throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                    "The target node is not attached to a TopLevel.");
        }

        return roots.GetRoots().FirstOrDefault()
            ?? throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                "No roots available for input.");
    }

    private InputResult RoutedInput(InputRequest request)
    {
        var modifiers = ParseModifiers(request.Modifiers);
        switch (request.Kind)
        {
            case "click":
            {
                var (root, point, target) = ResolvePointerTarget(request);
                var hit = HitTest(root, point);
                var button = ParseButton(request.Button);
                using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
                // Tier U (11.x fork): PointerPressed/Released/WheelEventArgs constructors are
                // [Unstable] on 11.x, stabilized on 12.x; both bake the RoutedEvent into the ctor, so construct-and-RaiseEvent is the whole mechanism.
#pragma warning disable CS0618
                var press = new PointerPressedEventArgs(hit, pointer, (Visual)root, point,
                    (ulong)Environment.TickCount64,
                    new PointerPointProperties(ToPressedModifier(button) | ToRawModifiers(modifiers), ToPressedKind(button)),
                    modifiers, request.ClickCount);
                hit.RaiseEvent(press);
                var release = new PointerReleasedEventArgs(hit, pointer, (Visual)root, point,
                    (ulong)Environment.TickCount64,
                    new PointerPointProperties(ToRawModifiers(modifiers), ToReleasedKind(button)),
                    modifiers, button);
                hit.RaiseEvent(release);
#pragma warning restore CS0618
                return Describe("routed", request.Kind, target ?? hit);
            }
            case "move":
            {
                var (root, point, target) = ResolvePointerTarget(request);
                var hit = HitTest(root, point);
                using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
                // Tier U (11.x fork): see the click case - the move variant is the base
                // PointerEventArgs, whose public ctor takes the RoutedEvent explicitly.
#pragma warning disable CS0618
                var move = new PointerEventArgs(InputElement.PointerMovedEvent, hit, pointer,
                    (Visual)root, point, (ulong)Environment.TickCount64,
                    new PointerPointProperties(ToRawModifiers(modifiers), PointerUpdateKind.Other),
                    modifiers);
                hit.RaiseEvent(move);
#pragma warning restore CS0618
                return Describe("routed", request.Kind, target ?? hit);
            }
            case "wheel":
            {
                var (root, point, target) = ResolvePointerTarget(request);
                var hit = HitTest(root, point);
                using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
                // Tier U (11.x fork): see the click case.
#pragma warning disable CS0618
                var wheel = new PointerWheelEventArgs(hit, pointer, (Visual)root, point,
                    (ulong)Environment.TickCount64,
                    new PointerPointProperties(ToRawModifiers(modifiers), PointerUpdateKind.Other),
                    modifiers, new Vector(request.DeltaX, request.DeltaY));
                hit.RaiseEvent(wheel);
#pragma warning restore CS0618
                return Describe("routed", request.Kind, target ?? hit);
            }
            case "key":
            {
                var receiver = ResolveDirectTarget(request);
                var key = ParseKey(request.Key);
                DispatchKeyDirection(request.Direction,
                    down: () => receiver.RaiseEvent(new KeyEventArgs
                        { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers }),
                    up: () => receiver.RaiseEvent(new KeyEventArgs
                        { RoutedEvent = InputElement.KeyUpEvent, Key = key, KeyModifiers = modifiers }));
                return Describe("routed", request.Kind, receiver);
            }
            case "type":
            {
                var receiver = ResolveDirectTarget(request);
                receiver.RaiseEvent(new TextInputEventArgs
                    { RoutedEvent = InputElement.TextInputEvent, Text = request.Text ?? "" });
                return Describe("routed", request.Kind, receiver);
            }
            default:
                throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                    $"Unknown input kind '{request.Kind}'; expected click, move, wheel, key or type.");
        }
    }

    /// <summary>Pointer input aims at a point in root coordinates - node center, or explicit x/y on the primary root.</summary>
    private (TopLevel Root, Point Point, Interactive? Target) ResolvePointerTarget(InputRequest request)
    {
        if (request.Ref is { } nodeRef)
        {
            var target = ResolveInteractive(nodeRef);
            var root = TopLevel.GetTopLevel(target)
                ?? throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                    "The target node is not attached to a TopLevel.");
            var center = new Point(target.Bounds.Width / 2, target.Bounds.Height / 2);
            var point = target.TranslatePoint(center, root)
                ?? throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                    "The target node's coordinates cannot be translated to its TopLevel.");
            return (root, point, target);
        }

        var primary = roots.GetRoots().FirstOrDefault()
            ?? throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                "No roots available for position-based input.");
        if (request.X is not { } x || request.Y is not { } y)
        {
            throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                "Position-based input requires both x and y (root coordinates).");
        }

        return (primary, new Point(x, y), null);
    }

    /// <summary>Key/type raise directly on the resolved node, or the primary root when no ref is given.</summary>
    private Interactive ResolveDirectTarget(InputRequest request)
    {
        if (request.Ref is { } nodeRef)
        {
            var target = ResolveInteractive(nodeRef);
            if (TopLevel.GetTopLevel(target) is null)
            {
                throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                    "The target node is not attached to a TopLevel.");
            }

            return target;
        }

        return roots.GetRoots().FirstOrDefault()
            ?? throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                "No roots available for input.");
    }

    private Interactive ResolveInteractive(NodeRef nodeRef)
        => nodes.Resolve(nodeRef) as Interactive
            ?? throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                "The target node is not an interactive element.");

    private static Interactive HitTest(TopLevel root, Point point)
        => root.InputHitTest(point) as Interactive
            ?? throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                $"Nothing hit-testable at ({point.X}, {point.Y}).");

    /// <summary>Attribution: the ref'd node when one was given, otherwise the innermost hit element.</summary>
    private static InputResult Describe(string mechanism, string kind, Interactive element)
        => new(mechanism, kind, element.GetType().Name, (element as StyledElement)?.Name);

    private static MouseButton ParseButton(string button)
        => button switch
        {
            "left" => MouseButton.Left,
            "right" => MouseButton.Right,
            "middle" => MouseButton.Middle,
            _ => throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                $"Unknown button '{button}'; expected left, right or middle."),
        };

    private static Key ParseKey(string? key)
        // IsDefined guards the numeric-string hole in TryParse ("999" parses to an undefined
        // enum value that must not reach the routed/raw pipelines).
        => Enum.TryParse<Key>(key, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                $"Unknown key '{key}' (expected an Avalonia Key name, e.g. 'Enter').");

    private static KeyModifiers ParseModifiers(string modifiers)
    {
        var result = KeyModifiers.None;
        foreach (var token in modifiers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            result |= token.ToLowerInvariant() switch
            {
                "control" or "ctrl" => KeyModifiers.Control,
                "shift" => KeyModifiers.Shift,
                "alt" => KeyModifiers.Alt,
                "meta" => KeyModifiers.Meta,
                _ => throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                    $"Unknown modifier '{token}'; expected control, shift, alt or meta."),
            };
        }

        return result;
    }

    private static RawInputModifiers ToRawModifiers(KeyModifiers modifiers)
    {
        var result = RawInputModifiers.None;
        if (modifiers.HasFlag(KeyModifiers.Alt))
        {
            result |= RawInputModifiers.Alt;
        }

        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            result |= RawInputModifiers.Control;
        }

        if (modifiers.HasFlag(KeyModifiers.Shift))
        {
            result |= RawInputModifiers.Shift;
        }

        if (modifiers.HasFlag(KeyModifiers.Meta))
        {
            result |= RawInputModifiers.Meta;
        }

        return result;
    }

    private static RawInputModifiers ToPressedModifier(MouseButton button)
        => button switch
        {
            MouseButton.Left => RawInputModifiers.LeftMouseButton,
            MouseButton.Right => RawInputModifiers.RightMouseButton,
            _ => RawInputModifiers.MiddleMouseButton,
        };

    private static PointerUpdateKind ToPressedKind(MouseButton button)
        => button switch
        {
            MouseButton.Left => PointerUpdateKind.LeftButtonPressed,
            MouseButton.Right => PointerUpdateKind.RightButtonPressed,
            _ => PointerUpdateKind.MiddleButtonPressed,
        };

    private static PointerUpdateKind ToReleasedKind(MouseButton button)
        => button switch
        {
            MouseButton.Left => PointerUpdateKind.LeftButtonReleased,
            MouseButton.Right => PointerUpdateKind.RightButtonReleased,
            _ => PointerUpdateKind.MiddleButtonReleased,
        };
}
