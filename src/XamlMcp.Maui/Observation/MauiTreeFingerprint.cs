using System.Globalization;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using XamlMcp.Agent.Hosting;
using XamlMcp.Maui.Nodes;
using XamlMcp.Protocol;

namespace XamlMcp.Maui.Observation;

/// <summary>Bounded reference-keyed MAUI logical-tree fingerprint.</summary>
internal sealed class MauiTreeFingerprint
{
    public const int MaxNodes = TreeFingerprint.MaxNodes;

    private MauiTreeFingerprint(
        IReadOnlyDictionary<IVisualTreeElement, DigestNodeFacts> nodes,
        bool truncated)
    {
        Nodes = nodes;
        Truncated = truncated;
    }

    public IReadOnlyDictionary<IVisualTreeElement, DigestNodeFacts> Nodes { get; }
    public bool Truncated { get; }

    public static MauiTreeFingerprint Capture(IReadOnlyList<IVisualTreeElement> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var (facts, truncated) = TreeFingerprint.Capture(
            roots,
            Name,
            Children,
            static (node, path, type, name) => new DigestNodeFacts(path, type, name, Properties(node)));
        return new MauiTreeFingerprint(facts, truncated);
    }

    private static string? Name(IVisualTreeElement node)
        => node is Element element && !string.IsNullOrEmpty(element.AutomationId)
            ? element.AutomationId
            : null;

    private static IReadOnlyList<IVisualTreeElement> Children(IVisualTreeElement node)
        => node.GetVisualChildren();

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
