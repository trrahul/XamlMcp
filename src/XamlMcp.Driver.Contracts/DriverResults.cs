namespace XamlMcp.Driver.Contracts;

/// What a dialog turned out to be, after classification against the adapter selector tables.
public enum DialogKind
{
    FileDialog,
    MessageBox,
    Unsupported,
}

/// One actionable button, addressed by its Win32 command-id AutomationId.
public sealed record DialogButton(string AutomationId, string ControlType);

/// Structure only — never control values, never password controls, never file-list item names.
public sealed record DialogDescription(
    DialogKind Kind, IReadOnlyList<DialogButton> Buttons, bool HasFileNameEdit, int DescribedControls, bool Truncated);

/// The dialog-wait payload: an opaque generation-scoped ref plus the bounded structure.
public sealed record DialogWaitResult(string DialogRef, DialogDescription Description);

/// State is "closed" | "still-open".
public sealed record DialogActResult(string State);

/// One top-level app window; State is "normal" | "minimized" | "maximized".
public sealed record WindowInfo(
    string WindowRef, string Title, string State, int X, int Y, int Width, int Height, bool CanMove, bool CanResize);

/// State is "ok" | "closed" | "still-open" | "target-exited" | "confirmation-dialog-opened".
public sealed record WindowActResult(string State, int X, int Y, int Width, int Height);
