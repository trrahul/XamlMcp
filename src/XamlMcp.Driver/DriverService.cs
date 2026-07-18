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
    private readonly object _gate = new();

    private int _generation;
    private int _pid;
    private IReadOnlyList<TopLevelWindow> _baseline = [];

    public DriverService(
        IWindowEnumerator windows, IUiaSurface uia, IDriverPreflight preflight,
        IProcessMonitor monitor, DriverOptions options, TimeProvider? time = null)
    {
        _windows = windows;
        _uia = uia;
        _preflight = preflight;
        _monitor = monitor;
        _options = options;
        _time = time ?? TimeProvider.System;
    }

    public bool Enabled => true;

    public void OnAttached(int pid, DateTime processStartedUtc)
    {
        lock (_gate)
        {
            _generation++;
            _pid = pid;
            _baseline = [];
            _monitor.TryOpen(pid, processStartedUtc);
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
            var dialogs = DialogMatcher.FindNewOwnedDialogs(baseline, current);
            var dialog = dialogs.FirstOrDefault(w => w.ClassName == "#32770");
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

            _time.GetUtcNow(); // touch clock (deterministic under fake time)
            Thread.Sleep(_options.PollInterval);
        }
    }

    public string DialogAct(string dialogRef, string action, string? path, string? automationId)
    {
        var hwnd = ResolveRef(dialogRef);
        using var _ = AcquireMutex();
        var node = _uia.FromHwnd(hwnd)
            ?? throw new DriverException("stale-dialog", "the dialog is no longer available");

        switch (action)
        {
            case "set-file-name":
                DialogAdapters.SetFileName(node, PathRoots.Validate(path, _options.FileRoots));
                return DriverJson.Serialize(new DialogActResult(DialogState(hwnd)));
            case "accept":
                DialogAdapters.Accept(node);
                return DriverJson.Serialize(new DialogActResult(DialogState(hwnd)));
            case "cancel":
                DialogAdapters.Cancel(node);
                return DriverJson.Serialize(new DialogActResult(DialogState(hwnd)));
            case "select-button":
                DialogAdapters.InvokeButton(node, automationId
                    ?? throw new DriverException("ambiguous-target", "select-button needs an automationId"));
                return DriverJson.Serialize(new DialogActResult(DialogState(hwnd)));
            default:
                throw new DriverException("unsupported-dialog", $"unknown dialog action '{action}'");
        }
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

    public string WindowAct(
        string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm)
    {
        var hwnd = ResolveRef(windowRef);
        using var _ = AcquireMutex();
        var node = _uia.FromHwnd(hwnd)
            ?? throw new DriverException("stale-dialog", "the window is no longer available");

        switch (action)
        {
            case "activate":
                node.SetFocus();
                break;
            case "move":
                node.Move(RequireCoord(x, "x"), RequireCoord(y, "y"));
                break;
            case "resize":
                node.Resize(RequireCoord(width, "width"), RequireCoord(height, "height"));
                break;
            case "close":
                if (!confirm)
                {
                    throw new DriverException("confirmation-required", "close requires confirm: true");
                }

                return CloseWindow(hwnd, node);
            default:
                throw new DriverException("unsupported-dialog", $"unknown window action '{action}'");
        }

        NativeMethods.GetWindowRect(hwnd, out var rect);
        return DriverJson.Serialize(new WindowActResult(
            "ok", rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top));
    }

    public void Dispose() => _monitor.Release();

    private string CloseWindow(nint hwnd, IUiaNode node)
    {
        var before = _windows.EnumerateTopLevel(_pid);
        node.CloseWindow();
        Thread.Sleep(500);

        if (!_monitor.IsAlive())
        {
            return DriverJson.Serialize(new WindowActResult("target-exited", 0, 0, 0, 0));
        }

        var after = _windows.EnumerateTopLevel(_pid);
        if (DialogMatcher.FindNewOwnedDialogs(before, after).Any(w => w.ClassName == "#32770"))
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
            throw new DriverException("stale-dialog", "no app is attached");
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

    private nint ResolveRef(string reference)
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
            throw new DriverException("stale-dialog", "malformed ref");
        }

        if (refGeneration != generation)
        {
            throw new DriverException("stale-dialog", "ref belongs to a prior attachment generation");
        }

        if (!_monitor.IsAlive() || !_windows.IsWindowAlive(hwnd))
        {
            throw new DriverException("stale-dialog", "the target window or process is gone");
        }

        RequirePreflight(pid);
        return hwnd;
    }

    private IDisposable AcquireMutex()
    {
        // Cooperative serialization across xamlmcp processes on one desktop (design §Concurrency).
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
