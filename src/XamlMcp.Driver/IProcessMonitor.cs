namespace XamlMcp.Driver;

/// <summary>Opens attachment-scoped target-process leases so pid recycling cannot alias a new process.</summary>
public interface IProcessMonitor
{
    /// <summary>Opens the target; null when the pid is gone or its start time disagrees.</summary>
    IProcessLease? TryOpen(int pid, DateTime processStartedUtc);
}

/// <summary>A stable handle to one process identity.</summary>
public interface IProcessLease : IDisposable
{
    bool IsAlive();
}

/// <summary>Process-based monitor that tolerates a start-time skew to guard against pid reuse.</summary>
public sealed class ProcessMonitor : IProcessMonitor
{
    private static readonly TimeSpan s_startTimeTolerance = TimeSpan.FromSeconds(5);

    public IProcessLease? TryOpen(int pid, DateTime processStartedUtc)
    {
        try
        {
            var process = System.Diagnostics.Process.GetProcessById(pid);
            if ((process.StartTime.ToUniversalTime() - processStartedUtc).Duration() > s_startTimeTolerance)
            {
                process.Dispose();
                return null;
            }

            return new ProcessLease(process);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private sealed class ProcessLease(System.Diagnostics.Process process) : IProcessLease
    {
        public bool IsAlive()
        {
            try
            {
                return !process.HasExited;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public void Dispose() => process.Dispose();
    }
}
