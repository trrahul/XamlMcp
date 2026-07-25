using System.Threading;

namespace XamlMcp.Driver.Contracts;

/// Seam between the MCP server and the Windows-only driver.
/// Implementations throw DriverException with one of these slugs: "driver-unavailable",
/// "non-interactive-session", "different-session", "integrity-level-blocked", "not-attached",
/// "stale-ref", "unsupported-action", "unsupported-dialog" (a dialog whose structure no adapter
/// handles), "path-not-allowed", "ambiguous-target", "no-dialog", "driver-busy",
/// "confirmation-required", "act-failed".
public interface IDriverHost
{
    /// <summary>False for the null host implementation.</summary>
    bool Enabled { get; }

    /// <summary>Pins the newly attached target; a failed pin leaves the driver detached.</summary>
    void OnAttached(int pid, DateTime processStartedUtc);

    /// <summary>Drops the attachment; every outstanding ref goes stale.</summary>
    void OnDetached();

    /// <summary>Snapshots the target's top-level windows before a mutating agent call.</summary>
    void NoteBaseline();

    /// <summary>Waits for a native dialog that appeared after the baseline; returns ref + structure.</summary>
    DialogWaitResult DialogWait(int? timeoutMs, CancellationToken ct);

    /// <summary>Acts on a dialog ref: set-file-name | accept | cancel | select-button.</summary>
    DialogActResult DialogAct(string dialogRef, string action, string? path, string? automationId);

    /// <summary>Lists the attached app's top-level windows.</summary>
    IReadOnlyList<WindowInfo> WindowList();

    /// <summary>Acts on a window ref: activate | move | resize | close (close needs confirm).</summary>
    WindowActResult WindowAct(string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm);
}
