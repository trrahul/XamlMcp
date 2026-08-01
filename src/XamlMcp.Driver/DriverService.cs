using System.Globalization;
using XamlMcp.Driver.Adapters;
using XamlMcp.Driver.Contracts;
using XamlMcp.Driver.Preflight;
using XamlMcp.Driver.Uia;
using XamlMcp.Driver.Win32;

namespace XamlMcp.Driver;

/// <summary>The driver's core: generation-scoped refs, bounded waits, semantic acts, window ops.</summary>
public sealed class DriverService : IDriverHost, IDisposable
{
    private readonly IWindowEnumerator _windows;
    private readonly IUiaSurface _uia;
    private readonly IDriverPreflight _preflight;
    private readonly IProcessMonitor _monitor;
    private readonly DriverOptions _options;
    private readonly TimeProvider _time;
    private readonly Action<TimeSpan> _delay;
    private readonly object _gate = new();

    private int _generation;
    private int _pid;
    private Attachment? _attachment;
    private int _activeOperations;
    private bool _disposed;
    private IReadOnlyList<TopLevelWindow> _baseline = [];

    public DriverService(
        IWindowEnumerator windows, IUiaSurface uia, IDriverPreflight preflight,
        IProcessMonitor monitor, DriverOptions options, TimeProvider? time = null,
        Action<TimeSpan>? delay = null)
    {
        _windows = windows;
        _uia = uia;
        _preflight = preflight;
        _monitor = monitor;
        _options = options;
        _time = time ?? TimeProvider.System;
        _delay = delay ?? Thread.Sleep;
    }

    public bool Enabled => true;

    public void OnAttached(int pid, DateTime processStartedUtc)
    {
        var process = _monitor.TryOpen(pid, processStartedUtc);
        var replacement = process is null ? null : new Attachment(process);
        Attachment? previous = null;
        var rejected = false;
        lock (_gate)
        {
            if (_disposed)
            {
                rejected = true;
            }
            else
            {
                _generation++;
                _baseline = [];
                // A failed open (pid gone, or start time disagreeing = recycled pid) leaves the
                // driver detached: identity could not be pinned, so no ref may ever be minted.
                _pid = replacement is null ? 0 : pid;
                previous = _attachment;
                _attachment = replacement;
            }
        }

        if (rejected)
        {
            replacement?.Dispose();
            throw new ObjectDisposedException(nameof(DriverService));
        }

        previous?.Dispose();
    }

    public void OnDetached()
    {
        Attachment? previous;
        lock (_gate)
        {
            ThrowIfDisposed();
            _generation++;
            _pid = 0;
            _baseline = [];
            previous = _attachment;
            _attachment = null;
        }

        previous?.Dispose();
    }

