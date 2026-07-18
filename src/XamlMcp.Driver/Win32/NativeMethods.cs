using System.Runtime.InteropServices;

namespace XamlMcp.Driver.Win32;

/// P/Invoke declarations for top-level window enumeration (user32.dll).
internal static partial class NativeMethods
{
    internal const uint GW_OWNER = 4;

    internal delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "EnumWindows")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumWindowsNative(nint lpEnumFunc, nint lParam);

    // LibraryImport doesn't marshal delegate parameters, so the function pointer for the callback
    // is obtained manually instead of relying on generator support for WNDENUMPROC.
    internal static bool EnumWindows(EnumWindowsProc callback)
    {
        var functionPointer = Marshal.GetFunctionPointerForDelegate(callback);
        return EnumWindowsNative(functionPointer, 0);
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    internal static partial uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

    [LibraryImport("user32.dll")]
    internal static partial nint GetWindow(nint hWnd, uint uCmd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindowVisible(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindow(nint hWnd);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", SetLastError = true)]
    private static partial int GetClassNameWNative(nint hWnd, nint lpClassName, int nMaxCount);

    // Marshals via an unmanaged buffer instead of char[]/StringBuilder, which LibraryImport
    // doesn't support the way DllImport did.
    internal static string GetClassName(nint hWnd)
    {
        const int bufferChars = 256;
        var buffer = Marshal.AllocHGlobal(bufferChars * sizeof(char));
        try
        {
            var length = GetClassNameWNative(hWnd, buffer, bufferChars);
            return length > 0 ? Marshal.PtrToStringUni(buffer, length) : string.Empty;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
