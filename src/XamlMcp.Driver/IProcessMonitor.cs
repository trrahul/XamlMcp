namespace XamlMcp.Driver;

/// <summary>Holds the attached target process so pid recycling cannot alias a new process.</summary>
public interface IProcessMonitor
{
    /// <summary>Opens the target; false when the pid is gone or its start time disagrees.</summary>
    bool TryOpen(int pid, DateTime processStartedUtc);

    bool IsAlive();

    void Release();
}

/// <summary>System.Diagnostics-based monitor; start-time tolerance mirrors AppCatalog's liveness probe.</summary>
public sealed class ProcessMonitor : IProcessMonitor
{
    private static readonly TimeSpan s_startTimeTolerance = TimeSpan.FromSeconds(5);
    private System.Diagnostics.Process? _process;

    public bool TryOpen(int pid, DateTime processStartedUtc)
    {
        Release();
        try
        {
            var process = System.Diagnostics.Process.GetProcessById(pid);
            if ((process.StartTime.ToUniversalTime() - processStartedUtc).Duration() > s_startTimeTolerance)
            {
                process.Dispose();
                return false;
            }

            _process = process;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public bool IsAlive()
    {
        try
        {
            return _process is { HasExited: false };
        }
        catch (Exception)
        {
            return false;
        }
    }

    public void Release()
    {
        _process?.Dispose();
        _process = null;
    }
}
