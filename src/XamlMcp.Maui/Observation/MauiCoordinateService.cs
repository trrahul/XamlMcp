using Microsoft.Maui;
using Microsoft.Maui.Controls;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Maui.Nodes;

namespace XamlMcp.Maui.Observation;

/// <summary>Bounded root-relative geometry hit testing for MAUI logical visuals.</summary>
public sealed class MauiCoordinateService(
    MauiNodeRegistry nodes,
    IMauiRootsProvider roots)
{
    private const int MaxNodes = 10_000;
    private readonly MauiCoordinateBoundsProvider _bounds = new();

    /// <summary>Returns containing visual bounds ordered by depth and then area.</summary>
    public HitTestResult HitTest(HitTestRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateCoordinates(request);
        var root = ResolveRoot(request.Root);
        var snapshotId = nodes.BeginSnapshot();
        if (!_bounds.TryGetBounds(root, root, out var rootBounds)
            || !Contains(rootBounds, request.X, request.Y))
        {
            return new HitTestResult(snapshotId, 1d, []);
        }

        var hits = new List<Hit>();
        var visited = new HashSet<IVisualTreeElement>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<(IVisualTreeElement Node, int Depth)>();
        stack.Push((root, 0));
        var order = 0;
        while (stack.TryPop(out var pending))
        {
            if (!visited.Add(pending.Node)) continue;
            if (visited.Count > MaxNodes) throw TooLarge();

            if (pending.Node is IView
                && pending.Node is not VisualElement { IsVisible: false }
                && _bounds.TryGetBounds(pending.Node, root, out var bounds)
                && Contains(bounds, request.X, request.Y))
            {
                hits.Add(new Hit(pending.Node, bounds, pending.Depth, order));
            }
            order++;

            var children = pending.Node.GetVisualChildren();
            for (var index = children.Count - 1; index >= 0; index--)
            {
                stack.Push((children[index], pending.Depth + 1));
            }
        }

        var entries = hits
            .OrderByDescending(hit => hit.Depth)
            .ThenBy(hit => hit.Bounds.Width * hit.Bounds.Height)
            .ThenBy(hit => hit.Order)
            .Select(hit => new VisualMapEntryDto(
                new NodeRef(snapshotId, nodes.Record(hit.Node)),
                hit.Node.GetType().Name,
                (hit.Node as Element)?.AutomationId,
                hit.Bounds))
            .ToArray();
        return new HitTestResult(snapshotId, 1d, entries);
    }

    private IVisualTreeElement ResolveRoot(TargetDto? target)
    {
        if (target is not null) return ResolveVisualRoot(CreateResolver().Resolve(target));
        var candidates = roots.GetRoots();
        return candidates.Count switch
        {
            0 => throw Invalid("Hit testing requires one application root."),
            1 => ResolveVisualRoot(candidates[0]),
            _ => throw Ambiguous(candidates),
        };
    }

    private static IVisualTreeElement ResolveVisualRoot(IVisualTreeElement candidate)
    {
        if (candidate is not Window window) return candidate;
        if (window.Page is not VisualElement { IsVisible: true } page)
        {
            throw Invalid("The selected MAUI window has no visible page.");
        }
        if (HasPositiveFrame(page)) return page;
        if (page is ContentPage { Content: IVisualTreeElement content }
            && content is not VisualElement { IsVisible: false })
        {
            return content;
        }
        return page;
    }

    private static bool HasPositiveFrame(IView view)
        => double.IsFinite(view.Frame.Width) && view.Frame.Width > 0
            && double.IsFinite(view.Frame.Height) && view.Frame.Height > 0;

    private CoordinateTargetResolver<IVisualTreeElement> CreateResolver()
        => new(
            nodes,
            roots.GetRoots,
            node => node.GetVisualChildren(),
            node => new TargetNodeInfo(
                node.GetType().Name,
                (node as Element)?.AutomationId,
                (node as Element)?.AutomationId,
                MauiNodeText.Extract(node),
                node is StyleableElement { StyleClass: { } classes }
                    ? classes.ToArray()
                    : []));

    private InspectorRpcException Ambiguous(IReadOnlyList<IVisualTreeElement> candidates)
    {
        var snapshotId = nodes.BeginSnapshot();
        var details = candidates.Take(8).Select(root => new TargetCandidateDto(
            new NodeRef(snapshotId, nodes.Record(root)),
            Bound(root.GetType().Name)!,
            Bound((root as Element)?.AutomationId),
            Bound((root as Element)?.AutomationId),
            null,
            root is StyleableElement { StyleClass: { } classes }
                ? classes.Take(8).Select(Bound).OfType<string>().ToArray()
                : [],
            null)).ToArray();
        return new InspectorRpcException(
            InspectorErrorCode.AmbiguousTarget,
            $"Hit testing found {candidates.Count} application roots; specify root.",
            new AmbiguousTargetDetails(candidates.Count, details));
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
        => new(InspectorErrorCode.TooLarge, $"MAUI hit-test traversal exceeded {MaxNodes} nodes.");

    private sealed record Hit(IVisualTreeElement Node, RectDto Bounds, int Depth, int Order);
}
