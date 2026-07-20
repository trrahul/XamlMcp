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

        CreateSender(native).EnsureForeground((nint)10);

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
            () => CreateSender(native).EnsureForeground((nint)10));

        Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
        Assert.Equal((nint)10, native.AcquiredWindow);
    }

    [Fact]
    public void EnsureForeground_Should_Accept_An_Owned_Same_Process_Popup()
    {
        var native = new FakeWindowsInputNative { ForegroundRootValue = (nint)20 };
        native.Owners[(nint)20] = (nint)10;

        CreateSender(native).EnsureForeground((nint)10);

        Assert.Equal(0, native.AcquiredWindow);
    }

    [Fact]
    public void EnsureForeground_Should_Reject_A_Registered_Secondary_Window_Owned_By_The_Target()
    {
        var native = new FakeWindowsInputNative { ForegroundRootValue = (nint)20 };
        native.Owners[(nint)20] = (nint)10;
        var registeredWindows = new HashSet<nint> { (nint)10, (nint)20 };

        var error = Assert.Throws<InspectorRpcException>(() =>
            new WindowsInputSender(native, registeredWindows.Contains).EnsureForeground((nint)10));

        Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
        Assert.Equal((nint)10, native.AcquiredWindow);
    }

    [Fact]
    public void Send_Should_Accept_An_Owned_Same_Process_Popup_At_The_Point()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)20,
            PointRootValue = (nint)20,
        };
        native.Owners[(nint)20] = (nint)10;
        var plan = new WindowsInputPlan(
            [new WindowsInputRecord(WindowsInputRecordKind.Move)],
            100,
            200);

        CreateSender(native).Send((nint)10, plan, CancellationToken.None);

        Assert.Equal(1, native.SendCalls);
    }

    [Fact]
    public void Send_Should_Reject_A_Registered_Secondary_Window_Owned_By_The_Target()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)10,
            PointRootValue = (nint)20,
        };
        native.Owners[(nint)20] = (nint)10;
        var registeredWindows = new HashSet<nint> { (nint)10, (nint)20 };

        var error = Assert.Throws<InspectorRpcException>(() =>
            new WindowsInputSender(native, registeredWindows.Contains)
                .Send((nint)10, CreateMovePlan(), CancellationToken.None));

        Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
        Assert.Equal(0, native.SendCalls);
    }

    [Fact]
    public void Send_Should_Reject_An_Owner_Chain_That_Crosses_A_Registered_Secondary_Window()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)10,
            PointRootValue = (nint)20,
        };
        native.Owners[(nint)20] = (nint)30;
        native.Owners[(nint)30] = (nint)10;
        var registeredWindows = new HashSet<nint> { (nint)10, (nint)30 };

        var error = Assert.Throws<InspectorRpcException>(() =>
            new WindowsInputSender(native, registeredWindows.Contains)
                .Send((nint)10, CreateMovePlan(), CancellationToken.None));

        Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
        Assert.Equal(0, native.SendCalls);
    }

    [Fact]
    public void Send_Should_Reject_An_Unowned_Same_Process_Sibling_At_The_Pointer_Point()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)10,
            PointRootValue = (nint)20,
        };

        var error = Assert.Throws<InspectorRpcException>(() =>
            CreateSender(native).Send((nint)10, CreateMovePlan(), CancellationToken.None));

        Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
        Assert.Equal(0, native.SendCalls);
    }

    [Fact]
    public void Send_Should_Reject_A_Foreign_Process_Owned_Popup_At_The_Pointer_Point()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)10,
            PointRootValue = (nint)20,
        };
        native.Owners[(nint)20] = (nint)10;
        native.ProcessIds[(nint)20] = 2;

        var error = Assert.Throws<InspectorRpcException>(() =>
            CreateSender(native).Send((nint)10, CreateMovePlan(), CancellationToken.None));

        Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
        Assert.Equal(0, native.SendCalls);
    }

    [Fact]
    public void Send_Should_Reject_An_Owner_Cycle_At_The_Pointer_Point()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)10,
            PointRootValue = (nint)20,
        };
        native.Owners[(nint)20] = (nint)30;
        native.Owners[(nint)30] = (nint)20;

        var error = Assert.Throws<InspectorRpcException>(() =>
            CreateSender(native).Send((nint)10, CreateMovePlan(), CancellationToken.None));

        Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
        Assert.Equal(0, native.SendCalls);
    }

    [Fact]
    public void Send_Should_Reject_A_Popup_That_Requires_Thirty_Three_Owner_Hops()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)10,
            PointRootValue = (nint)20,
        };
        for (var window = 20; window < 52; window++)
        {
            native.Owners[(nint)window] = (nint)(window + 1);
        }
        native.Owners[(nint)52] = (nint)10;

        var error = Assert.Throws<InspectorRpcException>(() =>
            CreateSender(native).Send((nint)10, CreateMovePlan(), CancellationToken.None));

        Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
        Assert.Equal(0, native.SendCalls);
    }

    [Fact]
    public void Send_Should_Accept_A_Popup_That_Reaches_The_Target_In_Exactly_Thirty_Two_Owner_Hops()
    {
        var native = new FakeWindowsInputNative
        {
            ForegroundRootValue = (nint)10,
            PointRootValue = (nint)20,
        };
        for (var window = 20; window < 51; window++)
        {
            native.Owners[(nint)window] = (nint)(window + 1);
        }
        native.Owners[(nint)51] = (nint)10;

        CreateSender(native).Send((nint)10, CreateMovePlan(), CancellationToken.None);

        Assert.Equal(1, native.SendCalls);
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
            CreateSender(native).Send((nint)10, plan, CancellationToken.None));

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
            CreateSender(native).Send((nint)10, plan, CancellationToken.None));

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
            CreateSender(native).Send((nint)10, plan, cancellation.Token));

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
            CreateSender(native).Send((nint)10, plan, cancellation.Token));

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, error.Code);
        Assert.Equal(1, native.SendCalls);
    }

    private static WindowsInputPlan CreateMovePlan()
        => new(
            [new WindowsInputRecord(WindowsInputRecordKind.Move)],
            ScreenX: 100,
            ScreenY: 200);

    private static WindowsInputSender CreateSender(FakeWindowsInputNative native)
        => new(native, window => window == (nint)10);

}
