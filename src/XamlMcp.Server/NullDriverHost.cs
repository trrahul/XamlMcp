using ModelContextProtocol;
using XamlMcp.Driver.Contracts;

namespace XamlMcp.Server;

/// <summary>The driver seam when no driver is available: baseline hooks no-op, tool calls fail typed.</summary>
public sealed class NullDriverHost : IDriverHost
{
    private readonly string _reason;

    public NullDriverHost(string reason)
    {
        _reason = reason;
    }

    public bool Enabled => false;

    public void OnAttached(int pid, DateTime processStartedUtc)
    {
    }

    public void OnDetached()
    {
    }

    public void NoteBaseline()
    {
    }

    public string DialogWait(int? timeoutMs, CancellationToken ct) => throw Unavailable();

    public string DialogAct(string dialogRef, string action, string? path, string? automationId)
        => throw Unavailable();

    public string WindowList() => throw Unavailable();

    public string WindowAct(
        string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm)
        => throw Unavailable();

    private McpException Unavailable() => new($"driver-unavailable: {_reason}");
}
