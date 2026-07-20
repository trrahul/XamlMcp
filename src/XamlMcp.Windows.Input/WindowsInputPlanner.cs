using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Windows.Input;

internal readonly record struct WindowsInputTarget(double X, double Y, double Width, double Height);
internal readonly record struct WindowsVirtualScreen(double X, double Y, double Width, double Height);

internal enum WindowsInputRecordKind
{
    Move,
    LeftDown,
    LeftUp,
    RightDown,
    RightUp,
    MiddleDown,
    MiddleUp,
    VerticalWheel,
    HorizontalWheel,
    KeyDown,
    KeyUp,
    UnicodeDown,
    UnicodeUp,
}

internal sealed record WindowsInputRecord(
    WindowsInputRecordKind Kind,
    ushort Value = 0,
    int Data = 0,
    int NormalizedX = 0,
    int NormalizedY = 0,
    bool Extended = false);

internal sealed record WindowsInputPlan(
    IReadOnlyList<WindowsInputRecord> Records,
    double? ScreenX,
    double? ScreenY);

/// <summary>Pure validation and Win32 record planning for the Windows raw-input backend.</summary>
internal static class WindowsInputPlanner
{
    private readonly record struct WindowsKey(ushort VirtualKey, bool Extended = false);

    private static readonly IReadOnlyDictionary<string, WindowsKey> s_keys =
        new Dictionary<string, WindowsKey>(StringComparer.OrdinalIgnoreCase)
        {
            ["backspace"] = new(0x08), ["tab"] = new(0x09), ["enter"] = new(0x0D),
            ["shift"] = new(0x10), ["control"] = new(0x11), ["alt"] = new(0x12),
            ["escape"] = new(0x1B), ["space"] = new(0x20),
            ["pageUp"] = new(0x21, true), ["pageDown"] = new(0x22, true),
            ["end"] = new(0x23, true), ["home"] = new(0x24, true),
            ["left"] = new(0x25, true), ["up"] = new(0x26, true),
            ["right"] = new(0x27, true), ["down"] = new(0x28, true),
            ["insert"] = new(0x2D, true), ["delete"] = new(0x2E, true),
            ["meta"] = new(0x5B, true),
        };

