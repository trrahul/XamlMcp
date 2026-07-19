using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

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
    public IReadOnlyList<FrameworkElement> Roots => _entries.Values
        .Select(entry => entry.Root)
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
        _ = args;
        if (sender is not Window window || !_entries.TryGetValue(window, out var entry))
        {
            return;
        }

        entry.ActivationSequence = ++_activationSequence;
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
            if (!_queue.TryEnqueue(() => Release(window)))
            {
                throw new InvalidOperationException(
                    "The owning DispatcherQueue rejected WinUI Window unregistration.");
            }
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
