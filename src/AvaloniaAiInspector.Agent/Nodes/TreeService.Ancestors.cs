using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AvaloniaAiInspector.Protocol;

namespace AvaloniaAiInspector.Agent.Nodes;

/// <summary>§7: the visual-parent chain of a single node, for callers that already have a
/// <see cref="NodeRef"/> and want its lineage rather than a fresh walk.</summary>
public sealed partial class TreeService
{
    /// <summary>
    /// Resolves <paramref name="nodeRef"/> and walks <c>Visual.GetVisualParent()</c> (Tier P,
    /// both Avalonia lines) up to and including the root <c>TopLevel</c>, nearest ancestor
    /// first. UI thread only.
    ///
    /// Deliberately does <em>not</em> call <see cref="NodeRegistry.BeginSnapshot"/>: per-node
    /// ids are stable across snapshots (the registry keys them off a
    /// <see cref="System.Runtime.CompilerServices.ConditionalWeakTable{TKey,TValue}"/>), so
    /// recording ancestors only adds entries to the *current* snapshot's resolution table -
    /// it never invalidates ids the caller already holds (M3 Task 5 plan). Accordingly,
    /// <see cref="AncestorsResult.SnapshotId"/> echoes <see cref="NodeRegistry.CurrentSnapshotId"/>
    /// rather than minting a new one.
    ///
    /// A node that is not a <see cref="Visual"/> (e.g. a <c>Brush</c>) has no visual parent
    /// chain to walk; this returns an empty ancestor list for it rather than throwing.
    /// </summary>
    /// <exception cref="AvaloniaAiInspector.Protocol.JsonRpc.InspectorRpcException">
    /// Staleness codes from <see cref="NodeRegistry.Resolve"/> if <paramref name="nodeRef"/>
    /// targets a snapshot/node that is no longer current.
    /// </exception>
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
