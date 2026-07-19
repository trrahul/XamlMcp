using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Observation;

/// <summary>Runs the MAUI fingerprint, mutation, settle, diff, and optional snapshot cycle.</summary>
internal sealed class MauiObservationService(
    MauiNodeRegistry nodes,
    IMauiRootsProvider roots,
    MauiLogicalJournal logicalJournal,
    MauiTreeService tree,
    IMauiPlatformJournal platformJournal,
    IMauiPlatformViewResolver viewResolver,
    IMauiScreenshotBackend screenshot)
{
    public const int MaximumSettleMs = 5000;

    public async Task<(T Result, ChangeDigestDto? Digest, ObservedSnapshotDto? Snapshot)>
        RunObservedAsync<T>(
            ObserveOptionsDto? options,
            NodeRef? scope,
            Func<CancellationToken, Task<T>> mutate,
            CancellationToken cancellationToken)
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
            try
            {
                return (await mutate(cancellationToken), null, null);
            }
            catch (OperationCanceledException)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.OutcomeIndeterminate,
                    "The MAUI mutation started before cancellation; its outcome is indeterminate.");
            }
        }

        IVisualTreeElement? scopeObject = scope is { } reference ? nodes.Resolve(reference) : null;
        var settleMs = EffectiveSettleMs(options);
        var rootsBefore = roots.GetRoots();
        var before = MauiTreeFingerprint.Capture(rootsBefore);
        var hashesBefore = options is { PixelHash: true }
            ? await HashRootsAsync(rootsBefore, cancellationToken)
            : null;
        var logicalBaseline = logicalJournal.Version;
        var platformBaseline = platformJournal.Version;
        using var watches = logicalJournal.Watch(before.Nodes.Keys);
        var mutationStarted = false;
        try
        {
            mutationStarted = true;
            var result = await mutate(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (settleMs > 0)
            {
                await Task.Delay(settleMs, cancellationToken);
            }
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();

            var rootsAfter = roots.GetRoots();
            var after = MauiTreeFingerprint.Capture(rootsAfter);
            var logicalSlice = logicalJournal.Since(
                logicalBaseline,
                MauiChangeDiff.MaximumEntriesPerCategory);
            var remaining = Math.Max(
                0,
                MauiChangeDiff.MaximumEntriesPerCategory - logicalSlice.Entries.Count);
            var platformSlice = platformJournal.Since(platformBaseline, remaining);
            var journal = logicalSlice.Entries.Concat(platformSlice.Entries.Select(entry =>
                new MauiLogicalJournalEntry(entry.Version, entry.Kind, "Platform", entry.Path)))
                .Take(MauiChangeDiff.MaximumEntriesPerCategory)
                .ToArray();
            var journalTotal = (int)Math.Min(
                int.MaxValue,
                (long)logicalSlice.Total + platformSlice.Total);
            IReadOnlyList<string>? renderChanged = null;
            if (hashesBefore is not null)
            {
                renderChanged = ChangedHashes(
                    hashesBefore,
                    await HashRootsAsync(rootsAfter, cancellationToken));
            }
            var digest = MauiChangeDiff.Diff(
                before,
                after,
                journal,
                journalTotal,
                renderChanged,
                settleMs);

            ObservedSnapshotDto? snapshot = null;
            if (snapshotMode != "none")
            {
                var snapshotRoot = snapshotMode == "targetSubtree" && scopeObject is not null
                    ? scopeObject
                    : LogicalRoot(scopeObject) ?? rootsAfter.FirstOrDefault()
                        ?? throw new InspectorRpcException(
                            InspectorErrorCode.InvalidQuery,
                            "No roots available for the scoped snapshot.");
                snapshot = new ObservedSnapshotDto(tree.SnapshotSubtree(snapshotRoot));
            }
            return (result, digest, snapshot);
        }
        catch (OperationCanceledException) when (mutationStarted)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.OutcomeIndeterminate,
                "The MAUI mutation started before observation was cancelled; its outcome is indeterminate.");
        }
    }

    public static int EffectiveSettleMs(ObserveOptionsDto? options)
        => options is { Enabled: false }
            ? 0
            : Math.Clamp(options?.SettleMs ?? 250, 0, MaximumSettleMs);

    private async Task<Dictionary<IVisualTreeElement, string>> HashRootsAsync(
        IReadOnlyList<IVisualTreeElement> rootsToHash,
        CancellationToken cancellationToken)
    {
        var hashes = new Dictionary<IVisualTreeElement, string>(ReferenceEqualityComparer.Instance);
        foreach (var root in rootsToHash)
        {
            try
            {
                using var target = await ResolveRenderableAsync(root, cancellationToken);
                if (target is null)
                {
                    Trace.WriteLine($"pixelHash: skipping {Describe(root)}: no renderable descendant");
                    continue;
                }
                target.EnsureCurrent();
                var image = await screenshot.CaptureAsync(
                    target,
                    new ScreenshotRequest { MaxBytes = MauiResponseLimits.MaxBytes },
                    cancellationToken);
                hashes[root] = Convert.ToHexString(SHA256.HashData(image.Data));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                Trace.WriteLine(
                    $"pixelHash: skipping {Describe(root)}: {exception.GetType().Name}");
            }
        }
        return hashes;
    }

    private async ValueTask<MauiPlatformViewLease?> ResolveRenderableAsync(
        IVisualTreeElement root,
        CancellationToken cancellationToken)
    {
        var queue = new Queue<IVisualTreeElement>();
        var visited = new HashSet<IVisualTreeElement>(ReferenceEqualityComparer.Instance);
        queue.Enqueue(root);
        while (queue.TryDequeue(out var candidate)
               && visited.Count < MauiTreeFingerprint.MaximumNodes)
        {
            if (!visited.Add(candidate)) { continue; }
            try
            {
                return await viewResolver.ResolveAsync(candidate, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                foreach (var child in candidate.GetVisualChildren())
                {
                    queue.Enqueue(child);
                }
            }
        }
        return null;
    }

    private static IReadOnlyList<string> ChangedHashes(
        IReadOnlyDictionary<IVisualTreeElement, string> before,
        IReadOnlyDictionary<IVisualTreeElement, string> after)
    {
        var changed = after.Where(pair =>
                !before.TryGetValue(pair.Key, out var prior)
                || !string.Equals(prior, pair.Value, StringComparison.Ordinal))
            .Select(pair => Describe(pair.Key))
            .Concat(before.Keys.Where(root => !after.ContainsKey(root)).Select(Describe))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        return changed;
    }

    private static IVisualTreeElement? LogicalRoot(IVisualTreeElement? node)
    {
        if (node is null)
        {
            return null;
        }
        var visited = new HashSet<IVisualTreeElement>(ReferenceEqualityComparer.Instance);
        while (visited.Add(node) && node.GetVisualParent() is { } parent)
        {
            node = parent;
        }
        return node;
    }

    private static string Describe(IVisualTreeElement root)
    {
        var name = root is Element element ? element.AutomationId : null;
        return string.IsNullOrEmpty(name) ? root.GetType().Name : $"{root.GetType().Name}#{name}";
    }
}
