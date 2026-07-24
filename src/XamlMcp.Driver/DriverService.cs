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
        lock (_gate)
        {
            _generation++;
            _baseline = [];
            // A failed open (pid gone, or start time disagreeing = recycled pid) leaves the
            // driver detached: identity could not be pinned, so no ref may ever be minted.
            _pid = _monitor.TryOpen(pid, processStartedUtc) ? pid : 0;
        }
    }

    public void OnDetached()
    {
        lock (_gate)
        {
            _generation++;
            _pid = 0;
            _baseline = [];
            _monitor.Release();
        }
    }

    public void NoteBaseline()
    {
        lock (_gate)
        {
            if (_pid != 0)
            {
                _baseline = _windows.EnumerateTopLevel(_pid);
            }
        }
    }

    public string DialogWait(int? timeoutMs, CancellationToken ct)
    {
        int pid, generation;
        IReadOnlyList<TopLevelWindow> baseline;
        lock (_gate)
        {
            RequireAttached();
            pid = _pid;
            generation = _generation;
            baseline = _baseline;
        }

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
                return DriverJson.Serialize(
                    new DialogWaitResult(MakeRef(generation, dialog.Hwnd), description));
            }

            if (_time.GetUtcNow() >= deadline)
            {
                throw new DriverException("no-dialog", "no owned native dialog appeared before the timeout");
            }

            _delay(_options.PollInterval);
        }
    }

    public string DialogAct(string dialogRef, string action, string? path, string? automationId)
    {
        var (hwnd, generation, _) = ResolveRef(dialogRef);
        using var _ = AcquireMutex();
        RequireGeneration(generation);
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

        return DriverJson.Serialize(new DialogActResult(DialogState(hwnd)));
    }

    public string WindowList()
    {
        int pid, generation;
        lock (_gate)
        {
            RequireAttached();
            pid = _pid;
            generation = _generation;
        }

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

        return DriverJson.Serialize(infos);
    }

    // Move keeps at least this much of the window inside the work area.
    private const int MinVisibleEdge = 100;

    public string WindowAct(
        string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm)
    {
        var (hwnd, generation, pid) = ResolveRef(windowRef);
        using var _ = AcquireMutex();
        RequireGeneration(generation);
        var node = _uia.FromHwnd(hwnd)
            ?? throw new DriverException("stale-ref", "the window is no longer available");

        if (action == "close")
        {
            if (!confirm)
            {
                throw new DriverException("confirmation-required", "close requires confirm: true");
            }

            return CloseWindow(hwnd, node, pid);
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
        return DriverJson.Serialize(new WindowActResult(
            "ok", rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top));
    }

    public void Dispose()
    {
        _monitor.Release();
        _uia.Dispose();
    }

    private string CloseWindow(nint hwnd, IUiaNode node, int pid)
    {
        var before = _windows.EnumerateTopLevel(pid);
        Act(node.CloseWindow, invalidOperationSlug: "act-failed");
        _delay(_options.CloseSettleDelay);

        if (!_monitor.IsAlive())
        {
            return DriverJson.Serialize(new WindowActResult("target-exited", 0, 0, 0, 0));
        }

        var after = _windows.EnumerateTopLevel(pid);
        if (DialogMatcher.FindNewOwnedNativeDialogs(before, after).Count > 0)
        {
            return DriverJson.Serialize(new WindowActResult("confirmation-dialog-opened", 0, 0, 0, 0));
        }

        var state = _windows.IsWindowAlive(hwnd) ? "still-open" : "closed";
        return DriverJson.Serialize(new WindowActResult(state, 0, 0, 0, 0));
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

    private (nint Hwnd, int Generation, int Pid) ResolveRef(string reference)
    {
        int pid, generation;
        lock (_gate)
        {
            RequireAttached();
            pid = _pid;
            generation = _generation;
        }

        var dash = reference.IndexOf('-');
        if (dash <= 1 || reference[0] != 'd'
            || !int.TryParse(reference.AsSpan(1, dash - 1), out var refGeneration)
            || !nint.TryParse(reference.AsSpan(dash + 1), out var hwnd))
        {
            throw new DriverException("stale-ref", "malformed ref");
        }

        if (refGeneration != generation)
        {
            throw new DriverException("stale-ref", "ref belongs to a prior attachment generation");
        }

        if (!_monitor.IsAlive() || !_windows.IsWindowAlive(hwnd))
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
        return (hwnd, generation, pid);
    }

    // Re-checked after AcquireMutex: a detach/re-attach may slip between ref validation and the
    // UIA act, and the act must not run against a prior attachment's window.
    private void RequireGeneration(int generation)
    {
        lock (_gate)
        {
            if (_generation != generation)
            {
                throw new DriverException("stale-ref", "ref belongs to a prior attachment generation");
            }
        }
    }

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
}
