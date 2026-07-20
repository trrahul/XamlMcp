using XamlMcp.Windows.Input;

namespace XamlMcp.WinUI.Tests.Interaction;

internal sealed class FakeWindowsInputNative : IWindowsInputNative
{
    public nint ForegroundRootValue { get; set; }
    public nint PointRootValue { get; set; }
    public uint DefaultProcessId { get; set; } = 1;
    public Dictionary<nint, uint> ProcessIds { get; } = [];
    public Dictionary<nint, nint> Owners { get; } = [];
    public int AcceptedRecords { get; set; } = int.MaxValue;
    public nint AcquiredWindow { get; private set; }
    public int SendCalls { get; private set; }
    public Action<nint>? AfterAcquire { get; set; }
    public Action? AfterSend { get; set; }

    public uint WindowProcessId(nint window)
        => ProcessIds.TryGetValue(window, out var value) ? value : DefaultProcessId;

    public nint OwnerWindow(nint window)
        => Owners.TryGetValue(window, out var owner) ? owner : 0;

    public bool TryGetClientOrigin(nint window, out WindowsInputPoint point)
    {
        _ = window;
        point = default;
        return true;
    }

    public WindowsVirtualScreen GetVirtualScreen()
        => new(-100_000, -100_000, 200_000, 200_000);

    public nint ForegroundRoot() => ForegroundRootValue;

    public nint RootWindowFromPoint(int x, int y)
    {
        _ = x;
        _ = y;
        return PointRootValue;
    }

    public void TryAcquireForeground(nint window)
    {
        AcquiredWindow = window;
        AfterAcquire?.Invoke(window);
    }

    public int Send(IReadOnlyList<WindowsInputRecord> records)
    {
        SendCalls++;
        AfterSend?.Invoke();
        return Math.Min(records.Count, AcceptedRecords);
    }
}
