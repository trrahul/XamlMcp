using System.Globalization;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using XamlMcp.Maui.Nodes;

namespace XamlMcp.Maui.Observation;

/// <summary>Structural identity and selected public MAUI state for one logical node.</summary>
internal sealed record MauiNodeFacts(
    string Path,
    string Type,
    string? Name,
    IReadOnlyDictionary<string, string?> Properties);

/// <summary>Bounded reference-keyed MAUI logical-tree fingerprint.</summary>
internal sealed class MauiTreeFingerprint
{
    public const int MaximumNodes = 10_000;

    private MauiTreeFingerprint(
        IReadOnlyDictionary<IVisualTreeElement, MauiNodeFacts> nodes,
        bool truncated)
    {
        Nodes = nodes;
        Truncated = truncated;
    }

    public IReadOnlyDictionary<IVisualTreeElement, MauiNodeFacts> Nodes { get; }
    public bool Truncated { get; }

    public static MauiTreeFingerprint Capture(IReadOnlyList<IVisualTreeElement> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var nodes = new Dictionary<IVisualTreeElement, MauiNodeFacts>(
            ReferenceEqualityComparer.Instance);
        var truncated = false;
        for (var index = 0; index < roots.Count; index++)
        {
            Walk(roots[index], "", index, nodes, ref truncated);
        }
        return new MauiTreeFingerprint(nodes, truncated);
    }

    private static void Walk(
        IVisualTreeElement node,
        string parentPath,
        int siblingIndex,
        Dictionary<IVisualTreeElement, MauiNodeFacts> nodes,
        ref bool truncated)
    {
        if (nodes.Count >= MaximumNodes)
        {
            truncated = true;
            return;
        }
        if (nodes.ContainsKey(node))
        {
            return;
        }
        var type = node.GetType().Name;
        var name = node is Element element && !string.IsNullOrEmpty(element.AutomationId)
            ? element.AutomationId
            : null;
        var path = parentPath + (name is null ? $"/{type}[{siblingIndex}]" : $"/{type}#{name}");
        nodes[node] = new MauiNodeFacts(path, type, name, Properties(node));
        var children = node.GetVisualChildren();
        for (var index = 0; index < children.Count; index++)
        {
            Walk(children[index], path, index, nodes, ref truncated);
        }
    }

    private static IReadOnlyDictionary<string, string?> Properties(IVisualTreeElement node)
    {
        var properties = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (node is VisualElement visual)
        {
            properties["isVisible"] = Bool(visual.IsVisible);
            properties["isEnabled"] = Bool(visual.IsEnabled);
            var bounds = visual.Bounds;
            properties["bounds"] = string.Create(
                CultureInfo.InvariantCulture,
                $"{bounds.X},{bounds.Y},{bounds.Width},{bounds.Height}");
        }
        var text = MauiNodeText.Extract(node);
        if (text is not null)
        {
            properties["text"] = text;
        }
        switch (node)
        {
            case CheckBox checkBox:
                properties["isChecked"] = Bool(checkBox.IsChecked);
                break;
            case Switch toggle:
                properties["isToggled"] = Bool(toggle.IsToggled);
                break;
            case Slider slider:
                properties["value"] = slider.Value.ToString(CultureInfo.InvariantCulture);
                break;
            case Stepper stepper:
                properties["value"] = stepper.Value.ToString(CultureInfo.InvariantCulture);
                break;
            case ProgressBar progress:
                properties["progress"] = progress.Progress.ToString(CultureInfo.InvariantCulture);
                break;
        }
        return properties;
    }

    private static string Bool(bool value) => value ? "true" : "false";
}
