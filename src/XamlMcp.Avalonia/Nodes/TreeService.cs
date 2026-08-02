using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using XamlMcp.Agent.Hosting;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>Depth-first visual or logical tree walk from the app roots, or a scoped subtree.</summary>
public sealed partial class TreeService(
    NodeRegistry nodes, IRootsProvider roots, SearchCapabilities? searchCapabilities = null)
{
    private readonly SearchCapabilities _searchCapabilities = searchCapabilities ?? new();

    // Hard ceiling on MaxNodes: wide trees must degrade into paging via a scoped Root + repeated
    // calls, never into an unbounded payload.
    private const int MaxNodesCeiling = 10_000;

    /// <summary>Executes one tree walk. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">Invalid Scope, MaxNodes, Depth, or a stale Root.</exception>
    public TreeResult GetTree(TreeRequest request)
    {
        var isLogical = request.Scope switch
        {
            "visual" => false,
            "logical" => true,
            _ => throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"Unknown tree scope '{request.Scope}'."),
        };

        if (request.MaxNodes <= 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, "MaxNodes must be positive.");
        }

        if (request.Depth is < 0 or > TreeRequest.MaximumDepth)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"Depth must be between 0 and {TreeRequest.MaximumDepth}.");
        }

        if (request.Profile is not ("raw" or "semantic"))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"Unknown tree profile '{request.Profile}'.");
        }

        var maxNodes = Math.Min(request.MaxNodes, MaxNodesCeiling);

        // Root resolution happens before BeginSnapshot: a stale Root must fail against the
        // snapshot the caller actually has, not one BeginSnapshot is about to mint.
        var rootObjects = ResolveRoots(request.Target is null ? request.Root : Resolve(request.Target));

        var snapshotId = nodes.BeginSnapshot();
        var emitted = 0;
        var truncated = false;

        var depth = request.Depth ?? TreeRequest.MaximumDepth;
        var resultRoots = WalkSiblings(rootObjects, isLogical, depth, maxNodes, ref emitted, ref truncated)
            ?? (IReadOnlyList<TreeNodeDto>)Array.Empty<TreeNodeDto>();

        var result = new TreeResult(snapshotId, resultRoots, truncated, emitted);
        return request.Profile == "semantic" ? SemanticTreeCompactor.Compact(result) : result;
    }

    /// <summary>Walks an already-resolved root into a fresh retained snapshot.</summary>
    public TreeResult SnapshotSubtree(AvaloniaObject root, int maxNodes = 500)
    {
        var snapshotId = nodes.BeginSnapshot();
        var emitted = 0;
        var truncated = false;

        var resultRoots = WalkSiblings(
                new[] { root }, isLogical: false, depth: TreeRequest.MaximumDepth,
                Math.Min(maxNodes, MaxNodesCeiling), ref emitted, ref truncated)
            ?? (IReadOnlyList<TreeNodeDto>)Array.Empty<TreeNodeDto>();

        return new TreeResult(snapshotId, resultRoots, truncated, emitted);
    }

    private IReadOnlyList<AvaloniaObject> ResolveRoots(NodeRef? root)
        => root is { } nodeRef ? new[] { nodes.Resolve(nodeRef) } : roots.GetRoots();

    private List<TreeNodeDto>? WalkSiblings(
        IReadOnlyList<AvaloniaObject> siblings,
        bool isLogical,
        int? depth,
        int maxNodes,
        ref int emitted,
        ref bool truncated)
    {
        List<TreeNodeDto>? result = null;

        foreach (var sibling in siblings)
        {
            if (emitted >= maxNodes)
            {
                truncated = true;
                break;
            }

            result ??= new List<TreeNodeDto>(siblings.Count);
            result.Add(Walk(sibling, isLogical, depth, maxNodes, ref emitted, ref truncated));
        }

        return result;
    }

    private TreeNodeDto Walk(
        AvaloniaObject node, bool isLogical, int? depth, int maxNodes, ref int emitted, ref bool truncated)
    {
        var id = nodes.Record(node);
        emitted++;

        var childObjects = GetChildren(node, isLogical);

        IReadOnlyList<TreeNodeDto>? children = null;
        if (childObjects.Count > 0 && depth != 0)
        {
            var nextDepth = depth is { } d ? d - 1 : null as int?;
            children = WalkSiblings(childObjects, isLogical, nextDepth, maxNodes, ref emitted, ref truncated);
        }

        return new TreeNodeDto(id, TypeName(node), Name(node), childObjects.Count, KeyProps(node), children);
    }

    private static IReadOnlyList<AvaloniaObject> GetChildren(AvaloniaObject node, bool isLogical)
    {
        if (isLogical)
        {
            // ILogical.LogicalChildren is Tier P. Defensive: every ILogical in practice is a
            // StyledElement (AvaloniaObject); skip anything else rather than throw.
            if (node is not ILogical logical)
            {
                return Array.Empty<AvaloniaObject>();
            }

            List<AvaloniaObject>? children = null;
            foreach (var child in logical.LogicalChildren)
            {
                if (child is AvaloniaObject avaloniaChild)
                {
                    children ??= new List<AvaloniaObject>();
                    children.Add(avaloniaChild);
                }
            }

            return (IReadOnlyList<AvaloniaObject>?)children ?? Array.Empty<AvaloniaObject>();
        }

        if (node is not Visual visual)
        {
            return Array.Empty<AvaloniaObject>();
        }

        // Visual.GetVisualChildren is Tier P; it returns the live VisualChildren list, which
        // already implements IReadOnlyList - avoid copying it per visited node, but keep the
        // ToList fallback in case a future Avalonia changes the returned shape.
        var visualChildren = visual.GetVisualChildren();
        return visualChildren as IReadOnlyList<AvaloniaObject> ?? visualChildren.ToList();
    }

    private static string TypeName(AvaloniaObject node)
        => node.GetType().Name;

    private static string? Name(AvaloniaObject node)
        => (node as StyledElement)?.Name;

    private static IReadOnlyDictionary<string, string>? KeyProps(AvaloniaObject node)
    {
        Dictionary<string, string>? props = null;

        if (node is StyledElement automationElement
            && AutomationProperties.GetAutomationId(automationElement) is { Length: > 0 } automationId)
        {
            (props ??= new Dictionary<string, string>())["automationId"] = automationId;
        }

        if (node is Visual { IsVisible: false })
        {
            (props ??= new Dictionary<string, string>())["isVisible"] = "false";
        }

        if (node is StyledElement { Classes.Count: > 0 } styled)
        {
            (props ??= new Dictionary<string, string>())["classes"] = string.Join(" ", styled.Classes);
        }

        var text = NodeText.Extract(node);

        if (!string.IsNullOrEmpty(text))
        {
            // Display-truncated; search matches the untruncated string, not this.
            (props ??= new Dictionary<string, string>())["text"] = NodeText.Truncate(text)!;
        }

        return props;
    }
}
