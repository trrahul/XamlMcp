using System.ComponentModel;
using System.Runtime.InteropServices;

namespace XamlMcp.WinUI.Tests.Live;

/// <summary>A topmost HWND owned by the test process for live pointer-destination rejection.</summary>
internal sealed class ForeignOverlayWindow : IDisposable
{
    private const uint WsPopup = 0x80000000;
    private const uint WsVisible = 0x10000000;
    private const uint WsExTopmost = 0x00000008;
    private const uint WsExToolWindow = 0x00000080;
    private const uint WsExNoActivate = 0x08000000;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private static readonly nint HwndTopmost = new(-1);

    private readonly Thread _thread;
    private readonly ManualResetEventSlim _stop;
    private int _disposed;

    private ForeignOverlayWindow(nint hwnd, Thread thread, ManualResetEventSlim stop)
    {
        Hwnd = hwnd;
        _thread = thread;
        _stop = stop;
    }

    public nint Hwnd { get; }

    public static ForeignOverlayWindow CoverClientPoint(
        nint hostHwnd,
        double clientDipX,
        double clientDipY)
    {
        if (hostHwnd == 0)
        {
            throw new InvalidOperationException("The WinUI host has no main HWND.");
        }

        var dpi = GetDpiForWindow(hostHwnd);
        if (dpi == 0)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GetDpiForWindow failed.");
        }
        var scale = dpi / 96d;
        var point = new NativePoint
        {
            X = checked((int)Math.Round(clientDipX * scale)),
            Y = checked((int)Math.Round(clientDipY * scale)),
        };
        if (!ClientToScreen(hostHwnd, ref point))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "ClientToScreen failed.");
        }

        var ready = new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stop = new ManualResetEventSlim();
        var thread = new Thread(() => RunOverlay(point, ready, stop))
        {
            IsBackground = true,
            Name = "XamlMcp foreign overlay",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        try
        {
            var hwnd = ready.Task.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            return new ForeignOverlayWindow(hwnd, thread, stop);
        }
        catch
        {
            stop.Set();
            thread.Join(TimeSpan.FromSeconds(2));
            stop.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) { return; }
        _stop.Set();
        if (!_thread.Join(TimeSpan.FromSeconds(5)))
        {
            throw new TimeoutException("The foreign overlay thread did not stop.");
        }
        _stop.Dispose();
    }

    private static void RunOverlay(
        NativePoint point,
        TaskCompletionSource<nint> ready,
        ManualResetEventSlim stop)
    {
        nint hwnd = 0;
        try
        {
            hwnd = CreateWindowEx(
                WsExTopmost | WsExToolWindow | WsExNoActivate,
                "STATIC",
                "XamlMcp overlay",
                WsPopup | WsVisible,
                point.X - 4,
                point.Y - 4,
                64,
                64,
                0,
                0,
                0,
                0);
            if (hwnd == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateWindowEx failed.");
            }
            if (!SetWindowPos(
                    hwnd,
                    HwndTopmost,
                    point.X - 4,
                    point.Y - 4,
                    64,
                    64,
                    SwpNoActivate | SwpShowWindow))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "SetWindowPos failed.");
            }

            ready.TrySetResult(hwnd);
            stop.Wait();
        }
        catch (Exception exception)
        {
            ready.TrySetException(exception);
        }
        finally
        {
            if (hwnd != 0) { _ = DestroyWindow(hwnd); }
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(nint hwnd, ref NativePoint point);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode,
        SetLastError = true)]
    private static extern nint CreateWindowEx(
        uint extendedStyle,
        string className,
        string? windowName,
        uint style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        nint parameter);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        nint hwnd,
        nint insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint hwnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }
}
