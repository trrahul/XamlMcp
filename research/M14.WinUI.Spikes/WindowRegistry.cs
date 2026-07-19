using Microsoft.UI.Xaml;

namespace M14.WinUI.Spikes;

internal sealed class WindowRegistry
{
    private readonly Dictionary<Window, FrameworkElement> _roots = [];

    public IReadOnlyList<FrameworkElement> Roots => [.. _roots.Values];

    public void Register(Window window)
    {
        if (window.Content is not FrameworkElement root)
        {
            throw new InvalidOperationException("A registered WinUI window must have framework-element content.");
        }

        if (_roots.TryAdd(window, root))
        {
            window.Closed += OnWindowClosed;
        }
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        var window = (Window)sender;
        window.Closed -= OnWindowClosed;
        _roots.Remove(window);
    }
}
