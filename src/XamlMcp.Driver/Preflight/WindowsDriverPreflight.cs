using System.Runtime.InteropServices;
using XamlMcp.Driver.Win32;

namespace XamlMcp.Driver.Preflight;

/// <summary>Real Win32 preflight: same session, interactive input desktop, no higher-integrity target.</summary>
public sealed class WindowsDriverPreflight : IDriverPreflight
{
    public string? Check(int targetPid)
    {
        if (!NativeMethods.ProcessIdToSessionId((uint)Environment.ProcessId, out var mySession)
            || !NativeMethods.ProcessIdToSessionId((uint)targetPid, out var targetSession)
            || mySession != targetSession)
        {
            return "different-session";
        }

        var desktop = NativeMethods.OpenInputDesktop(0, false, NativeMethods.DesktopReadObjects);
        if (desktop == 0)
        {
            return "non-interactive-session";
        }

        NativeMethods.CloseDesktop(desktop);

        var mine = GetIntegrityRid(Environment.ProcessId);
        var target = GetIntegrityRid(targetPid);
        // Unreadable target token almost always means a higher-integrity (elevated) process;
        // an unreadable OWN token fails closed too - without a baseline no comparison can admit.
        if (target is null || mine is null || target > mine)
        {
            return "integrity-level-blocked";
        }

        return null;
    }

    private static uint? GetIntegrityRid(int pid)
    {
        var process = NativeMethods.OpenProcess(
            NativeMethods.ProcessQueryLimitedInformation, false, (uint)pid);
        if (process == 0)
        {
            return null;
        }

        try
        {
            if (!NativeMethods.OpenProcessToken(process, NativeMethods.TokenQuery, out var token))
            {
                return null;
            }

            try
            {
                NativeMethods.GetTokenInformation(
                    token, NativeMethods.TokenIntegrityLevel, 0, 0, out var needed);
                if (needed == 0)
                {
                    return null;
                }

                var buffer = Marshal.AllocHGlobal((int)needed);
                try
                {
                    if (!NativeMethods.GetTokenInformation(
                            token, NativeMethods.TokenIntegrityLevel, buffer, needed, out _))
                    {
                        return null;
                    }

                    // TOKEN_MANDATORY_LABEL.Label.Sid is the first pointer in the struct;
                    // the integrity RID is the SID's last subauthority.
                    var sid = Marshal.ReadIntPtr(buffer);
                    var count = Marshal.ReadByte(NativeMethods.GetSidSubAuthorityCount(sid));
                    if (count == 0)
                    {
                        return null;
                    }

                    return (uint)Marshal.ReadInt32(
                        NativeMethods.GetSidSubAuthority(sid, (uint)(count - 1)));
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            finally
            {
                NativeMethods.CloseHandle(token);
            }
        }
        finally
        {
            NativeMethods.CloseHandle(process);
        }
    }
}
