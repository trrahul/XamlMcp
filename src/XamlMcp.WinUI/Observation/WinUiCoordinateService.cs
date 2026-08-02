using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Nodes;

namespace XamlMcp.WinUI.Observation;

/// <summary>Bounded root-relative geometry hit testing for WinUI.</summary>
public sealed class WinUiCoordinateService
{
    private const int MaxNodes = 10_000;
    private readonly WinUiNodeRegistry _nodes;
    private readonly Func<IReadOnlyList<DependencyObject>> _roots;

    /// <summary>Creates the service over the session registry and current visual roots.</summary>
    public WinUiCoordinateService(
        WinUiNodeRegistry nodes,
        Func<IReadOnlyList<DependencyObject>> roots)
    {
        _nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
        _roots = roots ?? throw new ArgumentNullException(nameof(roots));
    }

    /// <summary>Returns containing visual bounds ordered by depth and then area.</summary>
    public HitTestResult HitTest(HitTestRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateCoordinates(request);
        var root = ResolveRoot(request.Root);
        var scaling = root.XamlRoot?.RasterizationScale ?? 1d;
        if (!double.IsFinite(scaling) || scaling <= 0) scaling = 1d;
        var snapshotId = _nodes.BeginSnapshot();
        if (!TryBounds(root, root, out var rootBounds)
            || !Contains(rootBounds, request.X, request.Y))
        {
            return new HitTestResult(snapshotId, scaling, []);
        }

        var hits = new List<Hit>();
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<(DependencyObject Node, int Depth)>();
        stack.Push((root, 0));
        var order = 0;
        while (stack.TryPop(out var pending))
        {
            if (!visited.Add(pending.Node)) continue;
            if (visited.Count > MaxNodes) throw TooLarge();
            if (pending.Node is UIElement { Visibility: not Visibility.Visible }) continue;

            if (pending.Node is FrameworkElement element
                && TryBounds(element, root, out var bounds)
                && Contains(bounds, request.X, request.Y))
            {
                hits.Add(new Hit(element, bounds, pending.Depth, order));
            }
            order++;

            var count = VisualTreeHelper.GetChildrenCount(pending.Node);
            for (var index = count - 1; index >= 0; index--)
            {
                stack.Push((VisualTreeHelper.GetChild(pending.Node, index), pending.Depth + 1));
            }
        }

        var entries = hits
            .OrderByDescending(hit => hit.Depth)
            .ThenBy(hit => hit.Bounds.Width * hit.Bounds.Height)
            .ThenBy(hit => hit.Order)
            .Select(hit => new VisualMapEntryDto(
                new NodeRef(snapshotId, _nodes.Record(hit.Node)),
                hit.Node.GetType().Name,
                hit.Node.Name,
                hit.Bounds))
            .ToArray();
        return new HitTestResult(snapshotId, scaling, entries);
    }

    private FrameworkElement ResolveRoot(TargetDto? target)
    {
        if (target is not null)
        {
            if (UsesStyleClass(target))
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.UnsupportedCapability,
                    "WinUI does not support 'target.styleClass' (capability is false).");
            }
            return CreateResolver().Resolve(target) as FrameworkElement
                ?? throw Invalid("The selected hit-test root is not a WinUI FrameworkElement.");
        }

        var candidates = _roots();
        return candidates.Count switch
        {
            0 => throw Invalid("Hit testing requires one application root."),
            1 when candidates[0] is FrameworkElement root => root,
            1 => throw Invalid("The application root is not a WinUI FrameworkElement."),
            _ => throw Ambiguous(candidates),
        };
    }

    private CoordinateTargetResolver<DependencyObject> CreateResolver()
        => new(
            _nodes,
            _roots,
            Children,
            node => new TargetNodeInfo(
                node.GetType().Name,
                (node as FrameworkElement)?.Name,
                AutomationProperties.GetAutomationId(node),
                WinUiNodeText.Extract(node),
                []));

    private static bool UsesStyleClass(TargetDto target)
        => target.StyleClass is not null || target.Within is { } within && UsesStyleClass(within);

    private InspectorRpcException Ambiguous(IReadOnlyList<DependencyObject> candidates)
    {
        var snapshotId = _nodes.BeginSnapshot();
        var details = candidates.Take(8).Select(root => new TargetCandidateDto(
            new NodeRef(snapshotId, _nodes.Record(root)),
            Bound(root.GetType().Name)!,
            Bound((root as FrameworkElement)?.Name),
            Bound(AutomationProperties.GetAutomationId(root)),
            null,
            [],
            null)).ToArray();
        return new InspectorRpcException(
            InspectorErrorCode.AmbiguousTarget,
            $"Hit testing found {candidates.Count} application roots; specify root.",
            new AmbiguousTargetDetails(candidates.Count, details));
    }

    private static IReadOnlyList<DependencyObject> Children(DependencyObject node)
    {
        var count = VisualTreeHelper.GetChildrenCount(node);
        var children = new DependencyObject[count];
        for (var index = 0; index < count; index++) children[index] = VisualTreeHelper.GetChild(node, index);
        return children;
    }

    private static bool TryBounds(FrameworkElement element, FrameworkElement root, out RectDto bounds)
    {
        bounds = default!;
        if (!double.IsFinite(element.ActualWidth) || !double.IsFinite(element.ActualHeight)
            || element.ActualWidth < 0 || element.ActualHeight < 0)
        {
            return false;
        }
        try
        {
            var rect = element.TransformToVisual(root).TransformBounds(
                new global::Windows.Foundation.Rect(0, 0, element.ActualWidth, element.ActualHeight));
            if (!new[] { rect.X, rect.Y, rect.Width, rect.Height }.All(double.IsFinite)) return false;
            bounds = new RectDto(rect.X, rect.Y, rect.Width, rect.Height);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool Contains(RectDto bounds, double x, double y)
        => bounds.Width > 0 && bounds.Height > 0
            && x >= bounds.X && y >= bounds.Y
            && x <= bounds.X + bounds.Width && y <= bounds.Y + bounds.Height;
    private static string? Bound(string? value)
        => value is null || value.Length <= 256 ? value : value[..256];
    private static void ValidateCoordinates(HitTestRequest request)
    {
        if (!double.IsFinite(request.X) || !double.IsFinite(request.Y))
        {
            throw Invalid("Hit-test x and y must be finite root-logical coordinates.");
        }
    }
    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
    private static InspectorRpcException TooLarge()
        => new(InspectorErrorCode.TooLarge, $"WinUI hit-test traversal exceeded {MaxNodes} nodes.");

    private sealed record Hit(FrameworkElement Node, RectDto Bounds, int Depth, int Order);
}
