using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AvaloniaAiInspector.Agent.Nodes;

/// <summary>Supplies the set of application top-levels a tree walk starts from (design §7).</summary>
public interface IRootsProvider
{
    /// <summary>All current roots. UI thread only.</summary>
    IReadOnlyList<TopLevel> GetRoots();
}

/// <summary>Classic-desktop provider: lifetime windows union open popup top-levels,
/// deduplicated (design §8.5). The windows source is injectable so the popup-union logic is
/// testable headless, where <see cref="Application.Current"/>'s lifetime is not classic desktop.</summary>
public sealed class DesktopRootsProvider : IRootsProvider
{
    private readonly PopupRegistry _popups;
    private readonly Func<IReadOnlyList<TopLevel>> _windowsSource;

    /// <summary>Creates the provider. <paramref name="windowsSource"/> defaults to the classic
    /// desktop lifetime's <c>Windows</c> (empty when the lifetime is not classic desktop).</summary>
    public DesktopRootsProvider(PopupRegistry popups, Func<IReadOnlyList<TopLevel>>? windowsSource = null)
    {
        _popups = popups;
        _windowsSource = windowsSource ?? DefaultWindowsSource;
    }

    /// <inheritdoc />
    public IReadOnlyList<TopLevel> GetRoots()
    {
        var windows = _windowsSource();
        var popupTopLevels = _popups.OpenPopupTopLevels();

        if (popupTopLevels.Count == 0)
        {
            return windows;
        }

        var roots = new List<TopLevel>(windows);
        foreach (var topLevel in popupTopLevels)
        {
            if (!roots.Contains(topLevel))
            {
                roots.Add(topLevel);
            }
        }

        return roots;
    }

    private static IReadOnlyList<TopLevel> DefaultWindowsSource()
    {
        var windows = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows;
        return windows ?? (IReadOnlyList<TopLevel>)Array.Empty<TopLevel>();
    }
}
