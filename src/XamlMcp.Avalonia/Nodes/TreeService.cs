using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>§7/§8.1: depth-first visual or logical tree walk from the app roots (or a scoped
/// subtree), recording every emitted node into <see cref="NodeRegistry"/>.</summary>
public sealed partial class TreeService(
    NodeRegistry nodes, IRootsProvider roots, SearchCapabilities? searchCapabilities = null)
{
    private readonly SearchCapabilities _searchCapabilities = searchCapabilities ?? new();

    // Hard ceiling on MaxNodes (design §4 bounded responses): wide trees must degrade into
    // paging via a scoped Root + repeated calls, never into an unbounded payload.
    private const int MaxNodesCeiling = 10_000;

    // Cap on the displayed length of the "text" KeyProps value; ExtractText itself stays
    // unbounded so search's substring matching still sees the full string.
    private const int MaxTextLength = 256;

    /// <summary>Executes one tree walk. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">
    /// <see cref="InspectorErrorCode.InvalidQuery"/> if <c>request.Scope</c> is neither "visual"
    /// nor "logical", <c>request.MaxNodes</c> is not positive, or <c>request.Depth</c> is
    /// negative; staleness codes from <see cref="NodeRegistry.Resolve"/> if <c>request.Root</c>
    /// targets a snapshot/node that is no longer current.
    /// </exception>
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

        if (request.Depth is < 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, "Depth must not be negative.");
        }

        var maxNodes = Math.Min(request.MaxNodes, MaxNodesCeiling);

        // Root resolution happens before BeginSnapshot: a stale Root must fail against the
        // snapshot the caller actually has, not one BeginSnapshot is about to mint.
        var rootObjects = ResolveRoots(request.Root);

        var snapshotId = nodes.BeginSnapshot();
        var emitted = 0;
        var truncated = false;

        var resultRoots = WalkSiblings(rootObjects, isLogical, request.Depth, maxNodes, ref emitted, ref truncated)
            ?? (IReadOnlyList<TreeNodeDto>)Array.Empty<TreeNodeDto>();

        return new TreeResult(snapshotId, resultRoots, truncated, emitted);
    }

    /// <summary>§8.5 scoped snapshot: a fresh snapshot (NEW snapshotId, invalidating all prior
    /// refs per §6) walked from an already-resolved <paramref name="root"/> object — the
    /// observation engine resolves the scope BEFORE the mutation, so no ref survives to here.</summary>
    public TreeResult SnapshotSubtree(AvaloniaObject root, int maxNodes = 500)
    {
        var snapshotId = nodes.BeginSnapshot();
        var emitted = 0;
        var truncated = false;

        var resultRoots = WalkSiblings(
                new[] { root }, isLogical: false, depth: null,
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

        // Visual.GetVisualChildren is Tier P.
        return node is Visual visual ? visual.GetVisualChildren().ToList() : Array.Empty<AvaloniaObject>();
    }

    private static string TypeName(AvaloniaObject node)
        => node.GetType().Name;

    private static string? Name(AvaloniaObject node)
        => (node as StyledElement)?.Name;

    private static IReadOnlyDictionary<string, string>? KeyProps(AvaloniaObject node)
    {
        Dictionary<string, string>? props = null;

        if (node is Visual { IsVisible: false })
        {
            (props ??= new Dictionary<string, string>())["isVisible"] = "false";
        }

        if (node is StyledElement { Classes.Count: > 0 } styled)
        {
            (props ??= new Dictionary<string, string>())["classes"] = string.Join(" ", styled.Classes);
        }

        var text = ExtractText(node);

        if (!string.IsNullOrEmpty(text))
        {
            (props ??= new Dictionary<string, string>())["text"] = TruncateText(text);
        }

        return props;
    }

    /// <summary>Bounds the displayed "text" KeyProps value; full-text search matching happens
    /// against the untruncated <see cref="ExtractText"/> result, never against this.</summary>
    private static string TruncateText(string text)
        => text.Length <= MaxTextLength ? text : string.Concat(text.AsSpan(0, MaxTextLength), "…");

    /// <summary>The text-ish content of a node, for the "text" key prop and search's
    /// <see cref="SearchRequest.Text"/> matching alike.</summary>
    private static string? ExtractText(AvaloniaObject node)
        => node switch
        {
            TextBlock textBlock => textBlock.Text,
            TextBox textBox => textBox.Text,
            ContentControl { Content: string content } => content,
            _ => null,
        };
}
