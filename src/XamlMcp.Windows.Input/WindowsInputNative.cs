using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace XamlMcp.Windows.Input;

/// <summary>Win32 implementation used by the guarded Windows input sender.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsInputNative : IWindowsInputNative
{
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;
    private const uint GaRoot = 2;
    private const uint GwOwner = 4;
    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;
    private const uint MouseEventMove = 0x0001;
    private const uint MouseEventLeftDown = 0x0002;
    private const uint MouseEventLeftUp = 0x0004;
    private const uint MouseEventRightDown = 0x0008;
    private const uint MouseEventRightUp = 0x0010;
    private const uint MouseEventMiddleDown = 0x0020;
    private const uint MouseEventMiddleUp = 0x0040;
    private const uint MouseEventWheel = 0x0800;
    private const uint MouseEventHWheel = 0x1000;
    private const uint MouseEventVirtualDesk = 0x4000;
    private const uint MouseEventAbsolute = 0x8000;
    private const uint KeyEventExtendedKey = 0x0001;
    private const uint KeyEventKeyUp = 0x0002;
    private const uint KeyEventUnicode = 0x0004;

    public static WindowsInputNative Instance { get; } = new();

    private WindowsInputNative()
    {
    }

    public bool TryGetClientOrigin(nint window, out WindowsInputPoint point)
    {
        point = default;
        return ClientToScreen(window, ref point);
    }

    public WindowsVirtualScreen GetVirtualScreen()
        => new(
            GetSystemMetrics(SmXVirtualScreen),
            GetSystemMetrics(SmYVirtualScreen),
            GetSystemMetrics(SmCxVirtualScreen),
            GetSystemMetrics(SmCyVirtualScreen));

    public nint ForegroundRoot() => RootWindow(GetForegroundWindow());

    public nint RootWindowFromPoint(int x, int y)
        => RootWindow(WindowFromPointNative(new WindowsInputPoint { X = x, Y = y }));

    public uint WindowProcessId(nint window)
    {
        _ = GetWindowThreadProcessId(window, out var processId);
        return processId;
    }

    public nint OwnerWindow(nint window) => GetWindow(window, GwOwner);

    public void TryAcquireForeground(nint window)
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

    public int Send(IReadOnlyList<WindowsInputRecord> records)
    {
        var inputs = records.Select(ToNative).ToArray();
        return Send(inputs);
    }

    private static nint RootWindow(nint window)
        => window == 0 ? 0 : GetAncestor(window, GaRoot);

    private static NativeInput ToNative(WindowsInputRecord record)
    {
        var result = new NativeInput();
        if (record.Kind is WindowsInputRecordKind.KeyDown or WindowsInputRecordKind.KeyUp
            or WindowsInputRecordKind.UnicodeDown or WindowsInputRecordKind.UnicodeUp)
        {
            result.Type = InputKeyboard;
            var unicode = record.Kind is WindowsInputRecordKind.UnicodeDown
                or WindowsInputRecordKind.UnicodeUp;
            result.Union.Keyboard = new KeyboardInput
            {
                VirtualKey = unicode ? (ushort)0 : record.Value,
                ScanCode = unicode ? record.Value : (ushort)0,
                Flags = KeyboardFlags(record),
            };
            return result;
        }

        result.Type = InputMouse;
        result.Union.Mouse = new MouseInput
        {
            X = record.NormalizedX,
            Y = record.NormalizedY,
            MouseData = unchecked((uint)record.Data),
            Flags = record.Kind switch
            {
                WindowsInputRecordKind.Move => MouseEventMove
                    | MouseEventAbsolute
                    | MouseEventVirtualDesk,
                WindowsInputRecordKind.LeftDown => MouseEventLeftDown,
                WindowsInputRecordKind.LeftUp => MouseEventLeftUp,
                WindowsInputRecordKind.RightDown => MouseEventRightDown,
                WindowsInputRecordKind.RightUp => MouseEventRightUp,
                WindowsInputRecordKind.MiddleDown => MouseEventMiddleDown,
                WindowsInputRecordKind.MiddleUp => MouseEventMiddleUp,
                WindowsInputRecordKind.VerticalWheel => MouseEventWheel,
                WindowsInputRecordKind.HorizontalWheel => MouseEventHWheel,
                _ => throw new InvalidOperationException("Unknown Windows input record."),
            },
        };
        return result;
    }

    internal static uint KeyboardFlags(WindowsInputRecord record)
    {
        var unicode = record.Kind is WindowsInputRecordKind.UnicodeDown
            or WindowsInputRecordKind.UnicodeUp;
        return (unicode ? KeyEventUnicode : record.Extended ? KeyEventExtendedKey : 0)
            | (record.Kind is WindowsInputRecordKind.KeyUp or WindowsInputRecordKind.UnicodeUp
                ? KeyEventKeyUp
                : 0);
    }

    private static unsafe int Send(NativeInput[] inputs)
    {
        fixed (NativeInput* pointer = inputs)
        {
            return checked((int)SendInputNative((uint)inputs.Length, pointer, sizeof(NativeInput)));
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput
    {
        public uint Type;
        public InputUnion Union;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X;
        public int Y;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial nint GetAncestor(nint window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "WindowFromPoint")]
    private static partial nint WindowFromPointNative(WindowsInputPoint point);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint command);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachThreadInput(
        uint idAttach,
        uint idAttachTo,
        [MarshalAs(UnmanagedType.Bool)] bool attach);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool BringWindowToTop(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint SetActiveWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint SetFocus(nint window);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ClientToScreen(nint window, ref WindowsInputPoint point);

    [LibraryImport("user32.dll", EntryPoint = "SendInput", SetLastError = true)]
    private static unsafe partial uint SendInputNative(
        uint count,
        NativeInput* inputs,
        int size);
}
