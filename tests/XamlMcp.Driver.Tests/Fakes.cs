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

    public IReadOnlyList<TopLevelWindow> EnumerateTopLevel(int pid)
    {
        EnumerateCalls++;
        return Windows.ToList();
    }

    public bool IsWindowAlive(nint hwnd) => Alive.Contains(hwnd);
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
    public bool Opened { get; private set; }
    public bool OpenResult { get; set; } = true;

    public bool TryOpen(int pid, DateTime processStartedUtc)
    {
        Opened = OpenResult;
        return OpenResult;
    }

    public bool IsAlive() => Alive;

    public void Release() => Opened = false;
}
