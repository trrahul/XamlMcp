using XamlMcp.Driver;
using XamlMcp.Driver.Preflight;
using XamlMcp.Driver.Uia;
using XamlMcp.Driver.Win32;

namespace XamlMcp.Driver.Tests;

/// <summary>Scriptable window set; the same instance can be mutated between poll iterations.</summary>
internal sealed class FakeWindowEnumerator : IWindowEnumerator
{
    public List<TopLevelWindow> Windows { get; } = [];
    public HashSet<nint> Alive { get; } = [];
    public int EnumerateCalls { get; private set; }

    /// Every pid EnumerateTopLevel was called with, in call order.
    public List<int> EnumeratedPids { get; } = [];

    /// Per-hwnd owner override; hwnds not listed report DefaultWindowPid (the tests' attach pid).
    public Dictionary<nint, int> WindowPids { get; } = [];

    public int DefaultWindowPid { get; set; } = 1234;

    public (int Left, int Top, int Right, int Bottom) WorkArea { get; set; } = (0, 0, 1920, 1080);

    public IReadOnlyList<TopLevelWindow> EnumerateTopLevel(int pid)
    {
        EnumerateCalls++;
        EnumeratedPids.Add(pid);
        return Windows.ToList();
    }

    public bool IsWindowAlive(nint hwnd) => Alive.Contains(hwnd);

    public int GetWindowPid(nint hwnd) => WindowPids.GetValueOrDefault(hwnd, DefaultWindowPid);

    public (int Left, int Top, int Right, int Bottom) GetWorkArea() => WorkArea;
}

internal sealed class FakeUiaSurface : IUiaSurface
{
    public Dictionary<nint, IUiaNode> Nodes { get; } = [];
    public int DisposeCalls { get; private set; }

    public IUiaNode? FromHwnd(nint hwnd) => Nodes.GetValueOrDefault(hwnd);

    public void Dispose() => DisposeCalls++;
}

internal sealed class FakePreflight(string? result = null) : IDriverPreflight
{
    public int Calls { get; private set; }

    public string? Check(int targetPid)
    {
        Calls++;
        return result;
    }
}

internal sealed class FakeProcessMonitor : IProcessMonitor
{
    public bool Alive { get; set; } = true;
    public bool OpenResult { get; set; } = true;
    public int OpenedPid { get; private set; }
    public Dictionary<int, bool> AliveByPid { get; } = [];

    public IProcessLease? TryOpen(int pid, DateTime processStartedUtc)
    {
        OpenedPid = OpenResult ? pid : 0;
        return OpenResult ? new FakeProcessLease(this, pid) : null;
    }

    private sealed class FakeProcessLease(FakeProcessMonitor owner, int pid) : IProcessLease
    {
        private bool _disposed;

        public bool IsAlive()
            => !_disposed && (owner.AliveByPid.TryGetValue(pid, out var alive) ? alive : owner.Alive);

        public void Dispose() => _disposed = true;
    }
}
