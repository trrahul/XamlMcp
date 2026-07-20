using Android.OS;
using Android.Views;
using Android.Views.InputMethods;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using View = Android.Views.View;
using Activity = Android.App.Activity;

namespace XamlMcp.Maui.Platforms.Android;

/// <summary>Routes synthetic touch, wheel, key, and committed text through the activity decor.</summary>
internal sealed class AndroidMauiInputBackend(AndroidMauiPlatformJournal journal)
    : IMauiInputBackend
{
    public bool SupportsRaw => false;
    public string Mechanism => "routed";

    public Task<InputResult> SendAsync(
        MauiPlatformViewLease? target,
        InputRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<AndroidInputStep> steps;
        try { steps = AndroidInputPolicy.Plan(request); }
        catch (ArgumentException)
        {
            if (string.Equals(request.Mechanism, "raw", StringComparison.Ordinal))
            {
                throw Unsupported("Android MAUI does not support raw input");
            }
            if (string.Equals(request.Kind, "key", StringComparison.Ordinal))
            {
                throw Unsupported("the requested key is not mapped on Android");
            }
            throw Invalid("the Android routed input request is invalid");
        }
        var (activity, decor, view) = Resolve(target);
        if (request.Kind == "key" && view is not null && !view.HasFocus && !view.RequestFocus())
        {
            throw Cannot("Android could not focus the requested key target");
        }
        var (x, y) = Coordinates(request, decor, view, activity);
        var sequenceStart = SystemClock.UptimeMillis();
        var started = false;
        foreach (var step in steps)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                if (started)
                {
                    throw new InspectorRpcException(
                        InspectorErrorCode.OutcomeIndeterminate,
                        "Android routed input started before cancellation; its outcome is indeterminate.");
                }
                cancellationToken.ThrowIfCancellationRequested();
            }
            if (target is not null) { target.EnsureCurrent(); }
            var accepted = step.Kind switch
            {
                AndroidInputStepKind.TouchDown => DispatchMotion(
                    decor, MotionEventActions.Down, sequenceStart, x, y, 0, 0),
                AndroidInputStepKind.TouchMove => DispatchMotion(
                    decor, MotionEventActions.HoverMove, sequenceStart, x, y, 0, 0),
                AndroidInputStepKind.TouchUp => DispatchMotion(
                    decor, MotionEventActions.Up, sequenceStart, x, y, 0, 0),
                AndroidInputStepKind.Scroll => DispatchMotion(
                    decor, MotionEventActions.Scroll, sequenceStart, x, y,
                    step.Horizontal, step.Vertical),
                AndroidInputStepKind.KeyDown => DispatchKey(
                    activity, KeyEventActions.Down, sequenceStart, step.KeyCode!.Value, request),
                AndroidInputStepKind.KeyUp => DispatchKey(
                    activity, KeyEventActions.Up, sequenceStart, step.KeyCode!.Value, request),
                AndroidInputStepKind.CommitText => CommitText(view, activity, step.Text!),
                _ => false,
            };
            if (!AndroidInputPolicy.CompletesStep(step.Kind, accepted, started))
            {
                if (started)
                {
                    throw new InspectorRpcException(
                        InspectorErrorCode.OutcomeIndeterminate,
                        "Android accepted only part of the routed input sequence; its outcome is indeterminate.");
                }
                throw Cannot("Android rejected the routed input event");
            }
            started = true;
        }
        journal.Record("routed-input", "/android/input");
        if (cancellationToken.IsCancellationRequested)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.OutcomeIndeterminate,
                "Android routed input started before cancellation; its outcome is indeterminate.");
        }
        var logical = target?.LogicalElement;
        var name = logical is Element element ? element.AutomationId : null;
        return Task.FromResult(new InputResult(
            Mechanism,
            request.Kind,
            logical?.GetType().Name,
            string.IsNullOrWhiteSpace(name) ? null : name));
    }

    private static (Activity Activity, View Decor, View? Target) Resolve(
        MauiPlatformViewLease? target)
    {
        if (target is not null)
        {
            target.EnsureCurrent();
            var owner = target.Owner as AndroidMauiViewOwner
                ?? throw Unsupported("the MAUI target has no Android owner");
            return (owner.Activity, owner.DecorView,
                target.PlatformView as View
                    ?? throw Unsupported("the MAUI target is not an Android View"));
        }
        var activity = AndroidMauiComposition.CurrentActivity
            ?? throw Unsupported("the MAUI application has no current Android activity");
        return (activity,
            activity.Window?.DecorView
                ?? throw Unsupported("the current Android activity has no decor view"),
            null);
    }

    private static (float X, float Y) Coordinates(
        InputRequest request,
        View decor,
        View? target,
        Activity activity)
    {
        var density = activity.Resources?.DisplayMetrics?.Density ?? 1f;
        double x;
        double y;
        if (request.X.HasValue || request.Y.HasValue)
        {
            if (request.X is not { } requestedX || request.Y is not { } requestedY
                || !double.IsFinite(requestedX) || !double.IsFinite(requestedY))
            {
                throw Invalid("Android pointer input requires finite x and y together");
            }
            x = requestedX * density;
            y = requestedY * density;
        }
        else if (target is not null)
        {
            var targetScreen = new int[2];
            var decorScreen = new int[2];
            target.GetLocationOnScreen(targetScreen);
            decor.GetLocationOnScreen(decorScreen);
            x = targetScreen[0] - decorScreen[0] + target.Width / 2d;
            y = targetScreen[1] - decorScreen[1] + target.Height / 2d;
        }
        else if (request.Kind is "key" or "type")
        {
            return (0, 0);
        }
        else
        {
            throw Invalid("Android root pointer input requires x and y");
        }
        if (x < 0 || y < 0 || x >= decor.Width || y >= decor.Height)
        {
            throw Invalid("Android pointer coordinates are outside the current window");
        }
        return ((float)x, (float)y);
    }

    private static bool DispatchMotion(
        View decor,
        MotionEventActions action,
        long downTime,
        float x,
        float y,
        double horizontal,
        double vertical)
    {
        var now = SystemClock.UptimeMillis();
        MotionEvent motion;
        if (action == MotionEventActions.Scroll)
        {
            using var properties = new MotionEvent.PointerProperties
            {
                Id = 0,
                ToolType = MotionEventToolType.Mouse,
            };
            using var coordinates = new MotionEvent.PointerCoords
            {
                X = x,
                Y = y,
            };
            coordinates.SetAxisValue(Axis.Hscroll, (float)horizontal);
            coordinates.SetAxisValue(Axis.Vscroll, (float)vertical);
            motion = MotionEvent.Obtain(
                downTime, now, action, 1,
                [properties], [coordinates],
                MetaKeyStates.None,
                MotionEventButtonState.Primary,
                1, 1, 0, (Edge)0,
                InputSourceType.Mouse,
                MotionEventFlags.None)
                ?? throw Cannot("Android could not allocate a routed scroll event");
        }
        else
        {
            motion = MotionEvent.Obtain(downTime, now, action, x, y, MetaKeyStates.None)
                ?? throw Cannot("Android could not allocate a routed motion event");
        }
        try
        {
            motion.SetSource(action is MotionEventActions.Scroll or MotionEventActions.HoverMove
                ? InputSourceType.Mouse
                : InputSourceType.Touchscreen);
            if (action is MotionEventActions.Scroll or MotionEventActions.HoverMove)
            {
                return decor.DispatchGenericMotionEvent(motion);
            }
            return decor.DispatchTouchEvent(motion);
        }
        finally
        {
            motion.Recycle();
            motion.Dispose();
        }
    }

    private static bool DispatchKey(
        Activity activity,
        KeyEventActions action,
        long downTime,
        int keyCode,
        InputRequest request)
    {
        var now = SystemClock.UptimeMillis();
        using var key = new KeyEvent(
            downTime, now, action, (Keycode)keyCode, 0, Modifiers(request.Modifiers));
        return activity.DispatchKeyEvent(key);
    }

    private static bool CommitText(View? target, Activity activity, string text)
    {
        var focused = target;
        if (focused is not null && !focused.HasFocus && !focused.RequestFocus()) { return false; }
        focused ??= activity.CurrentFocus ?? activity.Window?.DecorView?.FindFocus();
        if (focused is null || !focused.HasFocus) { return false; }
        using var info = new EditorInfo();
        var connection = focused.OnCreateInputConnection(info);
        if (connection is null) { return false; }
        try
        {
            using var value = new Java.Lang.String(text);
            return connection.CommitText(value, 1);
        }
        finally
        {
            connection.Dispose();
        }
    }

    private static MetaKeyStates Modifiers(string text)
    {
        var result = MetaKeyStates.None;
        foreach (var raw in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            result |= raw switch
            {
                "control" => MetaKeyStates.CtrlOn,
                "shift" => MetaKeyStates.ShiftOn,
                "alt" => MetaKeyStates.AltOn,
                "meta" => MetaKeyStates.MetaOn,
                _ => throw Invalid($"Unknown Android modifier '{raw}'"),
            };
        }
        return result;
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
    private static InspectorRpcException Unsupported(string message)
        => new(InspectorErrorCode.UnsupportedCapability, message);
    private static InspectorRpcException Cannot(string message)
        => new(InspectorErrorCode.CannotExecute, message);
}
