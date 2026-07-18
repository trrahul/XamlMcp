using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>The visual-parent chain of a single node, for callers holding a <see cref="NodeRef"/>.</summary>
public sealed partial class TreeService
{
    /// <summary>Walks the visual-parent chain up to the root TopLevel, nearest ancestor first; UI thread only.</summary>
    /// <exception cref="XamlMcp.Protocol.JsonRpc.InspectorRpcException">Stale snapshot or unresolvable node.</exception>
    public AncestorsResult GetAncestors(NodeRef nodeRef)
    {
        var node = nodes.Resolve(nodeRef);

        var ancestors = new List<TreeNodeDto>();

        for (var current = node as Visual; current is not null; )
        {
            // The TopLevel is the root the rest of the system uses (§8.1); on 12.x an internal
            // TopLevelHost wraps it (a Tier-S-only surface), so the walk must stop at the
            // TopLevel itself rather than past it, on both lines.
            if (current is TopLevel) break;

            var parent = current.GetVisualParent();
            if (parent is null) break;

            ancestors.Add(BuildFlatDto(parent));
            current = parent;
        }

        return new AncestorsResult(nodes.CurrentSnapshotId, ancestors);
    }
}
