using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;

namespace XamlMcp.Avalonia.Values;

internal static class HostSurfaces
{
    // Only StyledElement and Application host Resources/Styles/ActualThemeVariant - neither
    // IResourceHost nor IResourceNode declares these members; it's concrete surface on each type individually.
    public static IResourceDictionary? ResourcesOf(object host)
        => host switch
        {
            StyledElement styled => styled.Resources,
            Application application => application.Resources,
            _ => null,
        };

    public static Styles? StylesOf(object host)
        => host switch
        {
            StyledElement styled => styled.Styles,
            Application application => application.Styles,
            _ => null,
        };

    public static ThemeVariant? ThemeVariantOf(object host)
        => host switch
        {
            StyledElement styled => styled.ActualThemeVariant,
            Application application => application.ActualThemeVariant,
            _ => null,
        };
}
