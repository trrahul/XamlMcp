using System.Threading;

namespace XamlMcp.Driver.Contracts;

/// Seam between the MCP server and the Windows-only driver.
/// Implementations throw DriverException with the plan's Global-Constraints slugs
/// ("driver-unavailable", "non-interactive-session", "different-session",
/// "integrity-level-blocked", "stale-dialog", "unsupported-dialog", "path-not-allowed",
/// "ambiguous-target", "no-dialog", "driver-busy"); the server layer maps these to McpException.
public interface IDriverHost
{
    bool Enabled { get; }
    void OnAttached(int pid, DateTime processStartedUtc);
    void OnDetached();
    void NoteBaseline();
    string DialogWait(int? timeoutMs, CancellationToken ct);
    string DialogAct(string dialogRef, string action, string? path, string? automationId);
    string WindowList();
    string WindowAct(string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm);
}
