using ModelContextProtocol;
using XamlMcp.Driver.Contracts;

namespace XamlMcp.Server;

/// <summary>The driver seam when no driver is available: baseline hooks no-op, tool calls fail typed.</summary>
public sealed class NullDriverHost : IDriverHost
{
    private readonly string _reason;

    /// <summary>Creates the null host; <paramref name="reason"/> is echoed in every tool error.</summary>
    public NullDriverHost(string reason)
    {
        _reason = reason;
    }

    /// <inheritdoc/>
    public bool Enabled => false;

    /// <inheritdoc/>
    public void OnAttached(int pid, DateTime processStartedUtc)
    {
    }

    /// <inheritdoc/>
    public void OnDetached()
    {
    }

    /// <inheritdoc/>
    public void NoteBaseline()
    {
    }

    /// <inheritdoc/>
    public string DialogWait(int? timeoutMs, CancellationToken ct) => throw Unavailable();

    /// <inheritdoc/>
    public string DialogAct(string dialogRef, string action, string? path, string? automationId)
        => throw Unavailable();

    /// <inheritdoc/>
    public string WindowList() => throw Unavailable();

    /// <inheritdoc/>
    public string WindowAct(
        string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm)
        => throw Unavailable();

    private McpException Unavailable() => new($"driver-unavailable: {_reason}");
}
