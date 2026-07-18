using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>Supplies the set of application top-levels a tree walk starts from.</summary>
public interface IRootsProvider
{
    /// <summary>All current roots. UI thread only.</summary>
    IReadOnlyList<TopLevel> GetRoots();
}

/// <summary>Classic-desktop provider: lifetime windows unioned with open popup top-levels, deduplicated.</summary>
public sealed class DesktopRootsProvider : IRootsProvider
{
    private readonly PopupRegistry _popups;
    private readonly Func<IReadOnlyList<TopLevel>> _windowsSource;

    /// <summary>Creates the provider; windowsSource defaults to the classic desktop lifetime's Windows.</summary>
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
