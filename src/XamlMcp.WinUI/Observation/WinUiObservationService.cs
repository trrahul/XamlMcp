using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Windows;

namespace XamlMcp.WinUI.Observation;

/// <summary>Runs the WinUI fingerprint, mutation, settle, diff, and optional snapshot cycle.</summary>
public sealed class WinUiObservationService(
    WinUiNodeRegistry nodes,
    WinUiPopupRegistry roots,
    WinUiWindowRegistry windows,
    WinUiTopLevelJournal journal,
    WinUiTreeService tree)
{
    /// <summary>Maximum accepted settle period.</summary>
    public const int MaxSettleMs = 5000;

    /// <summary>Runs a synchronous mutation under observation.</summary>
    public Task<(T Result, ChangeDigestDto? Digest, ObservedSnapshotDto? Snapshot)> RunObservedAsync<T>(
        ObserveOptionsDto? options,
        NodeRef? scope,
        Func<T> mutate,
        CancellationToken cancellationToken = default)
        => RunObservedAsync(options, scope, () => Task.FromResult(mutate()), cancellationToken);

    /// <summary>Runs an asynchronous mutation under observation.</summary>
    public async Task<(T Result, ChangeDigestDto? Digest, ObservedSnapshotDto? Snapshot)> RunObservedAsync<T>(
        ObserveOptionsDto? options,
        NodeRef? scope,
        Func<Task<T>> mutate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        var snapshotMode = options?.Snapshot ?? "none";
        if (snapshotMode is not ("none" or "targetSubtree" or "window"))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"Unknown observe snapshot option '{snapshotMode}'; expected none, targetSubtree or window.");
        }
        cancellationToken.ThrowIfCancellationRequested();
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
        var rootsBefore = roots.GetRoots().Cast<DependencyObject>().ToArray();
        var before = WinUiTreeFingerprint.Capture(rootsBefore);
        var hashesBefore = options is { PixelHash: true }
            ? await HashRootsAsync(rootsBefore, cancellationToken)
            : null;
        var journalBaseline = journal.Version;
        using var watches = WatchTransientSources(before.Nodes.Keys);

        var result = await mutate();
        try
        {
            if (settleMs > 0)
            {
                await Task.Delay(settleMs, cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();

            var rootsAfter = roots.GetRoots().Cast<DependencyObject>().ToArray();
            var after = WinUiTreeFingerprint.Capture(rootsAfter);
            var journalSlice = journal.Since(journalBaseline, WinUiChangeDiff.MaxEntriesPerCategory);
            IReadOnlyList<string>? renderChanged = null;
            if (hashesBefore is not null)
            {
                renderChanged = ChangedHashes(
                    hashesBefore,
                    await HashRootsAsync(rootsAfter, cancellationToken));
            }
            var digest = WinUiChangeDiff.Diff(
                before, after, journalSlice.Entries, journalSlice.Total, renderChanged, settleMs);

            ObservedSnapshotDto? snapshot = null;
            if (snapshotMode != "none")
            {
                var snapshotRoot = snapshotMode == "targetSubtree" && scopeObject is not null
                    ? scopeObject
                    : TopVisualRoot(scopeObject) ?? rootsAfter.FirstOrDefault()
                        ?? throw new InspectorRpcException(
                            InspectorErrorCode.InvalidQuery,
                            "No roots available for the scoped snapshot.");
                snapshot = new ObservedSnapshotDto(tree.SnapshotSubtree(snapshotRoot));
            }
            return (result, digest, snapshot);
        }
        catch (OperationCanceledException)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.OutcomeIndeterminate,
                "The WinUI mutation completed before observation was cancelled; its outcome is indeterminate.");
        }
    }

    /// <summary>Returns the effective settle duration, clamped to 0-<see cref="MaxSettleMs"/> ms (default 250 ms).</summary>
    public static int EffectiveSettleMs(ObserveOptionsDto? options)
        => options is { Enabled: false }
            ? 0
            : Math.Clamp(options?.SettleMs ?? 250, 0, MaxSettleMs);

    private static DependencyObject? TopVisualRoot(DependencyObject? scope)
    {
        if (scope is null) { return null; }
        var current = scope;
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance) { current };
        while (VisualTreeHelper.GetParent(current) is { } parent && visited.Add(parent))
        {
            current = parent;
        }
        return current;
    }

    private static async Task<Dictionary<DependencyObject, string>> HashRootsAsync(
        IReadOnlyList<DependencyObject> rootsToHash,
        CancellationToken cancellationToken)
    {
        var hashes = new Dictionary<DependencyObject, string>(ReferenceEqualityComparer.Instance);
        foreach (var root in rootsToHash.OfType<FrameworkElement>())
        {
            try
            {
                if (root.ActualWidth <= 0 || root.ActualHeight <= 0) { continue; }
                var target = new RenderTargetBitmap();
                await target.RenderAsync(root).AsTask(cancellationToken);
                if (target.PixelWidth <= 0 || target.PixelHeight <= 0
                    || target.PixelWidth > ResponseLimits.MaxSidePixels
                    || target.PixelHeight > ResponseLimits.MaxSidePixels
                    || (long)target.PixelWidth * target.PixelHeight > ResponseLimits.MaxTotalPixels)
                {
                    continue;
                }
                var buffer = await target.GetPixelsAsync().AsTask(cancellationToken);
                var pixels = new byte[checked((int)buffer.Length)];
                using var reader = DataReader.FromBuffer(buffer);
                reader.ReadBytes(pixels);
                hashes[root] = Convert.ToHexString(SHA256.HashData(pixels));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception exception)
            {
                Trace.WriteLine($"pixelHash: skipping {Describe(root)}: {exception.GetType().Name}");
            }
        }
        return hashes;
    }

    private IDisposable WatchTransientSources(IEnumerable<DependencyObject> nodesToWatch)
    {
        var subscriptions = new List<IDisposable>();
        foreach (var window in windows.Windows)
        {
            try { subscriptions.Add(journal.Watch(window)); }
            catch (Exception exception)
            {
                Trace.WriteLine($"topLevelJournal: skipping Window: {exception.GetType().Name}");
            }
        }
        foreach (var popup in nodesToWatch.OfType<Popup>())
        {
            try { subscriptions.Add(journal.Watch(popup)); }
            catch (Exception exception)
            {
                Trace.WriteLine($"topLevelJournal: skipping Popup: {exception.GetType().Name}");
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
            if (!before.TryGetValue(root, out var prior) || !string.Equals(prior, hash, StringComparison.Ordinal))
            {
                changed.Add(Describe(root));
            }
        }
        foreach (var root in before.Keys)
        {
            if (!after.ContainsKey(root)) { changed.Add(Describe(root)); }
        }
        return changed.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static string Describe(DependencyObject root)
    {
        var name = (root as FrameworkElement)?.Name;
        return string.IsNullOrEmpty(name) ? root.GetType().Name : $"{root.GetType().Name}#{name}";
    }

    private sealed class Subscriptions(IReadOnlyList<IDisposable> items) : IDisposable
    {
        public void Dispose()
        {
            foreach (var item in items) { item.Dispose(); }
        }
    }
}