    public static WindowsInputPlan Plan(
        InputRequest request,
        WindowsInputTarget? target,
        WindowsVirtualScreen screen)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.Equals(request.Mechanism, "raw", StringComparison.Ordinal))
        {
            throw Unsupported("Windows agents support only the raw SendInput mechanism.");
        }
        if (!FinitePositive(screen.Width) || !FinitePositive(screen.Height)
            || !double.IsFinite(screen.X) || !double.IsFinite(screen.Y))
        {
            throw Invalid("the virtual screen has invalid bounds");
        }

        return request.Kind switch
        {
            "click" => Pointer(request, target, screen, click: true, wheel: false),
            "move" => Pointer(request, target, screen, click: false, wheel: false),
            "wheel" => Pointer(request, target, screen, click: false, wheel: true),
            "key" => Key(request),
            "type" => Text(request),
            _ => throw Unsupported($"Windows raw input kind '{request.Kind}' is unavailable."),
        };
    }

    private static WindowsInputPlan Pointer(
        InputRequest request,
        WindowsInputTarget? target,
        WindowsVirtualScreen screen,
        bool click,
        bool wheel)
    {
        var (x, y) = Coordinates(request, target);
        if (x < screen.X || y < screen.Y
            || x > screen.X + screen.Width - 1 || y > screen.Y + screen.Height - 1)
        {
            throw Invalid("the requested point is outside the virtual screen");
        }
        var nx = Normalize(x, screen.X, screen.Width);
        var ny = Normalize(y, screen.Y, screen.Height);
        var records = new List<WindowsInputRecord>
        {
            new(WindowsInputRecordKind.Move, NormalizedX: nx, NormalizedY: ny),
        };
        if (click)
        {
            if (request.ClickCount is < 1 or > 3)
            {
                throw Invalid("clickCount must be between 1 and 3");
            }
            var pair = request.Button switch
            {
                "left" => (WindowsInputRecordKind.LeftDown, WindowsInputRecordKind.LeftUp),
                "right" => (WindowsInputRecordKind.RightDown, WindowsInputRecordKind.RightUp),
                "middle" => (WindowsInputRecordKind.MiddleDown, WindowsInputRecordKind.MiddleUp),
                _ => throw Invalid($"unknown mouse button '{request.Button}'"),
            };
            for (var index = 0; index < request.ClickCount; index++)
            {
                records.Add(new(pair.Item1));
                records.Add(new(pair.Item2));
            }
        }
        if (wheel)
        {
            if (!double.IsFinite(request.DeltaX) || !double.IsFinite(request.DeltaY))
            {
                throw Invalid("wheel deltas must be finite");
            }
            if (request.DeltaX != 0)
            {
                records.Add(new(WindowsInputRecordKind.HorizontalWheel,
                    Data: CheckedDelta(-request.DeltaX)));
            }
            if (request.DeltaY != 0)
            {
                records.Add(new(WindowsInputRecordKind.VerticalWheel, Data: CheckedDelta(request.DeltaY)));
            }
        }
        return new WindowsInputPlan(records, x, y);
    }

    private static WindowsInputPlan Key(InputRequest request)
    {
        var key = MapKey(request.Key);
        var direction = request.Direction;
        if (direction is not ("down" or "up" or "press"))
        {
            throw Invalid("key direction must be down, up, or press");
        }
        var modifiers = ParseModifiers(request.Modifiers);
        var records = new List<WindowsInputRecord>();
        foreach (var modifier in modifiers)
        {
            records.Add(new(WindowsInputRecordKind.KeyDown, modifier.VirtualKey,
                Extended: modifier.Extended));
        }
        if (direction is "down" or "press")
        {
            records.Add(new(WindowsInputRecordKind.KeyDown, key.VirtualKey, Extended: key.Extended));
        }
        if (direction is "up" or "press")
        {
            records.Add(new(WindowsInputRecordKind.KeyUp, key.VirtualKey, Extended: key.Extended));
        }
        for (var index = modifiers.Count - 1; index >= 0; index--)
        {
            records.Add(new(WindowsInputRecordKind.KeyUp, modifiers[index].VirtualKey,
                Extended: modifiers[index].Extended));
        }
        return new WindowsInputPlan(records, null, null);
    }

    private static WindowsInputPlan Text(InputRequest request)
    {
        if (request.Text is null)
        {
            throw Invalid("type requires text");
        }
        if (request.Text.Length > 4096)
        {
            throw Invalid("type text exceeds the 4096 UTF-16 code-unit cap");
        }
        var records = new List<WindowsInputRecord>(request.Text.Length * 2);
        for (var index = 0; index < request.Text.Length; index++)
        {
            var first = request.Text[index];
            if (char.IsLowSurrogate(first))
            {
                throw Invalid("type text contains an unpaired UTF-16 surrogate");
            }
            if (!char.IsHighSurrogate(first))
            {
                records.Add(new(WindowsInputRecordKind.UnicodeDown, first));
                records.Add(new(WindowsInputRecordKind.UnicodeUp, first));
                continue;
            }
            if (++index >= request.Text.Length || !char.IsLowSurrogate(request.Text[index]))
            {
                throw Invalid("type text contains an unpaired UTF-16 surrogate");
            }
            var second = request.Text[index];
            records.Add(new(WindowsInputRecordKind.UnicodeDown, first));
            records.Add(new(WindowsInputRecordKind.UnicodeDown, second));
            records.Add(new(WindowsInputRecordKind.UnicodeUp, first));
            records.Add(new(WindowsInputRecordKind.UnicodeUp, second));
        }
        return new WindowsInputPlan(records, null, null);
    }

    private static (double X, double Y) Coordinates(InputRequest request, WindowsInputTarget? target)
    {
        if (target is { } bounds)
        {
            if (!FinitePositive(bounds.Width) || !FinitePositive(bounds.Height)
                || !double.IsFinite(bounds.X) || !double.IsFinite(bounds.Y))
            {
                throw Invalid("the target has invalid screen bounds");
            }
            var x = request.X ?? bounds.X + bounds.Width / 2d;
            var y = request.Y ?? bounds.Y + bounds.Height / 2d;
            if (!double.IsFinite(x) || !double.IsFinite(y))
            {
                throw Invalid("pointer coordinates must be finite");
            }
            var right = bounds.X + bounds.Width;
            var bottom = bounds.Y + bounds.Height;
            if (!double.IsFinite(right) || !double.IsFinite(bottom))
            {
                throw Invalid("the target has invalid screen bounds");
            }
            if (x < bounds.X || x > right || y < bounds.Y || y > bottom)
            {
                throw Invalid("the requested point is outside the target bounds");
            }
            return (x, y);
        }
        if (request.X is not { } rootX || request.Y is not { } rootY
            || !double.IsFinite(rootX) || !double.IsFinite(rootY))
        {
            throw Invalid("root pointer input requires finite x and y coordinates");
        }
        return (rootX, rootY);
    }

    private static WindowsKey MapKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw Invalid("key input requires a key name");
        }
        if (key.Length == 1)
        {
            var value = char.ToUpperInvariant(key[0]);
            if (value is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                return new WindowsKey(value);
            }
        }
        if (key.Length is 2 or 3 && key[0] is 'F' or 'f'
            && int.TryParse(key.AsSpan(1), out var function) && function is >= 1 and <= 24)
        {
            return new WindowsKey(checked((ushort)(0x70 + function - 1)));
        }
        return s_keys.TryGetValue(key, out var mapped)
            ? mapped
            : throw Unsupported($"Windows has no raw-input mapping for key '{key}'.");
    }

    private static List<WindowsKey> ParseModifiers(string value)
    {
        var result = new List<WindowsKey>();
        foreach (var token in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var key = token.ToLowerInvariant() switch
            {
                "control" => s_keys["control"],
                "shift" => s_keys["shift"],
                "alt" => s_keys["alt"],
                "meta" => s_keys["meta"],
                _ => throw Invalid($"unknown modifier '{token}'"),
            };
            if (!result.Contains(key)) { result.Add(key); }
        }
        return result;
    }

    private static int Normalize(double value, double origin, double size)
        => (int)Math.Round((value - origin) * 65535d / Math.Max(1d, size - 1d));

    private static int CheckedDelta(double value)
    {
        var raw = value * 120d;
        return raw is < int.MinValue or > int.MaxValue
            ? throw Invalid("wheel delta is outside the Win32 range")
            : (int)Math.Round(raw);
    }

    private static bool FinitePositive(double value) => double.IsFinite(value) && value > 0;
    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
    private static InspectorRpcException Unsupported(string message)
        => new(InspectorErrorCode.UnsupportedCapability, message);
}
