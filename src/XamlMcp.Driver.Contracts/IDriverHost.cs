using System.Threading;

namespace XamlMcp.Driver.Contracts;

/// Seam between the MCP server and the Windows-only driver.
/// Implementations throw DriverException with the plan's Global-Constraints slugs
/// ("driver-unavailable", "non-interactive-session", "different-session",
/// "integrity-level-blocked", "stale-dialog", "unsupported-dialog", "path-not-allowed",
/// "ambiguous-target", "no-dialog", "driver-busy", "confirmation-required", "act-failed");
/// the server layer maps these to McpException.
public interface IDriverHost
{
    /// <summary>False on the null host; tool registration is gated on this.</summary>
    bool Enabled { get; }

    /// <summary>Pins the newly attached target; a failed pin leaves the driver detached.</summary>
    void OnAttached(int pid, DateTime processStartedUtc);

    /// <summary>Drops the attachment; every outstanding ref goes stale.</summary>
    void OnDetached();

    /// <summary>Snapshots the target's top-level windows before a mutating agent call.</summary>
    void NoteBaseline();

    /// <summary>Waits for a native dialog that appeared after the baseline; returns ref + structure JSON.</summary>
    string DialogWait(int? timeoutMs, CancellationToken ct);

    /// <summary>Acts on a dialog ref: set-file-name | accept | cancel | select-button.</summary>
    string DialogAct(string dialogRef, string action, string? path, string? automationId);

    /// <summary>Lists the attached app's top-level windows as JSON.</summary>
    string WindowList();

    /// <summary>Acts on a window ref: activate | move | resize | close (close needs confirm).</summary>
    string WindowAct(string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm);
}
