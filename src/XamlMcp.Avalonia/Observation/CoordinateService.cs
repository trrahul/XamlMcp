using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using XamlMcp.Agent.Hosting;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Observation;

/// <summary>Native Avalonia hit testing with root-logical visual maps.</summary>
public sealed class CoordinateService(
    NodeRegistry nodes,
    IRootsProvider roots)
{
    private const int MaxNodes = 10_000;

    /// <summary>Returns the native deepest-first hit chain for one selected visual root.</summary>
    public HitTestResult HitTest(HitTestRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateCoordinates(request);
        var root = ResolveRoot(request.Root);
        var scaling = TopLevel.GetTopLevel(root)?.RenderScaling ?? 1d;
        if (!double.IsFinite(scaling) || scaling <= 0) scaling = 1d;

        var snapshotId = nodes.BeginSnapshot();
        if (!ContainsRootPoint(root, request.X, request.Y))
        {
            return new HitTestResult(snapshotId, scaling, []);
        }

        var point = new Point(request.X, request.Y);
        var hit = root is IInputElement input
            ? input.InputHitTest(point, enabledElementsOnly: false) as Visual
            : root.GetVisualAt(point);
        if (hit is null)
        {
            return new HitTestResult(snapshotId, scaling, []);
        }

        var entries = new List<VisualMapEntryDto>();
        var visited = new HashSet<Visual>(ReferenceEqualityComparer.Instance);
        var reachedRoot = false;
        for (var current = hit; current is not null && visited.Add(current); current = current.GetVisualParent())
        {
            if (visited.Count > MaxNodes) throw TooLarge();
            entries.Add(Map(current, root, snapshotId));
            if (!ReferenceEquals(current, root)) continue;
            reachedRoot = true;
            break;
        }
        if (!reachedRoot)
        {
            return new HitTestResult(snapshotId, scaling, []);
        }
        return new HitTestResult(snapshotId, scaling, entries);
    }

    /// <summary>Resolves one exact or locator target without creating a successful-match snapshot.</summary>
    internal Visual ResolveTarget(TargetDto target) => ResolveRoot(target);

    private Visual ResolveRoot(TargetDto? target)
    {
        if (target is not null)
        {
            return CreateResolver().Resolve(target) as Visual
                ?? throw Invalid("The selected hit-test root is not an Avalonia visual.");
        }

        var candidates = roots.GetRoots();
        return candidates.Count switch
        {
            0 => throw Invalid("Hit testing requires one application root."),
            1 => candidates[0],
            _ => throw Ambiguous(candidates),
        };
    }

    private CoordinateTargetResolver<AvaloniaObject> CreateResolver()
        => new(
            nodes,
            roots.GetRoots,
            node => node is Visual visual
                ? visual.GetVisualChildren().Cast<AvaloniaObject>().ToArray()
                : [],
            node => new TargetNodeInfo(
                node.GetType().Name,
                (node as StyledElement)?.Name,
                node is StyledElement styled ? AutomationProperties.GetAutomationId(styled) : null,
                NodeText.Extract(node),
                node is StyledElement classes
                    ? classes.Classes.Where(value => !value.StartsWith(':')).ToArray()
                    : []));

    private InspectorRpcException Ambiguous(IReadOnlyList<TopLevel> candidates)
    {
        var snapshotId = nodes.BeginSnapshot();
        var details = candidates.Take(TargetResolverMaximumCandidates)
            .Select(root => new TargetCandidateDto(
                new NodeRef(snapshotId, nodes.Record(root)),
                Bound(root.GetType().Name)!,
                Bound(root.Name),
                Bound(AutomationProperties.GetAutomationId(root)),
                null,
                [],
                null))
            .ToArray();
        return new InspectorRpcException(
            InspectorErrorCode.AmbiguousTarget,
            $"Hit testing found {candidates.Count} application roots; specify root.",
            new AmbiguousTargetDetails(candidates.Count, details));
    }

    private VisualMapEntryDto Map(Visual visual, Visual root, long snapshotId)
    {
        var transform = visual.TransformToVisual(root)
            ?? throw Invalid($"The {visual.GetType().Name} hit cannot be transformed to the selected root.");
        var local = new Rect(0, 0, visual.Bounds.Width, visual.Bounds.Height);
        var points = new[]
        {
            transform.Transform(local.TopLeft),
            transform.Transform(local.TopRight),
            transform.Transform(local.BottomLeft),
            transform.Transform(local.BottomRight),
        };
        var left = points.Min(point => point.X);
        var top = points.Min(point => point.Y);
        var right = points.Max(point => point.X);
        var bottom = points.Max(point => point.Y);
        if (!new[] { left, top, right, bottom }.All(double.IsFinite))
        {
            throw Invalid($"The {visual.GetType().Name} hit has non-finite root-relative bounds.");
        }
        return new VisualMapEntryDto(
            new NodeRef(snapshotId, nodes.Record(visual)),
            visual.GetType().Name,
            (visual as StyledElement)?.Name,
            new RectDto(left, top, right - left, bottom - top));
    }

    private static bool ContainsRootPoint(Visual root, double x, double y)
        => double.IsFinite(root.Bounds.Width)
            && double.IsFinite(root.Bounds.Height)
            && root.Bounds.Width >= 0
            && root.Bounds.Height >= 0
            && x >= 0
            && y >= 0
            && x <= root.Bounds.Width
            && y <= root.Bounds.Height;

    private const int TargetResolverMaximumCandidates = 8;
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
        => new(InspectorErrorCode.TooLarge, $"Avalonia hit-test parent walk exceeded {MaxNodes} nodes.");
}
