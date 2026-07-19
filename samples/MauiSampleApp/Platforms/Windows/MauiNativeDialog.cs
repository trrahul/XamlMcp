using System.Runtime.InteropServices;
using Microsoft.Maui.Platform;
using Window = Microsoft.UI.Xaml.Window;

namespace MauiSampleApp;

internal static class MauiNativeDialog
{
    public static Task<string> OpenAsync()
    {
        var platformWindow = Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView
            as Window ?? throw new InvalidOperationException("The MAUI window is unavailable.");
        var hwnd = platformWindow.GetWindowHandle();
        return Task.Run(() => Open(hwnd));
    }

    private static string Open(nint owner)
    {
        const int capacity = 32_768;
        var fileName = Marshal.AllocHGlobal(capacity * sizeof(char));
        try
        {
            Marshal.Copy(new byte[capacity * sizeof(char)], 0, fileName, capacity * sizeof(char));
            var dialog = new OpenFileName
            {
                StructSize = (uint)Marshal.SizeOf<OpenFileName>(),
                Owner = owner,
                Filter = "All files\0*.*\0\0",
                File = fileName,
                MaxFile = capacity,
                Title = "XamlMcp MAUI fixture picker",
                Flags = 0x0008_0000u | 0x0000_0008u,
            };
            return GetOpenFileName(ref dialog)
                ? Marshal.PtrToStringUni(fileName) ?? "Dialog selected"
                : $"Dialog cancelled: {CommDlgExtendedError()}";
        }
        finally { Marshal.FreeHGlobal(fileName); }
    }

    [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", CharSet = CharSet.Unicode,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetOpenFileName(ref OpenFileName dialog);

    [DllImport("comdlg32.dll")]
    private static extern uint CommDlgExtendedError();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenFileName
    {
        public uint StructSize;
        public nint Owner;
        public nint Instance;
        public string? Filter;
        public nint CustomFilter;
        public uint MaxCustomFilter;
        public uint FilterIndex;
        public nint File;
        public uint MaxFile;
        public nint FileTitle;
        public uint MaxFileTitle;
        public string? InitialDirectory;
        public string? Title;
        public uint Flags;
        public ushort FileOffset;
        public ushort FileExtension;
        public string? DefaultExtension;
        public nint CustomData;
        public nint Hook;
        public string? TemplateName;
        public nint Reserved;
        public uint ReservedValue;
        public uint ReservedValue2;
    }
}
