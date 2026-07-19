using Microsoft.Maui.Controls;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Values;
using XamlMcp.Protocol;

namespace XamlMcp.Maui.Styles;

/// <summary>Bounded reconstruction of public MAUI style and visual-state declarations.</summary>
public sealed class MauiStyleService(MauiNodeRegistry nodes)
{
    /// <summary>Maximum frames returned from all public style sources.</summary>
    public const int MaximumFrames = 128;

    /// <summary>Maximum setters projected from one frame.</summary>
    public const int MaximumSettersPerFrame = 128;

    /// <summary>Maximum encoded text retained for one setter value.</summary>
    public const int MaximumSetterTextLength = 256;

    private const int MaximumBasedOnDepth = 32;

    /// <summary>Stable explanation attached to every MAUI style result.</summary>
    public const string DegradationReason =
        "MAUI exposes declared Style, StyleClass, and visual-state setters, not a complete resolved cascade or value-source attribution.";

    /// <summary>Returns bounded public declarations without claiming a resolved cascade.</summary>
    public StylesResult GetStyles(NodeRef nodeRef)
    {
        var node = nodes.Resolve(nodeRef);
        var frames = node is StyleableElement styleable
            ? ReadStyleFrames(styleable.Style, styleable.StyleClass ?? []).ToList()
            : [];
        if (node is VisualElement visual && frames.Count < MaximumFrames)
        {
            frames.AddRange(MauiVisualStateReader.Read(visual, MaximumFrames - frames.Count));
        }
        return new StylesResult(frames, Degraded: true, DegradationReason);
    }

    internal static IReadOnlyList<StyleFrameDto> ReadStyleFrames(
        Style? style,
        IEnumerable<string> styleClasses)
    {
        var frames = new List<StyleFrameDto>();
        var visited = new HashSet<Style>(ReferenceEqualityComparer.Instance);
        var depth = 0;
        for (var current = style;
             current is not null
             && depth++ < MaximumBasedOnDepth
             && frames.Count < MaximumFrames
             && visited.Add(current);
             current = current.BasedOn)
        {
            frames.Add(new StyleFrameDto(
                "Style",
                string.IsNullOrEmpty(current.Class) ? null : $".{current.Class}",
                IsActive: true,
                "Style",
                ReadSetters(current.Setters)));
        }

        foreach (var styleClass in styleClasses)
        {
            if (frames.Count == MaximumFrames)
            {
                break;
            }
            frames.Add(new StyleFrameDto(
                "StyleClass",
                $".{styleClass}",
                IsActive: true,
                "Unknown",
                []));
        }
        return frames;
    }

    internal static IReadOnlyList<StyleSetterDto> ReadSetters(IEnumerable<Setter> setters)
        => setters.Take(MaximumSettersPerFrame).Select(setter =>
        {
            var value = MauiValueCodec.Encode(setter.Value);
            var text = value.Text ?? value.Summary;
            if (text?.Length > MaximumSetterTextLength)
            {
                text = text[..MaximumSetterTextLength];
            }
            var property = setter.Property?.PropertyName ?? "?";
            if (!string.IsNullOrEmpty(setter.TargetName))
            {
                property = $"{setter.TargetName}.{property}";
            }
            return new StyleSetterDto(property, text);
        }).ToArray();
}
