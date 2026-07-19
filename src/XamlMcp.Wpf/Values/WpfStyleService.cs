using System.Windows;
using XamlMcp.Protocol;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf.Values;

/// <summary>Best-effort public WPF style declaration projection.</summary>
public sealed class WpfStyleService(WpfNodeRegistry nodes)
{
    /// <summary>Stable explanation attached to every degraded WPF style result.</summary>
    public const string DegradationReason =
        "WPF exposes declared styles and value-source categories, not a complete applied cascade.";

    /// <summary>Returns explicit/implicit style declarations without claiming a resolved cascade.</summary>
    public StylesResult GetStyles(NodeRef nodeRef)
    {
        var node = nodes.Resolve(nodeRef);
        var style = node switch
        {
            FrameworkElement element => element.Style,
            FrameworkContentElement content => content.Style,
            _ => null,
        };
        var frames = new List<StyleFrameDto>();
        var visited = new HashSet<Style>(ReferenceEqualityComparer.Instance);
        for (var current = style; current is not null && visited.Add(current); current = current.BasedOn)
        {
            frames.Add(new StyleFrameDto(
                "Style",
                Selector: null,
                IsActive: true,
                "Style",
                Setters(current.Setters)));
            foreach (var trigger in current.Triggers)
            {
                var setters = trigger switch
                {
                    Trigger simple => simple.Setters,
                    MultiTrigger multi => multi.Setters,
                    DataTrigger data => data.Setters,
                    MultiDataTrigger multiData => multiData.Setters,
                    _ => null,
                };
                if (setters is not null)
                {
                    frames.Add(new StyleFrameDto(
                        trigger.GetType().Name,
                        Selector: null,
                        IsActive: false,
                        "StyleTrigger",
                        Setters(setters)));
                }
            }
        }
        return new StylesResult(frames, Degraded: true, DegradationReason);
    }

    private static IReadOnlyList<StyleSetterDto> Setters(IEnumerable<SetterBase> setters)
        => setters
            .OfType<Setter>()
            .Select(setter =>
            {
                var value = WpfValueCodec.Encode(setter.Value);
                return new StyleSetterDto(
                    setter.Property?.Name ?? "?",
                    value.Text ?? value.Summary);
            })
            .ToArray();
}
