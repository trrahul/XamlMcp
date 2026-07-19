using Microsoft.Maui.Controls;
using XamlMcp.Protocol;

namespace XamlMcp.Maui.Styles;

/// <summary>Projects public MAUI visual-state declarations without claiming cascade attribution.</summary>
internal static class MauiVisualStateReader
{
    public static IReadOnlyList<StyleFrameDto> Read(VisualElement element, int maximumFrames = 128)
    {
        ArgumentNullException.ThrowIfNull(element);
        var frames = new List<StyleFrameDto>();
        foreach (var group in VisualStateManager.GetVisualStateGroups(element))
        {
            foreach (var state in group.States)
            {
                if (frames.Count == maximumFrames)
                {
                    return frames;
                }
                frames.Add(new StyleFrameDto(
                    "VisualState",
                    $"{group.Name}/{state.Name}",
                    ReferenceEquals(group.CurrentState, state),
                    "VisualState",
                    MauiStyleService.ReadSetters(state.Setters)));
            }
        }
        return frames;
    }
}
