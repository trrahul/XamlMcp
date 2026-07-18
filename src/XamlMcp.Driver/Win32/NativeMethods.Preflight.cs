using System.Runtime.InteropServices;

namespace XamlMcp.Driver.Win32;

/// Preflight and window-management P/Invoke (kernel32/user32/advapi32).
internal static partial class NativeMethods
{
    internal const uint DesktopReadObjects = 0x0001;
    internal const uint ProcessQueryLimitedInformation = 0x1000;
    internal const uint TokenQuery = 0x0008;
    internal const int TokenIntegrityLevel = 25;
    internal const uint SpiGetWorkArea = 0x0030;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ProcessIdToSessionId(uint dwProcessId, out uint pSessionId);

    // OpenInputDesktop takes no strings, so it has no A/W variant - unlike most user32 exports.
    [LibraryImport("user32.dll", EntryPoint = "OpenInputDesktop", SetLastError = true)]
    internal static partial nint OpenInputDesktop(
        uint dwFlags, [MarshalAs(UnmanagedType.Bool)] bool fInherit, uint dwDesiredAccess);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CloseDesktop(nint hDesktop);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    internal static partial nint OpenProcess(
        uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CloseHandle(nint hObject);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool OpenProcessToken(
        nint processHandle, uint desiredAccess, out nint tokenHandle);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetTokenInformation(
        nint tokenHandle, int tokenInformationClass, nint tokenInformation,
        uint tokenInformationLength, out uint returnLength);

    [LibraryImport("advapi32.dll")]
    internal static partial nint GetSidSubAuthority(nint pSid, uint nSubAuthority);

    [LibraryImport("advapi32.dll")]
    internal static partial nint GetSidSubAuthorityCount(nint pSid);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW", SetLastError = true)]
    private static partial int GetWindowTextWNative(nint hWnd, nint lpString, int nMaxCount);

    internal static string GetWindowText(nint hWnd)
    {
        const int bufferChars = 512;
        var buffer = Marshal.AllocHGlobal(bufferChars * sizeof(char));
        try
        {
            var length = GetWindowTextWNative(hWnd, buffer, bufferChars);
            return length > 0 ? Marshal.PtrToStringUni(buffer, length) : string.Empty;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetWindowRect(nint hWnd, out Rect lpRect);

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SystemParametersInfo(
        uint uiAction, uint uiParam, ref Rect pvParam, uint fWinIni);
}
