using System.Windows;
using System.Windows.Threading;

namespace XamlMcp.Wpf.Nodes;

/// <summary>Combines visible application windows with live presentation-source roots.</summary>
public sealed class WpfRootsProvider : IWpfRootsProvider
{
    private readonly Dispatcher _dispatcher;
    private readonly Func<IEnumerable<Window>> _windows;
    private readonly Func<IEnumerable<PresentationSource>> _sources;

    /// <summary>Creates the production roots provider for one WPF application.</summary>
    public WpfRootsProvider(Application application)
        : this(
            (application ?? throw new ArgumentNullException(nameof(application))).Dispatcher,
            () => application.Windows.Cast<Window>().ToArray(),
            static () => PresentationSource.CurrentSources.Cast<object>()
                .OfType<PresentationSource>()
                .ToArray())
    {
    }

    /// <summary>Creates a provider with injectable root sources for deterministic tests.</summary>
    public WpfRootsProvider(
        Dispatcher dispatcher,
        Func<IEnumerable<Window>> windows,
        Func<IEnumerable<PresentationSource>> sources)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _windows = windows ?? throw new ArgumentNullException(nameof(windows));
        _sources = sources ?? throw new ArgumentNullException(nameof(sources));
    }

    /// <inheritdoc />
    public IReadOnlyList<DependencyObject> GetRoots()
    {
        if (!_dispatcher.CheckAccess())
        {
            throw new InvalidOperationException("WPF roots must be enumerated on the attachment dispatcher.");
        }

        var roots = new List<DependencyObject>();
        var seen = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        foreach (var window in _windows())
        {
            if (ReferenceEquals(window.Dispatcher, _dispatcher)
                && window.IsVisible
                && seen.Add(window))
            {
                roots.Add(window);
            }
        }

        foreach (var source in _sources())
        {
            if (!ReferenceEquals(source.Dispatcher, _dispatcher))
            {
                continue;
            }

            if (source.RootVisual is DependencyObject root
                && ReferenceEquals(root.Dispatcher, _dispatcher)
                && seen.Add(root))
            {
                roots.Add(root);
            }
        }

        return roots;
    }
}
