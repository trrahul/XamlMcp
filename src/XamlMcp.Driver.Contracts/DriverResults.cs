namespace XamlMcp.Driver.Contracts;

/// What a dialog turned out to be, after classification against the adapter selector tables.
public enum DialogKind
{
    FileDialog,
    MessageBox,
    Unsupported,
}

public sealed record DialogButton(string AutomationId, string ControlType);

/// Structure only — never control values, never password controls, never file-list item names.
public sealed record DialogDescription(
    DialogKind Kind, IReadOnlyList<DialogButton> Buttons, bool HasFileNameEdit, int DescribedControls, bool Truncated);

public sealed record DialogWaitResult(string DialogRef, DialogDescription Description);

/// State is "closed" | "still-open".
public sealed record DialogActResult(string State);

public sealed record WindowInfo(
    string WindowRef, string Title, string State, int X, int Y, int Width, int Height, bool CanMove, bool CanResize);

public sealed record WindowActResult(string State, int X, int Y, int Width, int Height);
