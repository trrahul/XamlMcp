using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using HostingFingerprint = XamlMcp.Agent.Hosting.TreeFingerprint;

namespace XamlMcp.Avalonia.Observation;

/// <summary>A bounded visual-tree walk over the app's top-levels, keyed by reference. UI thread only.</summary>
public sealed class TreeFingerprint
{
    /// <summary>Hard ceiling on captured nodes per fingerprint.</summary>
    public const int MaxNodes = HostingFingerprint.MaxNodes;

    private TreeFingerprint(IReadOnlyDictionary<Visual, DigestNodeFacts> nodes, bool truncated)
    {
        Nodes = nodes;
        Truncated = truncated;
    }

    /// <summary>Every captured node's facts, keyed by reference.</summary>
    public IReadOnlyDictionary<Visual, DigestNodeFacts> Nodes { get; }

    /// <summary>True when the walk hit MaxNodes; added/removed reporting may then be incomplete.</summary>
    public bool Truncated { get; }

    /// <summary>Walks the visual tree of every root, depth-first, up to <see cref="MaxNodes"/>.</summary>
    public static TreeFingerprint Capture(IReadOnlyList<TopLevel> roots)
    {
        var (facts, truncated) = HostingFingerprint.Capture<Visual, DigestNodeFacts>(
            roots,
            Name,
            Children,
            static (node, path, type, name) => new DigestNodeFacts(path, type, name, Properties(node)));
        return new TreeFingerprint(facts, truncated);
    }

    private static string? Name(Visual node) => (node as StyledElement)?.Name;

    private static IReadOnlyList<Visual> Children(Visual node) => node.GetVisualChildren().ToArray();

    // The digest's canonical key set (finding 1): the fixed Avalonia facts become a property
    // dictionary with the same keys so they diff through the shared ChangeDigestBuilder. Values
    // are captured untruncated - the text diff must see tail-only changes past the display cap.
    private static IReadOnlyDictionary<string, string?> Properties(Visual node)
    {
        var properties = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["isVisible"] = Bool(node.IsVisible),
            ["isEnabled"] = Bool((node as InputElement)?.IsEnabled ?? true),
            ["bounds"] = node.Bounds.ToString(),
            ["classes"] = node is StyledElement styled ? string.Join(" ", styled.Classes) : "",
        };
        var text = NodeText.Extract(node);
        if (text is not null)
        {
            properties["text"] = text;
        }
        return properties;
    }

    private static string Bool(bool value) => value ? "true" : "false";
}
