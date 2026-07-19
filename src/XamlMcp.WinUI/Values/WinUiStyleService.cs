using Microsoft.UI.Xaml;
using XamlMcp.Protocol;
using XamlMcp.WinUI.Nodes;

namespace XamlMcp.WinUI.Values;

/// <summary>Best-effort public WinUI style declaration projection.</summary>
public sealed class WinUiStyleService(WinUiNodeRegistry nodes)
{
    /// <summary>Stable explanation attached to every WinUI style result.</summary>
    public const string DegradationReason =
        "WinUI exposes declared Style setters, not a complete resolved value cascade or active-state attribution.";

    /// <summary>Returns declared Style and BasedOn setters without claiming a resolved cascade.</summary>
    public StylesResult GetStyles(NodeRef nodeRef)
    {
        var element = nodes.Resolve(nodeRef) as FrameworkElement;
        var style = element?.Style;
        var frames = new List<StyleFrameDto>();
        var visited = new HashSet<Style>(ReferenceEqualityComparer.Instance);
        for (var current = style; current is not null && visited.Add(current); current = current.BasedOn)
        {
            frames.Add(new StyleFrameDto(
                "Style",
                Selector: null,
                IsActive: true,
                "Style",
                current.Setters.OfType<Setter>().Select(setter =>
                {
                    var value = WinUiValueCodec.Encode(setter.Value);
                    return new StyleSetterDto(
                        element is null ? "?" : WinUiPropertyCatalog.Collect(element)
                            .FirstOrDefault(entry => ReferenceEquals(entry.Property, setter.Property))?.Name ?? "?",
                        value.Text ?? value.Summary);
                }).ToArray()));
        }
        return new StylesResult(frames, Degraded: true, DegradationReason);
    }
}
