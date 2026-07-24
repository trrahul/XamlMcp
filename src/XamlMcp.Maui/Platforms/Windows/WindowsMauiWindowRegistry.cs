using Microsoft.UI.Xaml;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Window = Microsoft.UI.Xaml.Window;

namespace XamlMcp.Maui.Platforms.Windows;

/// <summary>Tracks current MAUI WinUI windows without extending protocol node identity.</summary>
internal sealed class WindowsMauiWindowRegistry(MauiPlatformJournal journal)
{
    private readonly object _gate = new();
    private readonly List<Entry> _windows = [];
    private long _nextId;

    public void Register(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        lock (_gate)
        {
            Prune();
            if (_windows.Any(entry => entry.Window.TryGetTarget(out var current)
                && ReferenceEquals(current, window)))
            {
                return;
            }
            var id = ++_nextId;
            _windows.Add(new Entry(id, new WeakReference<Window>(window)));
            journal.Record("window-created", Path(id));
        }
    }

    public void Activated(Window window)
    {
        Register(window);
        if (TryId(window, out var id)) { journal.Record("window-activated", Path(id)); }
    }

    public void VisibilityChanged(Window window, bool visible)
    {
        Register(window);
        if (TryId(window, out var id))
        {
            journal.Record(visible ? "window-shown" : "window-hidden", Path(id));
        }
    }

    public void Unregister(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        lock (_gate)
        {
            var match = _windows.FirstOrDefault(entry => entry.Window.TryGetTarget(out var current)
                && ReferenceEquals(current, window));
            if (match is null) { return; }
            _windows.Remove(match);
            journal.Record("window-closed", Path(match.Id));
        }
    }

    public Window PrimaryWindow()
    {
        lock (_gate)
        {
            Prune();
            foreach (var entry in _windows)
            {
                if (entry.Window.TryGetTarget(out var window) && window.Content is FrameworkElement)
                {
                    return window;
                }
            }
        }
        throw Invalid("no attached MAUI Windows root is available");
    }

    public Window FindOwner(FrameworkElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var xamlRoot = element.XamlRoot ?? throw Invalid("the MAUI platform view is detached");
        lock (_gate)
        {
            Prune();
            foreach (var entry in _windows)
            {
                if (entry.Window.TryGetTarget(out var window)
                    && window.Content is FrameworkElement root
                    && ReferenceEquals(root.XamlRoot, xamlRoot))
                {
                    return window;
                }
            }
        }
        throw Invalid("the MAUI platform view has no registered owning window");
    }

    public bool IsCurrent(Window window, FrameworkElement element)
    {
        if (element.XamlRoot is null || window.Content is not FrameworkElement root
            || !ReferenceEquals(element.XamlRoot, root.XamlRoot))
        {
            return false;
        }
        lock (_gate)
        {
            Prune();
            return _windows.Any(entry => entry.Window.TryGetTarget(out var current)
                && ReferenceEquals(current, window));
        }
    }

    public bool IsRegisteredInputWindow(nint hwnd)
    {
        if (hwnd == 0)
        {
            return false;
        }

        lock (_gate)
        {
            Prune();
            foreach (var entry in _windows)
            {
                if (entry.Window.TryGetTarget(out var window)
                    && RequireHwnd(window, "the registered MAUI Windows window") == hwnd)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool TryId(Window window, out long id)
    {
        lock (_gate)
        {
            Prune();
            var match = _windows.FirstOrDefault(entry => entry.Window.TryGetTarget(out var current)
                && ReferenceEquals(current, window));
            id = match?.Id ?? 0;
            return match is not null;
        }
    }

    private void Prune()
        => _windows.RemoveAll(entry => !entry.Window.TryGetTarget(out _));

    internal static nint RequireHwnd(Window window, string subject)
    {
        nint hwnd;
        try
        {
            hwnd = Microsoft.Maui.Platform.WindowExtensions.GetWindowHandle(window);
        }
        catch (Exception exception)
        {
            throw Invalid($"{subject} has no HWND ({exception.GetType().Name})");
        }
        if (hwnd == 0)
        {
            throw Invalid($"{subject} has no HWND");
        }

        return hwnd;
    }

    private static string Path(long id) => $"/windows/{id}";
    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.UnsupportedCapability, message);

    private sealed record Entry(long Id, WeakReference<Window> Window);
}
