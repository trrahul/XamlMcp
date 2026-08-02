using XamlMcp.Protocol;

namespace XamlMcp.Agent.Hosting;

/// <summary>Creates an explicit compact tree projection while retaining raw node references.</summary>
public static class SemanticTreeCompactor
{
    /// <summary>Elides unnamed, keyless intermediates and reparents retained descendants.</summary>
    public static TreeResult Compact(TreeResult raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var roots = new List<TreeNodeDto>(raw.Roots.Count);
        var omitted = 0;
        foreach (var root in raw.Roots)
        {
            var projected = Project(root, retain: true);
            roots.AddRange(projected.Nodes);
            omitted += projected.Omitted;
        }
        return raw with
        {
            Roots = roots,
            TotalNodes = Count(roots),
            Profile = "semantic",
            OmittedNodes = omitted,
        };
    }

    private static Projection Project(TreeNodeDto node, bool retain)
    {
        var children = new List<TreeNodeDto>();
        var omitted = 0;
        foreach (var child in node.Children ?? [])
        {
            var projected = Project(child, HasSemanticIdentity(child));
            children.AddRange(projected.Nodes);
            omitted += projected.Omitted;
        }

        if (!retain)
        {
            return new Projection(children, omitted + 1);
        }
        return new Projection(
            [node with
            {
                Children = children.Count == 0 ? null : children,
                OmittedDescendants = omitted,
            }],
            omitted);
    }

    private static bool HasSemanticIdentity(TreeNodeDto node)
        => !string.IsNullOrEmpty(node.Name) || node.KeyProps is { Count: > 0 };

    private static int Count(IEnumerable<TreeNodeDto> nodes)
        => nodes.Sum(node => 1 + Count(node.Children ?? []));

    private sealed record Projection(IReadOnlyList<TreeNodeDto> Nodes, int Omitted);
}
