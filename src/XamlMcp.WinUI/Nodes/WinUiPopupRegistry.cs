using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using XamlMcp.WinUI.Windows;

namespace XamlMcp.WinUI.Nodes;

/// <summary>Builds the current visual-root forest from registered Windows and open popups.</summary>
public sealed class WinUiPopupRegistry
{
    private readonly WinUiWindowRegistry _windows;

    /// <summary>Creates popup discovery over the explicit Window registry.</summary>
    public WinUiPopupRegistry(WinUiWindowRegistry windows)
    {
        _windows = windows ?? throw new ArgumentNullException(nameof(windows));
    }

    /// <summary>Returns deduplicated Window content and open popup child roots.</summary>
    public IReadOnlyList<FrameworkElement> GetRoots()
    {
        var roots = new List<FrameworkElement>();
        var seen = new HashSet<FrameworkElement>(ReferenceEqualityComparer.Instance);
        foreach (var windowRoot in _windows.Roots)
        {
            if (seen.Add(windowRoot))
            {
                roots.Add(windowRoot);
            }

            var xamlRoot = windowRoot.XamlRoot;
            if (xamlRoot is null)
            {
                continue;
            }
            foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot))
            {
                if (popup.Child is FrameworkElement child && child.XamlRoot is not null && seen.Add(child))
                {
                    roots.Add(child);
                }
            }
        }
        return roots;
    }
}
