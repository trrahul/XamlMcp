using System.Runtime.InteropServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Window = Microsoft.UI.Xaml.Window;
using Point = Windows.Foundation.Point;

namespace XamlMcp.Maui.Platforms.Windows;

/// <summary>Injects process-foreground raw mouse and keyboard records through Win32 SendInput.</summary>
internal sealed partial class WindowsMauiInputBackend(
    WindowsMauiWindowRegistry windows,
    WindowsMauiPlatformJournal journal) : IMauiInputBackend
{
    public bool SupportsRaw => true;
    public string Mechanism => "raw";

    public Task<InputResult> SendAsync(
        MauiPlatformViewLease? target,
        InputRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var (window, hwnd, root, element) = Resolve(target);
        if (!root.DispatcherQueue.HasThreadAccess)
        {
            throw Unsupported("raw input is not running on the owning MAUI dispatcher");
        }
        if (target is not null) { target.EnsureCurrent(); }

        var origin = new NativeMethods.Point();
        if (!NativeMethods.ClientToScreen(hwnd, ref origin))
        {
            throw Cannot("the owning MAUI window has no client-screen transform");
        }
        var scale = root.XamlRoot?.RasterizationScale ?? 0;
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw Invalid("the owning MAUI window has no valid rasterization scale");
        }
        var screen = new WindowsVirtualScreen(
            NativeMethods.GetSystemMetrics(NativeMethods.SmXVirtualScreen),
            NativeMethods.GetSystemMetrics(NativeMethods.SmYVirtualScreen),
            NativeMethods.GetSystemMetrics(NativeMethods.SmCxVirtualScreen),
            NativeMethods.GetSystemMetrics(NativeMethods.SmCyVirtualScreen));

        WindowsInputTarget? inputTarget = null;
        var translated = request;
        if (element is not null)
        {
            var point = element.TransformToVisual(root).TransformPoint(new Point());
            inputTarget = new WindowsInputTarget(
                origin.X + point.X * scale,
                origin.Y + point.Y * scale,
                element.ActualWidth * scale,
                element.ActualHeight * scale);
        }
        if (request.X is { } x)
        {
            translated = translated with { X = origin.X + x * scale };
        }
        if (request.Y is { } y)
        {
            translated = translated with { Y = origin.Y + y * scale };
        }
        var plan = WindowsMauiInputPlanner.Plan(translated, inputTarget, screen);
        cancellationToken.ThrowIfCancellationRequested();
        if (!NativeMethods.OwnsForeground())
        {
            NativeMethods.TryAcquireForeground(hwnd);
            if (!NativeMethods.OwnsForeground())
            {
                throw Cannot("Windows did not grant foreground ownership to the MAUI window");
            }
        }
        if (target is not null) { target.EnsureCurrent(); }

        var records = plan.Records.Select(ToNative).ToArray();
        var sent = NativeMethods.Send(records);
        if (sent != records.Length)
        {
            if (sent > 0)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.OutcomeIndeterminate,
                    "Windows accepted only part of the raw input sequence; its outcome is indeterminate.");
            }
            throw Cannot("Windows rejected the raw input sequence");
        }
        journal.Record("raw-input", "/windows/input");
        if (cancellationToken.IsCancellationRequested)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.OutcomeIndeterminate,
                "Raw input was sent before cancellation; its outcome is indeterminate.");
        }
        var logical = target?.LogicalElement;
        var name = logical is Element mauiElement ? mauiElement.AutomationId : null;
        _ = window;
        return Task.FromResult(new InputResult(
            Mechanism,
            request.Kind,
            logical?.GetType().Name,
            string.IsNullOrWhiteSpace(name) ? null : name));
    }

    private (Window Window, nint Hwnd, FrameworkElement Root, FrameworkElement? Element)
        Resolve(MauiPlatformViewLease? target)
    {
        if (target is not null)
        {
            target.EnsureCurrent();
            var owner = target.Owner as WindowsMauiViewOwner
                ?? throw Unsupported("the MAUI target has no Windows owner");
            var element = target.PlatformView as FrameworkElement
                ?? throw Unsupported("the MAUI target is not a WinUI FrameworkElement");
            var root = owner.Window.Content as FrameworkElement
                ?? throw Unsupported("the owning MAUI window has no root");
            return (owner.Window, owner.Hwnd, root, element);
        }
        var window = windows.PrimaryWindow();
        var rootElement = window.Content as FrameworkElement
            ?? throw Unsupported("the primary MAUI window has no root");
        nint hwnd;
        try { hwnd = Microsoft.Maui.Platform.WindowExtensions.GetWindowHandle(window); }
        catch (Exception) { throw Unsupported("the primary MAUI window has no HWND"); }
        return (window, hwnd, rootElement, null);
    }

    private static NativeMethods.Input ToNative(WindowsInputRecord record)
    {
        var result = new NativeMethods.Input();
        if (record.Kind is WindowsInputRecordKind.KeyDown or WindowsInputRecordKind.KeyUp
            or WindowsInputRecordKind.UnicodeDown or WindowsInputRecordKind.UnicodeUp)
        {
            result.Type = NativeMethods.InputKeyboard;
            var unicode = record.Kind is WindowsInputRecordKind.UnicodeDown or WindowsInputRecordKind.UnicodeUp;
            result.Union.Keyboard = new NativeMethods.KeyboardInput
            {
                VirtualKey = unicode ? (ushort)0 : record.Value,
                ScanCode = unicode ? record.Value : (ushort)0,
                Flags = (unicode ? NativeMethods.KeyEventUnicode : 0)
                    | (record.Kind is WindowsInputRecordKind.KeyUp or WindowsInputRecordKind.UnicodeUp
                        ? NativeMethods.KeyEventKeyUp : 0),
            };
            return result;
        }
        result.Type = NativeMethods.InputMouse;
        var flags = record.Kind switch
        {
            WindowsInputRecordKind.Move => NativeMethods.MouseEventMove
                | NativeMethods.MouseEventAbsolute | NativeMethods.MouseEventVirtualDesk,
            WindowsInputRecordKind.LeftDown => NativeMethods.MouseEventLeftDown,
            WindowsInputRecordKind.LeftUp => NativeMethods.MouseEventLeftUp,
            WindowsInputRecordKind.RightDown => NativeMethods.MouseEventRightDown,
            WindowsInputRecordKind.RightUp => NativeMethods.MouseEventRightUp,
            WindowsInputRecordKind.MiddleDown => NativeMethods.MouseEventMiddleDown,
            WindowsInputRecordKind.MiddleUp => NativeMethods.MouseEventMiddleUp,
            WindowsInputRecordKind.VerticalWheel => NativeMethods.MouseEventWheel,
            WindowsInputRecordKind.HorizontalWheel => NativeMethods.MouseEventHWheel,
            _ => throw new InvalidOperationException("Unknown Windows input record."),
        };
        result.Union.Mouse = new NativeMethods.MouseInput
        {
            X = record.NormalizedX,
            Y = record.NormalizedY,
            MouseData = unchecked((uint)record.Data),
            Flags = flags,
        };
        return result;
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
    private static InspectorRpcException Unsupported(string message)
        => new(InspectorErrorCode.UnsupportedCapability, message);
    private static InspectorRpcException Cannot(string message)
        => new(InspectorErrorCode.CannotExecute, message);

    private static partial class NativeMethods
    {
        internal const int SmXVirtualScreen = 76;
        internal const int SmYVirtualScreen = 77;
        internal const int SmCxVirtualScreen = 78;
        internal const int SmCyVirtualScreen = 79;
        internal const uint InputMouse = 0;
        internal const uint InputKeyboard = 1;
        internal const uint MouseEventMove = 0x0001;
        internal const uint MouseEventLeftDown = 0x0002;
        internal const uint MouseEventLeftUp = 0x0004;
        internal const uint MouseEventRightDown = 0x0008;
        internal const uint MouseEventRightUp = 0x0010;
        internal const uint MouseEventMiddleDown = 0x0020;
        internal const uint MouseEventMiddleUp = 0x0040;
        internal const uint MouseEventWheel = 0x0800;
        internal const uint MouseEventHWheel = 0x1000;
        internal const uint MouseEventVirtualDesk = 0x4000;
        internal const uint MouseEventAbsolute = 0x8000;
        internal const uint KeyEventKeyUp = 0x0002;
        internal const uint KeyEventUnicode = 0x0004;

        [StructLayout(LayoutKind.Sequential)]
        internal struct Input
        {
            public uint Type;
            public InputUnion Union;
        }

        [StructLayout(LayoutKind.Explicit)]
        internal struct InputUnion
        {
            [FieldOffset(0)] public MouseInput Mouse;
            [FieldOffset(0)] public KeyboardInput Keyboard;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MouseInput
        {
            public int X;
            public int Y;
            public uint MouseData;
            public uint Flags;
            public uint Time;
            public nint ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct KeyboardInput
        {
            public ushort VirtualKey;
            public ushort ScanCode;
            public uint Flags;
            public uint Time;
            public nint ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Point
        {
            public int X;
            public int Y;
        }

        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool SetForegroundWindow(nint window);

        [LibraryImport("user32.dll")]
        internal static partial nint GetForegroundWindow();

        [LibraryImport("user32.dll")]
        internal static partial uint GetWindowThreadProcessId(nint window, out uint processId);

        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool attach);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool BringWindowToTop(nint window);

        [LibraryImport("user32.dll")]
        internal static partial nint SetActiveWindow(nint window);

        [LibraryImport("user32.dll")]
        internal static partial nint SetFocus(nint window);

        [LibraryImport("kernel32.dll")]
        internal static partial uint GetCurrentThreadId();

        [LibraryImport("user32.dll")]
        internal static partial int GetSystemMetrics(int index);

        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool ClientToScreen(nint window, ref Point point);

        [LibraryImport("user32.dll", EntryPoint = "SendInput", SetLastError = true)]
        private static unsafe partial uint SendInputNative(uint count, Input* inputs, int size);

        internal static unsafe int Send(Input[] inputs)
        {
            fixed (Input* pointer = inputs)
            {
                return checked((int)SendInputNative((uint)inputs.Length, pointer, sizeof(Input)));
            }
        }

        internal static bool OwnsForeground()
        {
            var foreground = GetForegroundWindow();
            if (foreground == 0) { return false; }
            _ = GetWindowThreadProcessId(foreground, out var processId);
            return processId == (uint)Environment.ProcessId;
        }

        internal static void TryAcquireForeground(nint window)
        {
            var foreground = GetForegroundWindow();
            var foregroundThread = foreground == 0
                ? 0
                : GetWindowThreadProcessId(foreground, out _);
            var currentThread = GetCurrentThreadId();
            var attached = foregroundThread != 0 && foregroundThread != currentThread
                && AttachThreadInput(currentThread, foregroundThread, true);
            try
            {
                _ = BringWindowToTop(window);
                _ = SetActiveWindow(window);
                _ = SetFocus(window);
                _ = SetForegroundWindow(window);
            }
            finally
            {
                if (attached)
                {
                    _ = AttachThreadInput(currentThread, foregroundThread, false);
                }
            }
        }
    }
}
