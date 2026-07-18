using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace XamlMcp.Avalonia.Observation;

/// <summary>The effect-relevant facts captured per node by a §8.5 fingerprint: identity is
/// structural (path + type + name); the remaining fields are the fixed property set whose
/// transitions the change digest reports.</summary>
public sealed record NodeFacts(string Path, string Type, string? Name,
    bool IsVisible, bool IsEnabled, string Bounds, string Classes, string? Text);

/// <summary>One §8.5 fingerprint: a bounded visual-tree walk over the app's top-levels,
/// keyed by object reference so the diff can tell "same node changed" from
/// "node replaced". Captured on the UI thread.</summary>
public sealed class TreeFingerprint
{
    /// <summary>Hard ceiling on captured nodes per fingerprint (§4 bounded-work rule).</summary>
    public const int MaxNodes = 10_000;

    private const int MaxTextLength = 256;

    private TreeFingerprint(IReadOnlyDictionary<AvaloniaObject, NodeFacts> nodes, bool truncated)
    {
        Nodes = nodes;
        Truncated = truncated;
    }

    /// <summary>Every captured node's facts, keyed by reference.</summary>
    public IReadOnlyDictionary<AvaloniaObject, NodeFacts> Nodes { get; }

    /// <summary>True when the walk hit <see cref="MaxNodes"/> - the capture is incomplete, so
    /// a diff against it cannot promise complete added/removed reporting (the digest carries
    /// this flag; §8.5 bounded-work rule).</summary>
    public bool Truncated { get; }

    /// <summary>Walks the visual tree of every root, depth-first, up to <see cref="MaxNodes"/>.</summary>
    public static TreeFingerprint Capture(IReadOnlyList<TopLevel> roots)
    {
        var nodes = new Dictionary<AvaloniaObject, NodeFacts>(ReferenceEqualityComparer.Instance);
        var truncated = false;
        foreach (var root in roots)
        {
            Walk(root, parentPath: "", siblingIndex: 0, nodes, ref truncated);
        }

        return new TreeFingerprint(nodes, truncated);
    }

    private static void Walk(
        Visual node, string parentPath, int siblingIndex,
        Dictionary<AvaloniaObject, NodeFacts> nodes, ref bool truncated)
    {
        if (nodes.Count >= MaxNodes)
        {
            truncated = true;
            return;
        }

        if (nodes.ContainsKey(node))
        {
            return;
        }

        var name = (node as StyledElement)?.Name;
        var segment = name is { Length: > 0 }
            ? $"/{node.GetType().Name}#{name}"
            : $"/{node.GetType().Name}[{siblingIndex}]";
        var path = parentPath + segment;

        nodes[node] = new NodeFacts(
            path,
            node.GetType().Name,
            name,
            node.IsVisible,
            (node as InputElement)?.IsEnabled ?? true,
            node.Bounds.ToString(),
            node is StyledElement styled ? string.Join(" ", styled.Classes) : "",
            ExtractText(node));

        var index = 0;
        foreach (var child in node.GetVisualChildren())
        {
            Walk(child, path, index++, nodes, ref truncated);
        }
    }

    /// <summary>The same text-ish extraction rule as the tree walk (design §8.5's "text-ish
    /// content"), truncated at the tree walk's display cap.</summary>
    private static string? ExtractText(AvaloniaObject node)
    {
        var text = node switch
        {
            TextBlock textBlock => textBlock.Text,
            TextBox textBox => textBox.Text,
            ContentControl { Content: string content } => content,
            _ => null,
        };
        return text is { Length: > MaxTextLength }
            ? string.Concat(text.AsSpan(0, MaxTextLength), "…")
            : text;
    }
}
