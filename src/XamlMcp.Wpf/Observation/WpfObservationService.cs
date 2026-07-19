using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf.Observation;

/// <summary>Runs the WPF fingerprint, mutation, settle, diff, and optional snapshot cycle.</summary>
public sealed class WpfObservationService(
    WpfNodeRegistry nodes,
    IWpfRootsProvider roots,
    WpfTopLevelJournal journal,
    WpfTreeService tree)
{
    /// <summary>Maximum accepted settle period.</summary>
    public const int MaxSettleMs = 5000;

    private const int MaxHashSidePixels = 8192;
    private const int MaxHashTotalPixels = 16_777_216;

    /// <summary>Runs a synchronous mutation under observation.</summary>
    public Task<(T Result, ChangeDigestDto? Digest, ObservedSnapshotDto? Snapshot)>
        RunObservedAsync<T>(ObserveOptionsDto? options, NodeRef? scope, Func<T> mutate)
        => RunObservedAsync(options, scope, () => Task.FromResult(mutate()));

    /// <summary>Runs an asynchronous mutation under observation.</summary>
    public async Task<(T Result, ChangeDigestDto? Digest, ObservedSnapshotDto? Snapshot)>
        RunObservedAsync<T>(ObserveOptionsDto? options, NodeRef? scope, Func<Task<T>> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        var snapshotMode = options?.Snapshot ?? "none";
        if (snapshotMode is not ("none" or "targetSubtree" or "window"))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"Unknown observe snapshot option '{snapshotMode}'; expected none, targetSubtree or window.");
        }
        if (options is { Enabled: false })
        {
            return (await mutate(), null, null);
        }

        DependencyObject? scopeObject = null;
        if (snapshotMode != "none" && scope is { } scopeRef)
        {
            scopeObject = nodes.Resolve(scopeRef);
        }
        var settleMs = EffectiveSettleMs(options);
        var rootsBefore = roots.GetRoots();
        var before = WpfTreeFingerprint.Capture(rootsBefore);
        var hashesBefore = options is { PixelHash: true } ? HashRoots(rootsBefore) : null;
        var journalBaseline = journal.Version;
        using var watches = WatchTransientSources(before.Nodes.Keys);

        var result = await mutate();
        if (settleMs > 0)
        {
            await Task.Delay(settleMs);
        }
        await Dispatcher.Yield(DispatcherPriority.Loaded);

        var rootsAfter = roots.GetRoots();
        var after = WpfTreeFingerprint.Capture(rootsAfter);
        var journalSlice = journal.Since(journalBaseline, WpfChangeDiff.MaxEntriesPerCategory);
        IReadOnlyList<string>? renderChanged = null;
        if (hashesBefore is not null)
        {
            renderChanged = ChangedHashes(hashesBefore, HashRoots(rootsAfter));
        }
        var digest = WpfChangeDiff.Diff(
            before,
            after,
            journalSlice.Entries,
            journalSlice.Total,
            renderChanged,
            settleMs);

        ObservedSnapshotDto? snapshot = null;
        if (snapshotMode != "none")
        {
            var snapshotRoot = snapshotMode == "targetSubtree" && scopeObject is not null
                ? scopeObject
                : WindowRoot(scopeObject) ?? rootsAfter.FirstOrDefault()
                    ?? throw new InspectorRpcException(
                        InspectorErrorCode.InvalidQuery,
                        "No roots available for the scoped snapshot.");
            snapshot = new ObservedSnapshotDto(tree.SnapshotSubtree(snapshotRoot));
        }
        return (result, digest, snapshot);
    }

    /// <summary>Returns the clamped settle period used by observation and dispatcher timeout extension.</summary>
    public static int EffectiveSettleMs(ObserveOptionsDto? options)
        => options is { Enabled: false }
            ? 0
            : Math.Clamp(options?.SettleMs ?? 250, 0, MaxSettleMs);

    private static DependencyObject? WindowRoot(DependencyObject? scope)
    {
        if (scope is Visual visual)
        {
            return PresentationSource.FromVisual(visual)?.RootVisual as DependencyObject;
        }
        return null;
    }

    private static Dictionary<DependencyObject, string> HashRoots(
        IReadOnlyList<DependencyObject> roots)
    {
        var hashes = new Dictionary<DependencyObject, string>(ReferenceEqualityComparer.Instance);
        foreach (var root in roots)
        {
            if (root is not Visual visual)
            {
                continue;
            }
            try
            {
                var size = visual is FrameworkElement element
                    ? element.RenderSize
                    : VisualTreeHelper.GetContentBounds(visual).Size;
                var scaling = VisualTreeHelper.GetDpi(visual).DpiScaleX;
                var width = (int)Math.Ceiling(size.Width * scaling);
                var height = (int)Math.Ceiling(size.Height * scaling);
                if (width <= 0 || height <= 0
                    || width > MaxHashSidePixels || height > MaxHashSidePixels
                    || (long)width * height > MaxHashTotalPixels)
                {
                    continue;
                }
                var rendered = new RenderTargetBitmap(
                    width,
                    height,
                    96 * scaling,
                    96 * scaling,
                    PixelFormats.Pbgra32);
                rendered.Render(visual);
                var stride = checked(width * 4);
                var pixels = new byte[checked(stride * height)];
                rendered.CopyPixels(pixels, stride, 0);
                hashes[root] = Convert.ToHexString(SHA256.HashData(pixels));
            }
            catch (Exception exception)
            {
                Trace.WriteLine(
                    $"pixelHash: skipping {Describe(root)}: {exception.GetType().Name}");
            }
        }
        return hashes;
    }

    private IDisposable WatchTransientSources(IEnumerable<DependencyObject> nodesToWatch)
    {
        var subscriptions = new List<IDisposable>();
        foreach (var node in nodesToWatch)
        {
            IInputElement? target = node switch
            {
                Window window => window,
                Popup { Child: IInputElement child } => child,
                _ => null,
            };
            if (target is null)
            {
                continue;
            }
            try
            {
                subscriptions.Add(journal.Watch(target));
            }
            catch (Exception exception)
            {
                Trace.WriteLine(
                    $"topLevelJournal: skipping {node.GetType().Name}: {exception.GetType().Name}");
            }
        }
        return new Subscriptions(subscriptions);
    }

    private static IReadOnlyList<string> ChangedHashes(
        IReadOnlyDictionary<DependencyObject, string> before,
        IReadOnlyDictionary<DependencyObject, string> after)
    {
        var changed = new List<string>();
        foreach (var (root, hash) in after)
        {
            if (!before.TryGetValue(root, out var prior)
                || !string.Equals(prior, hash, StringComparison.Ordinal))
            {
                changed.Add(Describe(root));
            }
        }
        foreach (var root in before.Keys)
        {
            if (!after.ContainsKey(root))
            {
                changed.Add(Describe(root));
            }
        }
        return changed.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static string Describe(DependencyObject root)
    {
        var name = root switch
        {
            FrameworkElement element => element.Name,
            FrameworkContentElement content => content.Name,
            _ => null,
        };
        return string.IsNullOrEmpty(name)
            ? root.GetType().Name
            : $"{root.GetType().Name}#{name}";
    }

    private sealed class Subscriptions(IReadOnlyList<IDisposable> items) : IDisposable
    {
        public void Dispose()
        {
            foreach (var item in items)
            {
                item.Dispose();
            }
        }
    }
}
