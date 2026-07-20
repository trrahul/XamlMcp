using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.WinUI.Windows;

/// <summary>Tracks explicitly registered WinUI Windows and their live XamlRoot content.</summary>
public sealed class WinUiWindowRegistry
{
    private readonly DispatcherQueue _queue;
    private readonly Dictionary<Window, Entry> _entries =
        new(ReferenceEqualityComparer.Instance);
    private long _activationSequence;

    /// <summary>Creates a registry owned by one application DispatcherQueue.</summary>
    public WinUiWindowRegistry(DispatcherQueue queue)
    {
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
    }

    /// <summary>Raised when registrations, roots, activation order, or close state changes.</summary>
    public event EventHandler? Changed;

    /// <summary>Number of live explicitly registered Windows.</summary>
    public int Count => _entries.Count;

    /// <summary>Live registered Windows in registration order.</summary>
    public IReadOnlyList<Window> Windows => _entries.Keys.ToArray();

    /// <summary>Live FrameworkElement roots whose XamlRoot is currently available.</summary>
    public IReadOnlyList<FrameworkElement> Roots => _entries.Keys
        .Select(window => window.Content as FrameworkElement)
        .Where(root => root?.XamlRoot is not null)
        .Cast<FrameworkElement>()
        .ToArray();

    /// <summary>The most recently activated live Window, falling back to registration order.</summary>
    public Window? PrimaryWindow => _entries.Count == 0
        ? null
        : _entries.MaxBy(pair => pair.Value.ActivationSequence).Key;

    /// <summary>Registers one Window; repeated registrations share one underlying subscription.</summary>
    public IDisposable Register(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        VerifyAccess();
        if (!ReferenceEquals(window.DispatcherQueue, _queue))
        {
            throw new InvalidOperationException(
                "All registered WinUI Windows must use the session's owning DispatcherQueue.");
        }

        if (_entries.TryGetValue(window, out var existing))
        {
            existing.ReferenceCount++;
            return new Registration(this, window);
        }

        var entry = new Entry
        {
            ReferenceCount = 1,
            ActivationSequence = ++_activationSequence,
        };
        _entries.Add(window, entry);
        window.Activated += OnWindowActivated;
        window.Closed += OnWindowClosed;
        BindRoot(window, entry);
        Changed?.Invoke(this, EventArgs.Empty);
        return new Registration(this, window);
    }

    /// <summary>Resolves the registered top-level owner for an input target or the primary root.</summary>
    internal WinUiInputOwner ResolveInputOwner(FrameworkElement? element)
    {
        VerifyAccess();
        if (element is not null && element.XamlRoot is null)
        {
            throw Invalid("the WinUI target is detached from a live XamlRoot");
        }

        var window = element is null
            ? PrimaryWindow ?? throw Invalid("no registered WinUI input window is available")
            : _entries.Keys.FirstOrDefault(candidate =>
                candidate.Content is FrameworkElement root
                && root.XamlRoot is not null
                && ReferenceEquals(root.XamlRoot, element.XamlRoot))
              ?? throw Invalid("the WinUI target has no registered owning window");
        var owningRoot = window.Content as FrameworkElement
            ?? throw Invalid("the owning WinUI window has no root");
        if (owningRoot.XamlRoot is null)
        {
            throw Invalid("the owning WinUI window has no live XamlRoot");
        }

        var hwnd = GetInputWindowHandle(window);

        return new WinUiInputOwner(window, hwnd, owningRoot);
    }

    /// <summary>Reports whether an HWND belongs to a currently registered top-level Window.</summary>
    internal bool IsRegisteredInputWindow(nint hwnd)
    {
        VerifyAccess();
        if (hwnd == 0)
        {
            return false;
        }

        foreach (var window in _entries.Keys)
        {
            if (GetInputWindowHandle(window) == hwnd)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Removes every registration and subscription on the owning queue.</summary>
    public void Clear()
    {
        VerifyAccess();
        foreach (var window in _entries.Keys.ToArray())
        {
            Remove(window);
        }
    }

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (sender is Window window)
        {
            RecordActivation(window, args.WindowActivationState);
        }
    }

    internal void RecordActivation(Window window, WindowActivationState state)
    {
        if (!_entries.TryGetValue(window, out var entry))
        {
            return;
        }

        if (state is WindowActivationState.CodeActivated or WindowActivationState.PointerActivated)
        {
            entry.ActivationSequence = ++_activationSequence;
        }
        BindRoot(window, entry);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        _ = args;
        if (sender is Window window)
        {
            Remove(window);
        }
    }

    private void Release(Window window)
    {
        if (!_queue.HasThreadAccess)
        {
            _queue.TryEnqueue(() => Release(window));
            return;
        }

        if (!_entries.TryGetValue(window, out var entry))
        {
            return;
        }

        entry.ReferenceCount--;
        if (entry.ReferenceCount == 0)
        {
            Remove(window);
        }
    }

    private void Remove(Window window)
    {
        if (!_entries.Remove(window, out var entry))
        {
            return;
        }

        window.Activated -= OnWindowActivated;
        window.Closed -= OnWindowClosed;
        UnbindRoot(entry);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void BindRoot(Window window, Entry entry)
    {
        var root = window.Content as FrameworkElement;
        if (ReferenceEquals(root, entry.Root))
        {
            return;
        }

        UnbindRoot(entry);
        entry.Root = root;
        if (root is not null)
        {
            root.Loaded += OnRootStateChanged;
            root.Unloaded += OnRootStateChanged;
        }
    }

    private void UnbindRoot(Entry entry)
    {
        if (entry.Root is not { } root)
        {
            return;
        }

        root.Loaded -= OnRootStateChanged;
        root.Unloaded -= OnRootStateChanged;
        entry.Root = null;
    }

    private void OnRootStateChanged(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void VerifyAccess()
    {
        if (!_queue.HasThreadAccess)
        {
            throw new InvalidOperationException(
                "WinUI Window registration must run on the session's owning DispatcherQueue.");
        }
    }

    private static nint GetInputWindowHandle(Window window)
    {
        nint hwnd;
        try
        {
            hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        }
        catch (Exception exception)
        {
            throw Invalid($"the registered WinUI window has no HWND ({exception.GetType().Name})");
        }
        if (hwnd == 0)
        {
            throw Invalid("the registered WinUI window has no HWND");
        }

        return hwnd;
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private sealed class Entry
    {
        public int ReferenceCount;
        public long ActivationSequence;
        public FrameworkElement? Root;
    }

    private sealed class Registration(WinUiWindowRegistry owner, Window window) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Release(window);
            }
        }
    }
}

internal sealed record WinUiInputOwner(Window Window, nint Hwnd, FrameworkElement Root);
