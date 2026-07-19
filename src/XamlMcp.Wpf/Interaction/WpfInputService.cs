using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf.Interaction;

/// <summary>WPF input through public routed-event APIs.</summary>
public sealed class WpfInputService(WpfNodeRegistry nodes, IWpfRootsProvider roots)
{
    /// <summary>Raises one routed input event sequence on the owning UI thread.</summary>
    public InputResult Input(InputRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Mechanism is not ("routed" or "raw"))
        {
            throw Invalid($"Unknown input mechanism '{request.Mechanism}'; expected 'routed' or 'raw'.");
        }
        if (request.Mechanism == "raw")
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                "WPF input-raw is unavailable; use mechanism 'routed'.");
        }

        if (ParseModifiers(request.Modifiers))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                "WPF routed input cannot synthesize modifier state; omit modifiers.");
        }
        return request.Kind switch
        {
            "click" => Click(request),
            "move" => Move(request),
            "wheel" => Wheel(request),
            "key" => Key(request),
            "type" => TypeText(request),
            _ => throw Invalid(
                $"Unknown input kind '{request.Kind}'; expected click, move, wheel, key or type."),
        };
    }

    private InputResult Click(InputRequest request)
    {
        if (request.ClickCount <= 0)
        {
            throw Invalid("clickCount must be positive.");
        }
        if (request.ClickCount != 1)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                "WPF routed input supports clickCount 1 only; WPF's public MouseButtonEventArgs API does not set ClickCount.");
        }

        var (target, attributed) = ResolvePointerTarget(request);
        var button = ParseButton(request.Button);
        var timestamp = Environment.TickCount;
        RaisePointerEvent(target, new MouseButtonEventArgs(Mouse.PrimaryDevice, timestamp, button)
        {
            RoutedEvent = Mouse.MouseDownEvent,
        });
        RaisePointerEvent(target, new MouseButtonEventArgs(Mouse.PrimaryDevice, timestamp, button)
        {
            RoutedEvent = Mouse.MouseUpEvent,
        });
        return Describe(request.Kind, attributed);
    }

    private InputResult Move(InputRequest request)
    {
        var (target, attributed) = ResolvePointerTarget(request);
        RaisePointerEvent(target, new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount)
        {
            RoutedEvent = Mouse.PreviewMouseMoveEvent,
        });
        RaisePointerEvent(target, new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount)
        {
            RoutedEvent = Mouse.MouseMoveEvent,
        });
        return Describe(request.Kind, attributed);
    }

    private InputResult Wheel(InputRequest request)
    {
        if (request.DeltaX != 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                "WPF's public routed MouseWheelEventArgs supports only the vertical wheel axis.");
        }
        if (!double.IsFinite(request.DeltaY)
            || request.DeltaY < int.MinValue
            || request.DeltaY > int.MaxValue
            || request.DeltaY != Math.Truncate(request.DeltaY))
        {
            throw Invalid("deltaY must be a finite whole number in the Int32 range for WPF routed input.");
        }

        var (target, attributed) = ResolvePointerTarget(request);
        RaisePointerEvent(target, new MouseWheelEventArgs(
            Mouse.PrimaryDevice,
            Environment.TickCount,
            (int)request.DeltaY)
        {
            RoutedEvent = Mouse.MouseWheelEvent,
        });
        return Describe(request.Kind, attributed);
    }

    private InputResult Key(InputRequest request)
    {
        var target = ResolveDirectTarget(request);
        var source = PresentationSource.FromVisual(target)
            ?? throw Invalid("The target node is not attached to a presentation source.");
        var key = WpfKeyVocabulary.Parse(request.Key);
        if (request.Direction is not ("down" or "up" or "press"))
        {
            throw Invalid(
                $"Unknown key direction '{request.Direction}'; expected 'down', 'up' or 'press'.");
        }

        if (request.Direction is "down" or "press")
        {
            target.RaiseEvent(new KeyEventArgs(
                Keyboard.PrimaryDevice,
                source,
                Environment.TickCount,
                key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
            });
            target.RaiseEvent(new KeyEventArgs(
                Keyboard.PrimaryDevice,
                source,
                Environment.TickCount,
                key)
            {
                RoutedEvent = Keyboard.KeyDownEvent,
            });
        }
        if (request.Direction is "up" or "press")
        {
            target.RaiseEvent(new KeyEventArgs(
                Keyboard.PrimaryDevice,
                source,
                Environment.TickCount,
                key)
            {
                RoutedEvent = Keyboard.PreviewKeyUpEvent,
            });
            target.RaiseEvent(new KeyEventArgs(
                Keyboard.PrimaryDevice,
                source,
                Environment.TickCount,
                key)
            {
                RoutedEvent = Keyboard.KeyUpEvent,
            });
        }
        return Describe(request.Kind, target);
    }

    private InputResult TypeText(InputRequest request)
    {
        var target = ResolveDirectTarget(request);
        var text = request.Text ?? "";
        target.RaiseEvent(new TextCompositionEventArgs(
            Keyboard.PrimaryDevice,
            new TextComposition(InputManager.Current, target, text))
        {
            RoutedEvent = TextCompositionManager.PreviewTextInputEvent,
        });
        target.RaiseEvent(new TextCompositionEventArgs(
            Keyboard.PrimaryDevice,
            new TextComposition(InputManager.Current, target, text))
        {
            RoutedEvent = TextCompositionManager.TextInputEvent,
        });
        return Describe(request.Kind, target);
    }

    private (DependencyObject Receiver, DependencyObject Attributed) ResolvePointerTarget(
        InputRequest request)
    {
        if (request.Ref is { } nodeRef)
        {
            var target = ResolveUiElement(nodeRef);
            var source = PresentationSource.FromVisual(target)
                ?? throw Invalid("The target node is not attached to a presentation source.");
            var root = source.RootVisual as UIElement
                ?? throw Invalid("The target presentation source has no UIElement root.");
            var center = target.TransformToAncestor(root)
                .Transform(new Point(target.RenderSize.Width / 2, target.RenderSize.Height / 2));
            if (root.InputHitTest(center) is not DependencyObject)
            {
                throw Invalid($"Nothing hit-testable at ({center.X}, {center.Y}).");
            }
            return (target, target);
        }

        var primary = roots.GetRoots().OfType<UIElement>().FirstOrDefault()
            ?? throw Invalid("No UIElement roots available for position-based input.");
        if (request.X is not { } x || request.Y is not { } y
            || !double.IsFinite(x) || !double.IsFinite(y))
        {
            throw Invalid("Position-based input requires finite x and y root coordinates.");
        }
        var receiver = primary.InputHitTest(new Point(x, y)) as DependencyObject
            ?? throw Invalid($"Nothing hit-testable at ({x}, {y}).");
        return (receiver, receiver);
    }

    private static void RaisePointerEvent(DependencyObject receiver, RoutedEventArgs args)
    {
        switch (receiver)
        {
            case UIElement element:
                element.RaiseEvent(args);
                break;
            case ContentElement content:
                content.RaiseEvent(args);
                break;
            case UIElement3D element3D:
                element3D.RaiseEvent(args);
                break;
            default:
                throw Invalid($"The hit target {receiver.GetType().Name} cannot receive routed input.");
        }
    }

    private UIElement ResolveDirectTarget(InputRequest request)
    {
        if (request.Ref is { } nodeRef)
        {
            return ResolveUiElement(nodeRef);
        }
        return roots.GetRoots().OfType<UIElement>().FirstOrDefault()
            ?? throw Invalid("No UIElement roots available for input.");
    }

    private UIElement ResolveUiElement(NodeRef nodeRef)
        => nodes.Resolve(nodeRef) as UIElement
            ?? throw Invalid("The target node is not a UIElement.");

    private static InputResult Describe(string kind, DependencyObject element)
        => new(
            "routed",
            kind,
            element.GetType().Name,
            element switch
            {
                FrameworkElement frameworkElement => frameworkElement.Name,
                FrameworkContentElement contentElement => contentElement.Name,
                _ => null,
            });

    private static MouseButton ParseButton(string button)
        => button switch
        {
            "left" => MouseButton.Left,
            "right" => MouseButton.Right,
            "middle" => MouseButton.Middle,
            _ => throw Invalid($"Unknown button '{button}'; expected left, right or middle."),
        };

    private static bool ParseModifiers(string modifiers)
    {
        var tokens = modifiers.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var token in tokens)
        {
            if (token.ToLowerInvariant() is not ("control" or "ctrl" or "shift" or "alt" or "meta"))
            {
                throw Invalid(
                    $"Unknown modifier '{token}'; expected control, shift, alt or meta.");
            }
        }
        return tokens.Length != 0;
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
}
