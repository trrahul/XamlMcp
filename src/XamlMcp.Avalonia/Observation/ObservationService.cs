using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Observation;

/// <summary>
/// The §8.5 observe cycle: fingerprint → mutate → settle → fingerprint → diff, plus the
/// popup/window journal merge, optional per-window pixel hash and the opt-in scoped snapshot.
/// Runs entirely ON the UI thread (dispatched via
/// <c>UiDispatcher.RunAsync(Func&lt;Task&lt;T&gt;&gt;)</c>): the settle wait awaits — it never
/// sleeps or spins the thread, so the app keeps processing, which is exactly what is being
/// observed.
/// </summary>
public sealed class ObservationService(
    NodeRegistry nodes, IRootsProvider roots, PopupRegistry popups, TreeService tree)
{
    /// <summary>Ceiling on the per-call settle window (§4 bounded-work rule).</summary>
    public const int MaxSettleMs = 5000;

    // Same grid ceilings as the screenshot path (§4): a pixel hash must never smuggle an
    // oversized bitmap allocation past the server - BOTH the per-side and the total-pixel
    // ceiling (8192x8192 alone would be a ~256 MB surface).
    private const int MaxHashSidePixels = 8192;
    private const int MaxHashTotalPixels = 16_777_216;

    /// <summary>Runs <paramref name="mutate"/> under the observe cycle and returns its result
    /// plus the digest/snapshot payloads (null when <see cref="ObserveOptionsDto.Enabled"/> is
    /// false).</summary>
    /// <exception cref="InspectorRpcException">
    /// <see cref="InspectorErrorCode.InvalidQuery"/> for an unknown snapshot option — thrown
    /// BEFORE the mutation runs; staleness codes if <paramref name="scope"/> no longer
    /// resolves. Exceptions from the mutation itself propagate unchanged.
    /// </exception>
    public async Task<(T Result, ChangeDigestDto? Digest, ObservedSnapshotDto? Snapshot)>
        RunObservedAsync<T>(ObserveOptionsDto? options, NodeRef? scope, Func<T> mutate)
    {
        // Garbage options are rejected even when observation is disabled - fail fast on what
        // the caller actually sent, consistent with every other option validation.
        var snapshotMode = options?.Snapshot ?? "none";
        if (snapshotMode is not ("none" or "targetSubtree" or "window"))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"Unknown observe snapshot option '{snapshotMode}'; expected none, targetSubtree or window.");
        }

        if (options is { Enabled: false })
        {
            return (mutate(), null, null);
        }

        // Resolve the scope BEFORE mutating: the mutation may detach/remove the node, and a
        // stale ref must fail against the snapshot the caller actually has (validation-order
        // rule) - not after side effects.
        AvaloniaObject? scopeObject = null;
        if (snapshotMode != "none" && scope is { } scopeRef)
        {
            scopeObject = nodes.Resolve(scopeRef);
        }

        var settleMs = Math.Clamp(options?.SettleMs ?? 250, 0, MaxSettleMs);

        var rootsBefore = roots.GetRoots();
        var before = TreeFingerprint.Capture(rootsBefore);
        var hashesBefore = options is { PixelHash: true } ? HashRoots(rootsBefore) : null;
        var journalVersion = popups.JournalVersion;

        var result = mutate();

        // The settle window (§8.5): a quiet period followed by a Loaded-priority hop - Loaded
        // is documented "processed after layout and render but before input" on both lines,
        // and layout runs inside the Render-priority dispatcher job, so the hop IS the
        // completed-layout-pass guarantee. Both awaits keep the UI thread free.
        // Cross-line hazard (do NOT "simplify" to Dispatcher.AwaitWithPriority): that helper's
        // DispatcherPriorityAwaitable is a CLASS on the 11.x line but a STRUCT on 12.x
        // (_reference/*/src/Avalonia.Base/Threading/DispatcherPriorityAwaitable.cs:7 vs :16) -
        // an 11.3.18-compiled await of it throws TypeLoadException ("value type mismatch")
        // at 12.x runtime. Task.Delay resumes via the dispatcher's SynchronizationContext;
        // InvokeAsync/GetTask are the same Tier-P members UiDispatcher already uses.
        await Task.Delay(settleMs);
        await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Loaded).GetTask();

        var rootsAfter = roots.GetRoots();
        var after = TreeFingerprint.Capture(rootsAfter);
        var journal = popups.JournalSince(journalVersion);
        // The retained list may be shorter than the real event count (the registry's ring
        // caps at 256) - the digest's *Total contract is the version delta.
        var journalTotal = (int)Math.Min(popups.JournalVersion - journalVersion, int.MaxValue);

        IReadOnlyList<string>? renderChanged = null;
        if (hashesBefore is not null)
        {
            var changed = new List<string>();
            var hashesAfter = HashRoots(rootsAfter);
            foreach (var (topLevel, hash) in hashesAfter)
            {
                if (!hashesBefore.TryGetValue(topLevel, out var previous)
                    || !string.Equals(previous, hash, StringComparison.Ordinal))
                {
                    changed.Add(Describe(topLevel));
                }
            }

            // Union, not after-only: a window that rendered before but is gone (closed,
            // unrenderable) IS a render change.
            foreach (var topLevel in hashesBefore.Keys)
            {
                if (!hashesAfter.ContainsKey(topLevel))
                {
                    changed.Add(Describe(topLevel));
                }
            }

            renderChanged = changed;
        }

        var digest = ChangeDiff.Diff(before, after, journal, journalTotal, renderChanged, settleMs);

        ObservedSnapshotDto? snapshot = null;
        if (snapshotMode != "none")
        {
            // targetSubtree degrades to the window when no scope ref was supplied (e.g.
            // position-based input); window mode uses the scope's own TopLevel when known.
            var snapshotRoot = snapshotMode == "targetSubtree" && scopeObject is not null
                ? scopeObject
                : (scopeObject is Visual visual ? TopLevel.GetTopLevel(visual) : null)
                    ?? (AvaloniaObject?)rootsAfter.FirstOrDefault()
                    ?? throw new InspectorRpcException(
                        InspectorErrorCode.InvalidQuery, "No roots available for the scoped snapshot.");
            snapshot = new ObservedSnapshotDto(tree.SnapshotSubtree(snapshotRoot));
        }

        return (result, digest, snapshot);
    }

    /// <summary>SHA-256 of each root's rendered PNG (the §8.4 render path), reference-keyed.
    /// Rendering must never fail the mutation - unrenderable roots are skipped.</summary>
    private static Dictionary<TopLevel, string> HashRoots(IReadOnlyList<TopLevel> topLevels)
    {
        var hashes = new Dictionary<TopLevel, string>(ReferenceEqualityComparer.Instance);
        foreach (var topLevel in topLevels)
        {
            try
            {
                var scaling = topLevel.RenderScaling;
                var pixelSize = PixelSize.FromSize(topLevel.Bounds.Size, scaling);
                if (pixelSize.Width <= 0 || pixelSize.Height <= 0
                    || pixelSize.Width > MaxHashSidePixels || pixelSize.Height > MaxHashSidePixels
                    || (long)pixelSize.Width * pixelSize.Height > MaxHashTotalPixels)
                {
                    continue;
                }

                using var rendered = new RenderTargetBitmap(
                    pixelSize, new Vector(96 * scaling, 96 * scaling));
                rendered.Render(topLevel);
                using var stream = new MemoryStream();
                // Bitmap.Save(Stream) is [Obsolete] on the 12.x line only; the Agent compiles
                // against 11.3.18 where it is not (same note as ScreenshotService).
                rendered.Save(stream);
                // GetBuffer, not ToArray: hash the stream's own buffer instead of duplicating
                // the (potentially multi-MB) encoded PNG.
                hashes[topLevel] = Convert.ToHexString(
                    SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length)));
            }
            catch (Exception)
            {
                // A root that cannot render (zero-size, disposed surface, platform quirk) simply
                // contributes no hash - observation must never fail the mutation it wraps.
            }
        }

        return hashes;
    }

    private static string Describe(TopLevel topLevel)
        => topLevel.Name is { Length: > 0 } name ? $"{topLevel.GetType().Name}#{name}" : topLevel.GetType().Name;
}