    public void NoteBaseline()
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            if (_pid != 0)
            {
                _baseline = _windows.EnumerateTopLevel(_pid);
            }
        }
    }

    public DialogWaitResult DialogWait(int? timeoutMs, CancellationToken ct)
    {
        int pid, generation;
        IReadOnlyList<TopLevelWindow> baseline;
        OperationScope operation;
        lock (_gate)
        {
            ThrowIfDisposed();
            RequireAttached();
            pid = _pid;
            generation = _generation;
            baseline = _baseline;
            operation = BeginOperationLocked();
        }
        using var operationScope = operation;

        RequirePreflight(pid);

        var timeout = timeoutMs is { } ms
            ? TimeSpan.FromMilliseconds(Math.Clamp(ms, 0, _options.MaxWait.TotalMilliseconds))
            : _options.DefaultWait;
        var deadline = _time.GetUtcNow() + timeout;

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var current = _windows.EnumerateTopLevel(pid);
            var dialog = DialogMatcher.FindNewOwnedNativeDialogs(baseline, current).FirstOrDefault();
            if (dialog.Hwnd != 0 && _uia.FromHwnd(dialog.Hwnd) is { } node)
            {
                var description = DialogAdapters.Describe(node);
                return new DialogWaitResult(MakeRef(generation, dialog.Hwnd), description);
            }

            if (_time.GetUtcNow() >= deadline)
            {
                throw new DriverException("no-dialog", "no owned native dialog appeared before the timeout");
            }

            _delay(_options.PollInterval);
        }
    }

    public DialogActResult DialogAct(string dialogRef, string action, string? path, string? automationId)
    {
        var (hwnd, generation, _, process) = ResolveRef(dialogRef);
        using var processLease = process;
        using var _ = AcquireMutex();
        using var operation = BeginOperation(generation);
        var node = _uia.FromHwnd(hwnd)
            ?? throw new DriverException("stale-ref", "the dialog is no longer available");

        Act(() =>
        {
            switch (action)
            {
                case "set-file-name":
                    DialogAdapters.SetFileName(node, PathRoots.Validate(path, _options.FileRoots));
                    break;
                case "accept":
                    DialogAdapters.Accept(node);
                    break;
                case "cancel":
                    DialogAdapters.Cancel(node);
                    break;
                case "select-button":
                    DialogAdapters.InvokeButton(node, automationId
                        ?? throw new DriverException("ambiguous-target", "select-button needs an automationId"));
                    break;
                default:
                    throw new DriverException("unsupported-action", $"unknown dialog action '{action}'");
            }
        });

        return new DialogActResult(DialogState(hwnd));
    }

    public IReadOnlyList<WindowInfo> WindowList()
    {
        int pid, generation;
        OperationScope operation;
        lock (_gate)
        {
            ThrowIfDisposed();
            RequireAttached();
            pid = _pid;
            generation = _generation;
            operation = BeginOperationLocked();
        }
        using var operationScope = operation;

        RequirePreflight(pid);

        var infos = new List<WindowInfo>();
        foreach (var window in _windows.EnumerateTopLevel(pid))
        {
            if (!window.IsVisible || window.Owner != 0)
            {
                continue; // top-level app windows only, not owned popups/helpers
            }

            var node = _uia.FromHwnd(window.Hwnd);
            NativeMethods.GetWindowRect(window.Hwnd, out var rect);
            infos.Add(new WindowInfo(
                MakeRef(generation, window.Hwnd),
                NativeMethods.GetWindowText(window.Hwnd),
                node?.WindowState ?? "normal",
                rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top,
                node?.CanMove ?? false, node?.CanResize ?? false));
        }

        return infos;
    }

    // Move keeps at least this much of the window inside the work area.
    private const int MinVisibleEdge = 100;

    public WindowActResult WindowAct(
        string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm)
    {
        var (hwnd, generation, pid, process) = ResolveRef(windowRef);
        using var processLease = process;
        using var _ = AcquireMutex();
        using var operation = BeginOperation(generation);
        var node = _uia.FromHwnd(hwnd)
            ?? throw new DriverException("stale-ref", "the window is no longer available");

        if (action == "close")
        {
            if (!confirm)
            {
                throw new DriverException("confirmation-required", "close requires confirm: true");
            }

            return CloseWindow(hwnd, node, pid, process);
        }

        Act(() =>
        {
            var workArea = _windows.GetWorkArea();
            switch (action)
            {
                case "activate":
                    node.SetFocus();
                    break;
                case "move":
                    node.Move(
                        Math.Clamp(RequireCoord(x, "x"), workArea.Left,
                            Math.Max(workArea.Left, workArea.Right - MinVisibleEdge)),
                        Math.Clamp(RequireCoord(y, "y"), workArea.Top,
                            Math.Max(workArea.Top, workArea.Bottom - MinVisibleEdge)));
                    break;
                case "resize":
                    node.Resize(
                        Math.Clamp(RequireCoord(width, "width"), 1, Math.Max(1, workArea.Right - workArea.Left)),
                        Math.Clamp(RequireCoord(height, "height"), 1, Math.Max(1, workArea.Bottom - workArea.Top)));
                    break;
                default:
                    throw new DriverException("unsupported-action", $"unknown window action '{action}'");
            }
        }, invalidOperationSlug: "act-failed");

        NativeMethods.GetWindowRect(hwnd, out var rect);
        return new WindowActResult(
            "ok", rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
    }

    public void Dispose()
    {
        Attachment? previous;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _generation++;
            previous = _attachment;
            _attachment = null;
            _pid = 0;
            _baseline = [];
            while (_activeOperations != 0)
            {
                Monitor.Wait(_gate);
            }
        }

        previous?.Dispose();
        _uia.Dispose();
    }

    private WindowActResult CloseWindow(nint hwnd, IUiaNode node, int pid, Attachment process)
    {
        var before = _windows.EnumerateTopLevel(pid);
        Act(node.CloseWindow, invalidOperationSlug: "act-failed");
        _delay(_options.CloseSettleDelay);

        if (!process.IsAlive())
        {
            return new WindowActResult("target-exited", 0, 0, 0, 0);
        }

        var after = _windows.EnumerateTopLevel(pid);
        if (DialogMatcher.FindNewOwnedNativeDialogs(before, after).Count > 0)
        {
            return new WindowActResult("confirmation-dialog-opened", 0, 0, 0, 0);
        }

        var state = _windows.IsWindowAlive(hwnd) ? "still-open" : "closed";
        return new WindowActResult(state, 0, 0, 0, 0);
    }

    private string DialogState(nint hwnd)
        => _windows.IsWindowAlive(hwnd) && (_uia.FromHwnd(hwnd) is not null) ? "still-open" : "closed";

    private void RequireAttached()
    {
        if (_pid == 0)
        {
            throw new DriverException("not-attached", "no app is attached");
        }
    }

    private void RequirePreflight(int pid)
    {
        if (_preflight.Check(pid) is { } slug)
        {
            throw new DriverException(slug, $"driver preflight failed: {slug}");
        }
    }

    private string MakeRef(int generation, nint hwnd)
        => $"d{generation.ToString(CultureInfo.InvariantCulture)}-{hwnd.ToString(CultureInfo.InvariantCulture)}";

    private (nint Hwnd, int Generation, int Pid, Attachment Process) ResolveRef(string reference)
    {
        var dash = reference.IndexOf('-');
        var refGeneration = 0;
        nint hwnd = 0;
        var wellFormed = dash > 1 && reference[0] == 'd'
            && int.TryParse(reference.AsSpan(1, dash - 1), out refGeneration)
            && nint.TryParse(reference.AsSpan(dash + 1), out hwnd);

        int pid, generation;
        Attachment process;
        lock (_gate)
        {
            ThrowIfDisposed();
            RequireAttached();
            if (!wellFormed)
            {
                throw new DriverException("stale-ref", "malformed ref");
            }

            pid = _pid;
            generation = _generation;
            if (refGeneration != generation)
            {
                throw new DriverException("stale-ref", "ref belongs to a prior attachment generation");
            }

            process = _attachment!.Retain();
        }

        try
        {
            if (!process.IsAlive() || !_windows.IsWindowAlive(hwnd))
            {
                throw new DriverException("stale-ref", "the target window or process is gone");
            }

            // An HWND can be destroyed and recycled by ANOTHER process while the app lives on; a
            // destructive act must never cross the process boundary on a reused handle.
            if (_windows.GetWindowPid(hwnd) != pid)
            {
                throw new DriverException("stale-ref", "the window no longer belongs to the attached app");
            }

            RequirePreflight(pid);
            return (hwnd, generation, pid, process);
        }
        catch
        {
            process.Dispose();
            throw;
        }
    }

    // Re-checked after AcquireMutex: a detach/re-attach may slip between ref validation and the
    // UIA act. Registering the operation under the same lock also keeps Dispose from tearing down
    // the UIA surface until the action finishes.
    private OperationScope BeginOperation(int generation)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            if (_generation != generation)
            {
                throw new DriverException("stale-ref", "ref belongs to a prior attachment generation");
            }

            return BeginOperationLocked();
        }
    }

    private OperationScope BeginOperationLocked()
    {
        _activeOperations++;
        return new OperationScope(this);
    }

    private void EndOperation()
    {
        lock (_gate)
        {
            _activeOperations--;
            if (_activeOperations == 0)
            {
                Monitor.PulseAll(_gate);
            }
        }
    }

    private void ThrowIfDisposed()
        => ObjectDisposedException.ThrowIf(_disposed, this);

    // The single place UIA failures become typed: pattern-unsupported surfaces as
    // invalidOperationSlug (a dialog whose structure no adapter handles, for dialog acts;
    // act-failed for window acts), anything else (COM faults, element death mid-act) as act-failed.
    private static void Act(Action act, string invalidOperationSlug = "unsupported-dialog")
    {
        try
        {
            act();
        }
        catch (DriverException)
        {
            throw;
        }
        catch (InvalidOperationException ex)
        {
            throw new DriverException(invalidOperationSlug, ex.Message);
        }
        catch (Exception ex)
        {
            throw new DriverException("act-failed", $"the action failed: {ex.GetType().Name}");
        }
    }

    private IDisposable AcquireMutex()
    {
        // Cooperative serialization across xamlmcp processes on one desktop.
        var mutex = new Mutex(false, @"Local\xamlmcp-driver");
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(2)))
            {
                mutex.Dispose();
                throw new DriverException("driver-busy", "another driver action holds the lock");
            }
        }
        catch (AbandonedMutexException)
        {
            // Prior holder crashed; we now own it.
        }

        return new MutexRelease(mutex);
    }

    private static int RequireCoord(int? value, string name)
        => value ?? throw new DriverException("ambiguous-target", $"{name} is required for this action");

    private sealed class MutexRelease(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
        }
    }

    private sealed class OperationScope(DriverService owner) : IDisposable
    {
        private DriverService? _owner = owner;

        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.EndOperation();
    }

    private sealed class Attachment(IProcessLease process) : IDisposable
    {
        private int _references = 1;

        public bool IsAlive() => process.IsAlive();

        public Attachment Retain()
        {
            Interlocked.Increment(ref _references);
            return this;
        }

        public void Dispose()
        {
            if (Interlocked.Decrement(ref _references) == 0)
            {
                process.Dispose();
            }
        }
    }
}
