using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Windows.Input;
using Xunit;

namespace XamlMcp.WinUI.Tests.Interaction;

public sealed class WindowsInputSenderTests
{
    [Fact]
    public void EnsureForeground_Should_Acquire_And_Recheck_The_Exact_Owner()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)20,
        };
        native.AfterAcquire = window => native.ForegroundRootValue = window;

        new WindowsInputSender(native).EnsureForeground((nint)10);

        Assert.Equal((nint)10, native.AcquiredWindow);
        Assert.Equal((nint)10, native.ForegroundRootValue);
    }

    [Fact]
    public void EnsureForeground_Should_Reject_A_Same_Process_Sibling_After_Acquisition()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)20,
        };

        var error = Assert.Throws<InspectorRpcException>(
            () => new WindowsInputSender(native).EnsureForeground((nint)10));

        Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
        Assert.Equal((nint)10, native.AcquiredWindow);
    }

    [Fact]
    public void Send_Should_Reject_A_Foreign_Window_At_The_Pointer_Point()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)10,
            PointRootValue = (nint)20,
        };
        var plan = new WindowsInputPlan(
            [new WindowsInputRecord(WindowsInputRecordKind.Move)],
            ScreenX: 100,
            ScreenY: 200);

        var error = Assert.Throws<InspectorRpcException>(() =>
            new WindowsInputSender(native).Send((nint)10, plan, CancellationToken.None));

        Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
        Assert.Equal(0, native.SendCalls);
    }

    [Fact]
    public void Send_Should_Classify_Partial_Acceptance_As_Indeterminate()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)10,
            PointRootValue = (nint)10,
            AcceptedRecords = 1,
        };
        var plan = new WindowsInputPlan(
            [
                new WindowsInputRecord(WindowsInputRecordKind.LeftDown),
                new WindowsInputRecord(WindowsInputRecordKind.LeftUp),
            ],
            ScreenX: 100,
            ScreenY: 200);

        var error = Assert.Throws<InspectorRpcException>(() =>
            new WindowsInputSender(native).Send((nint)10, plan, CancellationToken.None));

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, error.Code);
    }

    [Fact]
    public void Send_Should_Preserve_Cancellation_Before_Any_Records_Are_Sent()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)10,
            PointRootValue = (nint)10,
        };
        var plan = new WindowsInputPlan(
            [new WindowsInputRecord(WindowsInputRecordKind.KeyDown, Value: 0x41)],
            ScreenX: null,
            ScreenY: null);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            new WindowsInputSender(native).Send((nint)10, plan, cancellation.Token));

        Assert.Equal(0, native.SendCalls);
    }

    [Fact]
    public void Send_Should_Classify_Cancellation_After_Accepted_Records_As_Indeterminate()
    {
        using var cancellation = new CancellationTokenSource();
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)10,
            PointRootValue = (nint)10,
            AfterSend = cancellation.Cancel,
        };
        var plan = new WindowsInputPlan(
            [new WindowsInputRecord(WindowsInputRecordKind.KeyDown, Value: 0x41)],
            ScreenX: null,
            ScreenY: null);

        var error = Assert.Throws<InspectorRpcException>(() =>
            new WindowsInputSender(native).Send((nint)10, plan, cancellation.Token));

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, error.Code);
        Assert.Equal(1, native.SendCalls);
    }

    private sealed class FakeWindowsInputNative : IWindowsInputNative
    {
        public nint ForegroundRootValue { get; set; }
        public nint PointRootValue { get; set; }
        public int AcceptedRecords { get; set; } = int.MaxValue;
        public nint AcquiredWindow { get; private set; }
        public int SendCalls { get; private set; }
        public Action<nint>? AfterAcquire { get; set; }
        public Action? AfterSend { get; set; }

        public bool TryGetClientOrigin(nint window, out WindowsInputPoint point)
        {
            _ = window;
            point = default;
            return true;
        }

        public WindowsVirtualScreen GetVirtualScreen()
            => new(0, 0, 1920, 1080);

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
}
