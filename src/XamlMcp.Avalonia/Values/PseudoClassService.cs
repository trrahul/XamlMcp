using Avalonia;
using Avalonia.Controls;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Values;

/// <summary>Pseudo-class toggling for one node via the public, guard-free IPseudoClasses route.</summary>
public sealed class PseudoClassService(NodeRegistry nodes)
{
    /// <summary>Executes one pseudoClass toggle. UI thread only; not sticky against later input.</summary>
    /// <exception cref="InspectorRpcException">Stale Ref, non-StyledElement node, or empty Name.</exception>
    public PseudoClassResult Set(PseudoClassRequest request)
    {
        var node = nodes.Resolve(request.Ref);

        if (node is not StyledElement element)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"node {node.GetType().Name} is not a StyledElement");
        }

        if (string.IsNullOrEmpty(request.Name))
        {
            throw new InspectorRpcException(InspectorErrorCode.InvalidQuery, "pseudo-class name must not be empty");
        }

        var name = request.Name[0] == ':' ? request.Name : $":{request.Name}";

        // Not PseudoClassesExtensions.Set: its holder class is "PseudolassesExtensions" (typo) on 11.x
        // but "PseudoClassesExtensions" on 12.x, so a compile-time-bound call would throw on the other line.
        var pseudoClasses = (IPseudoClasses)element.Classes;
        if (request.On)
        {
            pseudoClasses.Add(name);
        }
        else
        {
            pseudoClasses.Remove(name);
        }

        return new PseudoClassResult(element.Classes.ToList());
    }
}
