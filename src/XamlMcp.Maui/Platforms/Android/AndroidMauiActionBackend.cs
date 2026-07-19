using System.Globalization;
using Android.OS;
using Android.Views;
using Android.Views.Accessibility;
using Microsoft.Maui;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using View = Android.Views.View;

namespace XamlMcp.Maui.Platforms.Android;

/// <summary>Discovers and invokes actions exposed by the current Android accessibility node.</summary>
internal sealed class AndroidMauiActionBackend : IMauiActionBackend
{
    private static readonly HashSet<string> s_patterns =
    [
        "invoke", "select", "addToSelection", "removeFromSelection",
        "expand", "collapse", "value", "rangeValue", "scroll",
    ];

    public IReadOnlyList<string> GetPatterns(MauiPlatformViewLease target)
    {
        var view = Resolve(target);
        using var node = view.CreateAccessibilityNodeInfo();
        if (node is null) { return []; }
        var actions = node.ActionList?.Select(action => action.Id).ToArray() ?? [];
        using var range = node.GetRangeInfo();
        using var collection = node.GetCollectionInfo();
        return AndroidActionPolicy.GetPatterns(
            actions,
            node.Enabled,
            node.Editable,
            range is not null && target.LogicalElement is IRange,
            collection?.SelectionMode == 2);
    }

    public async Task<ActionResult> InvokeAsync(
        MauiPlatformViewLease target,
        ActionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (!s_patterns.Contains(request.Pattern))
        {
            throw Invalid($"Unknown Android MAUI action pattern '{request.Pattern}'.");
        }
        var view = Resolve(target);
        var supported = GetPatterns(target);
        if (!supported.Contains(request.Pattern, StringComparer.Ordinal))
        {
            throw Cannot(request.Pattern, view, "the accessibility action is unavailable");
        }

        using var before = view.CreateAccessibilityNodeInfo()
            ?? throw Cannot(request.Pattern, view, "the accessibility node is unavailable");
        using var arguments = CreateArguments(target, before, request);
        var actionId = request.Pattern == "scroll"
            ? ScrollAction(before, request)
            : AndroidActionPolicy.ActionId(request.Pattern);
        var scrollX = view.ScrollX;
        var scrollY = view.ScrollY;
        if (!view.PerformAccessibilityAction(
            (global::Android.Views.Accessibility.Action)actionId,
            arguments))
        {
            throw Cannot(request.Pattern, view, "Android rejected the accessibility action");
        }
        await WaitForPostconditionAsync(
            request.Pattern, view, scrollX, scrollY, cancellationToken);
        target.EnsureCurrent();
        using var after = view.CreateAccessibilityNodeInfo()
            ?? throw Cannot(request.Pattern, view, "the post-action accessibility node is unavailable");
        var state = Verify(target, request, view, before, after, scrollX, scrollY);
        return new ActionResult(request.Pattern, state);
    }

