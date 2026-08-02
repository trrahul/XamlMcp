using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf.Observation;

/// <summary>Native WPF hit testing with root-logical visual maps.</summary>
public sealed class WpfCoordinateService(
    WpfNodeRegistry nodes,
    IWpfRootsProvider roots)
{
    private const int MaxNodes = 10_000;

    /// <summary>Returns the native deepest-first hit chain for one selected visual root.</summary>
    public XamlMcp.Protocol.HitTestResult HitTest(HitTestRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateCoordinates(request);
        var root = ResolveRoot(request.Root);
        var dpi = VisualTreeHelper.GetDpi(root).DpiScaleX;
        var scaling = double.IsFinite(dpi) && dpi > 0 ? dpi : 1d;
        var snapshotId = nodes.BeginSnapshot();
        if (!ContainsRootPoint(root, request.X, request.Y))
        {
            return new XamlMcp.Protocol.HitTestResult(snapshotId, scaling, []);
        }

        var hit = VisualTreeHelper.HitTest(root, new Point(request.X, request.Y))?.VisualHit;
        if (hit is null)
        {
            return new XamlMcp.Protocol.HitTestResult(snapshotId, scaling, []);
        }

        var entries = new List<VisualMapEntryDto>();
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        var reachedRoot = false;
        for (var current = hit; current is not null && visited.Add(current); current = VisualTreeHelper.GetParent(current))
        {
            if (visited.Count > MaxNodes) throw TooLarge();
            entries.Add(Map(current, root, snapshotId));
            if (!ReferenceEquals(current, root)) continue;
            reachedRoot = true;
            break;
        }
        if (!reachedRoot)
        {
            return new XamlMcp.Protocol.HitTestResult(snapshotId, scaling, []);
        }
        return new XamlMcp.Protocol.HitTestResult(snapshotId, scaling, entries);
    }

    /// <summary>Resolves one exact or locator target without creating a successful-match snapshot.</summary>
    internal Visual ResolveTarget(TargetDto target) => ResolveRoot(target);

    private Visual ResolveRoot(TargetDto? target)
    {
        if (target is not null)
        {
            if (UsesStyleClass(target))
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.UnsupportedCapability,
                    "WPF does not support 'target.styleClass' (capability is false).");
            }
            return CreateResolver().Resolve(target) as Visual
                ?? throw Invalid("The selected hit-test root is not a WPF Visual.");
        }

        var candidates = roots.GetRoots();
        return candidates.Count switch
        {
            0 => throw Invalid("Hit testing requires one application root."),
            1 when candidates[0] is Visual root => root,
            1 => throw Invalid("The application root is not a WPF Visual."),
            _ => throw Ambiguous(candidates),
        };
    }

    private CoordinateTargetResolver<DependencyObject> CreateResolver()
        => new(
            nodes,
            roots.GetRoots,
            Children,
            node => new TargetNodeInfo(
                node.GetType().Name,
                (node as FrameworkElement)?.Name,
                AutomationProperties.GetAutomationId(node),
                WpfNodeText.Extract(node),
                []));

    private static IReadOnlyList<DependencyObject> Children(DependencyObject node)
    {
        var children = new List<DependencyObject>();
        if (node is Visual or Visual3D)
        {
            var count = VisualTreeHelper.GetChildrenCount(node);
            for (var index = 0; index < count; index++) children.Add(VisualTreeHelper.GetChild(node, index));
        }
        if (node is TextBlock textBlock) children.AddRange(textBlock.Inlines.Cast<Inline>());
        return children;
    }

    private static bool UsesStyleClass(TargetDto target)
        => target.StyleClass is not null || target.Within is { } within && UsesStyleClass(within);

    private InspectorRpcException Ambiguous(IReadOnlyList<DependencyObject> candidates)
    {
        var snapshotId = nodes.BeginSnapshot();
        var details = candidates.Take(8).Select(root => new TargetCandidateDto(
            new NodeRef(snapshotId, nodes.Record(root)),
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

    private VisualMapEntryDto Map(DependencyObject node, Visual root, long snapshotId)
    {
        if (node is not Visual visual)
        {
            throw Invalid($"The {node.GetType().Name} hit is not a two-dimensional WPF Visual.");
        }
        var size = node is UIElement element
            ? element.RenderSize
            : VisualTreeHelper.GetDescendantBounds(visual).Size;
        var bounds = visual.TransformToAncestor(root).TransformBounds(new Rect(new Point(), size));
        if (!new[] { bounds.X, bounds.Y, bounds.Width, bounds.Height }.All(double.IsFinite))
        {
            throw Invalid($"The {node.GetType().Name} hit has non-finite root-relative bounds.");
        }
        return new VisualMapEntryDto(
            new NodeRef(snapshotId, nodes.Record(node)),
            node.GetType().Name,
            (node as FrameworkElement)?.Name,
            new RectDto(bounds.X, bounds.Y, bounds.Width, bounds.Height));
    }

    private static bool ContainsRootPoint(Visual root, double x, double y)
    {
        var bounds = root is UIElement element
            ? new Rect(new Point(), element.RenderSize)
            : VisualTreeHelper.GetDescendantBounds(root);
        return !bounds.IsEmpty && x >= 0 && y >= 0 && x <= bounds.Width && y <= bounds.Height;
    }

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
        => new(InspectorErrorCode.TooLarge, $"WPF hit-test parent walk exceeded {MaxNodes} nodes.");
}
