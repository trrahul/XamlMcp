using Avalonia;
using Avalonia.LogicalTree;

namespace XamlMcp.Avalonia.Values;

/// <summary>Nearest-first resolution hosts: the node itself, its logical ancestors, then Application.Current.</summary>
internal static class LogicalHostChain
{
    public static IEnumerable<AvaloniaObject> Walk(AvaloniaObject node)
    {
        if (node is StyledElement styled)
        {
            yield return styled;

            foreach (var ancestor in ((ILogical)styled).GetLogicalAncestors())
            {
                if (ancestor is StyledElement ancestorStyled)
                {
                    yield return ancestorStyled;
                }
            }
        }

        if (Application.Current is { } application)
        {
            yield return application;
        }
    }
}