    private static async Task WaitForPostconditionAsync(
        string pattern,
        View view,
        int scrollX,
        int scrollY,
        CancellationToken cancellationToken)
    {
        var attempts = pattern == "scroll" ? 30 : 1;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(16));
            if (cancellationToken.IsCancellationRequested)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.OutcomeIndeterminate,
                    "Android accepted the accessibility action before cancellation; its outcome is indeterminate.");
            }
            if (pattern != "scroll" || view.ScrollX != scrollX || view.ScrollY != scrollY)
            {
                return;
            }
        }
    }

    private static Bundle CreateArguments(
        MauiPlatformViewLease target,
        AccessibilityNodeInfo node,
        ActionRequest request)
    {
        if (request.Pattern == "value")
        {
            var bundle = new Bundle();
            using var value = new Java.Lang.String(request.Args?.Text ?? string.Empty);
            bundle.PutCharSequence(
                AccessibilityNodeInfo.ActionArgumentSetTextCharsequence,
                value);
            return bundle;
        }
        if (request.Pattern == "rangeValue")
        {
            if (!double.TryParse(request.Args?.Text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
            {
                throw Invalid("rangeValue requires a finite numeric args.text");
            }
            if (target.LogicalElement is not IRange logicalRange)
            {
                throw Cannot(request.Pattern, null, "the MAUI logical range is unavailable");
            }
            if (value < logicalRange.Minimum || value > logicalRange.Maximum)
            {
                throw Invalid($"rangeValue must be between {logicalRange.Minimum.ToString(CultureInfo.InvariantCulture)} and {logicalRange.Maximum.ToString(CultureInfo.InvariantCulture)}");
            }
            using var range = node.GetRangeInfo()
                ?? throw Cannot(request.Pattern, null, "the range metadata is unavailable");
            var nativeValue = AndroidActionPolicy.ToNativeRangeValue(
                value,
                logicalRange.Minimum,
                logicalRange.Maximum,
                range.Min,
                range.Max);
            var bundle = new Bundle();
            bundle.PutFloat(AccessibilityNodeInfo.ActionArgumentProgressValue, nativeValue);
            return bundle;
        }
        return new Bundle();
    }

    private static int ScrollAction(AccessibilityNodeInfo node, ActionRequest request)
    {
        ValidatePercent(request.ScrollHorizontal, "scrollHorizontal");
        ValidatePercent(request.ScrollVertical, "scrollVertical");
        var requested = request.ScrollVertical ?? request.ScrollHorizontal
            ?? throw Invalid("scroll requires at least one percentage");
        var actions = node.ActionList?.Select(action => action.Id).ToHashSet() ?? [];
        var action = requested <= 0
            ? AndroidActionPolicy.ScrollBackward
            : AndroidActionPolicy.ScrollForward;
        if (!actions.Contains(action))
        {
            throw Cannot("scroll", null, "the requested scroll direction is unavailable");
        }
        return action;
    }

    private static ValueDto? Verify(
        MauiPlatformViewLease target,
        ActionRequest request,
        View view,
        AccessibilityNodeInfo before,
        AccessibilityNodeInfo after,
        int scrollX,
        int scrollY)
    {
        switch (request.Pattern)
        {
            case "select":
            case "addToSelection":
                Ensure(after.Selected, request.Pattern, view, "the node did not become selected");
                return Encode(after.Selected);
            case "removeFromSelection":
                Ensure(!after.Selected, request.Pattern, view, "the node remained selected");
                return Encode(after.Selected);
            case "expand":
                Ensure(HasAction(after, AndroidActionPolicy.Collapse), request.Pattern, view,
                    "the node did not enter its expanded action state");
                return null;
            case "collapse":
                Ensure(HasAction(after, AndroidActionPolicy.Expand), request.Pattern, view,
                    "the node did not enter its collapsed action state");
                return null;
            case "value":
                var text = AndroidActionPolicy.PostActionText(
                    target.LogicalElement, after.Text?.ToString());
                Ensure(string.Equals(text, request.Args?.Text ?? string.Empty, StringComparison.Ordinal),
                    request.Pattern, view, "the node did not retain the requested text");
                return Encode(text);
            case "rangeValue":
                using (var range = after.GetRangeInfo())
                {
                    var requested = double.Parse(request.Args!.Text!, CultureInfo.InvariantCulture);
                    var logicalRange = target.LogicalElement as IRange;
                    Ensure(range is not null
                            && logicalRange is not null
                            && Math.Abs(logicalRange.Value - requested) <= 0.001,
                        request.Pattern, view, "the MAUI range did not retain the requested value");
                    return Encode(logicalRange!.Value);
                }
            case "scroll":
                Ensure(view.ScrollX != scrollX || view.ScrollY != scrollY,
                    request.Pattern, view, "the view did not report a changed scroll offset");
                return null;
            case "invoke":
                _ = before;
                return null;
            default:
                return null;
        }
    }

    private static bool HasAction(AccessibilityNodeInfo node, int actionId)
        => node.ActionList?.Any(action => action.Id == actionId) == true;

    private static View Resolve(MauiPlatformViewLease target)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.EnsureCurrent();
        return target.PlatformView as View
            ?? throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                "the MAUI target is not an Android View");
    }

    private static ValueDto Encode(object? value)
        => value switch
        {
            bool boolean => new ValueDto(ValueKind.Boolean, boolean ? "true" : "false", null, null, false),
            float number => new ValueDto(ValueKind.Number,
                number.ToString("R", CultureInfo.InvariantCulture), null, null, false),
            double number => new ValueDto(ValueKind.Number,
                number.ToString("R", CultureInfo.InvariantCulture), null, null, false),
            _ => new ValueDto(ValueKind.String,
                Convert.ToString(value, CultureInfo.InvariantCulture), null, null, false),
        };

    private static void ValidatePercent(double? value, string name)
    {
        if (value is { } percent && (!double.IsFinite(percent) || percent is < 0 or > 100))
        { throw Invalid($"{name} must be between 0 and 100"); }
    }

    private static void Ensure(bool condition, string pattern, View view, string reason)
    {
        if (!condition) { throw Cannot(pattern, view, reason); }
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
    private static InspectorRpcException Cannot(string pattern, View? view, string reason)
        => new(
            InspectorErrorCode.CannotExecute,
            $"Pattern '{pattern}' cannot execute on {view?.GetType().Name ?? "Android view"}: {reason}.");
}
