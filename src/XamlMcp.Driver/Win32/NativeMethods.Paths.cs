using System.Runtime.InteropServices;

namespace XamlMcp.Driver.Win32;

/// Final-path resolution (kernel32) for reparse-safe root validation.
internal static partial class NativeMethods
{
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const uint FileShareAll = 0x1 | 0x2 | 0x4;
    private const uint OpenExisting = 3;
    private static readonly nint s_invalidHandle = -1;

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW",
        StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateFile(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, nint lpSecurityAttributes,
        uint dwCreationDisposition, uint dwFlagsAndAttributes, nint hTemplateFile);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true)]
    private static partial int GetFinalPathNameByHandle(
        nint hFile, nint lpszFilePath, int cchFilePath, uint dwFlags);

    /// The directory's final (reparse-resolved) path, or null when it cannot be resolved.
    internal static string? GetFinalPath(string directory)
    {
        // Zero access rights: FILE_FLAG_BACKUP_SEMANTICS lets a directory handle open without
        // read permission, which is all GetFinalPathNameByHandle needs.
        var handle = CreateFile(
            directory, 0, FileShareAll, 0, OpenExisting, FileFlagBackupSemantics, 0);
        if (handle == s_invalidHandle)
        {
            return null;
        }

        try
        {
            var final = ReadNativeString(1024, (buffer, chars) =>
                GetFinalPathNameByHandle(handle, buffer, chars, 0));
            if (final.Length == 0)
            {
                return null;
            }

            // The API returns the \\?\ (or \\?\UNC\) extended form; give callers the plain one.
            if (final.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
            {
                return @"\\" + final[8..];
            }

            return final.StartsWith(@"\\?\", StringComparison.Ordinal) ? final[4..] : final;
        }
        finally
        {
            CloseHandle(handle);
        }
    }
}
