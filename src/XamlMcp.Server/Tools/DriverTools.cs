using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using XamlMcp.Driver.Contracts;

namespace XamlMcp.Server.Tools;

/// <summary>
/// Native-dialog and window tools backed by the out-of-process driver. Registered only when the
/// server runs with --enable-driver (design §Tool surface); all calls are scoped to the attached app.
/// </summary>
[McpServerToolType]
public sealed class DriverTools
{
    // Shared caveat tail: platform + trust boundaries every driver tool inherits.
    private const string DriverCaveats =
        " Windows-only; scoped to the attached app's process. Elevated/UAC targets and the " +
        "secure desktop are unsupported (typed integrity-level-blocked / non-interactive-session " +
        "errors). Dialog refs go stale (stale-dialog) on detach, dialog close, or app exit.";

    private readonly IDriverHost _driver;

    /// <summary>Creates the tool surface over the loaded (or null) driver host.</summary>
    public DriverTools(IDriverHost driver)
    {
        _driver = driver ?? throw new ArgumentNullException(nameof(driver));
    }

    /// <summary>Waits for a native dialog owned by the attached app.</summary>
    [McpServerTool(Name = "dialog-wait")]
    [Description(
        "Waits (default 5s, max 30s) for a NATIVE dialog (file picker, message box) owned by the " +
        "attached app, returning a dialog ref plus bounded structure - control types, " +
        "automationIds, buttons - never control values. Native dialogs are invisible to tree: " +
        "after input/action returns outcome-indeterminate - or completes with no visible effect - " +
        "when the click plausibly opened a dialog, call dialog-wait, then dialog-act. Matching is " +
        "baseline-then-delta over dialogs that appeared since the last mutating agent call; " +
        "selectors are locale-independent (automationIds, never localized button text)." +
        DriverCaveats)]
    public string DialogWait(
        [Description("Wait budget in ms; clamped to the server's max (30000). Default 5000.")]
        int? timeoutMs = null,
        CancellationToken cancellationToken = default)
        => Call(() => _driver.DialogWait(timeoutMs, cancellationToken));

    /// <summary>Acts semantically on a dialog ref from dialog-wait.</summary>
    [McpServerTool(Name = "dialog-act")]
    [Description(
        "Acts on a native dialog from dialog-wait, semantically - never free-form clicks: " +
        "\"set-file-name\" (path validated against --driver-file-roots; outside -> " +
        "path-not-allowed), \"accept\" (DESTRUCTIVE: accepting a save dialog may overwrite an " +
        "existing file), \"cancel\", \"select-button\" (automationId from the dialog-wait " +
        "structure, e.g. message-box choices). Ambiguity is a typed error, never a guess; the " +
        "result reports the dialog's final state (closed / still-open)." + DriverCaveats)]
    public string DialogAct(
        [Description("The dialog ref from dialog-wait.")] string dialogRef,
        [Description("\"set-file-name\" | \"accept\" | \"cancel\" | \"select-button\".")] string action,
        [Description("set-file-name: the fully-qualified path to enter.")] string? path = null,
        [Description("select-button: the button's automationId from the dialog-wait structure.")]
        string? automationId = null)
        => Call(() => _driver.DialogAct(dialogRef, action, path, automationId));

    /// <summary>Lists the attached app's top-level windows.</summary>
    [McpServerTool(Name = "window-list")]
    [Description(
        "Lists the attached app's top-level windows: an opaque window ref, title, state " +
        "(normal/minimized/maximized), bounds in physical pixels, and whether move/resize are " +
        "supported." + DriverCaveats)]
    public string WindowList() => Call(_driver.WindowList);

    /// <summary>Acts on a window ref from window-list.</summary>
    [McpServerTool(Name = "window-act")]
    [Description(
        "Acts on a window from window-list: \"activate\", \"move\" (x/y), \"resize\" " +
        "(width/height), or \"close\" (DESTRUCTIVE - requires confirm: true; the result may be " +
        "target-exited if the app quit, or confirmation-dialog-opened - handle that via " +
        "dialog-wait). Move/resize requests are clamped to the desktop work area; results report " +
        "the actual post-act bounds." + DriverCaveats)]
    public string WindowAct(
        [Description("The window ref from window-list.")] string windowRef,
        [Description("\"activate\" | \"move\" | \"resize\" | \"close\".")] string action,
        [Description("move: target left edge, physical pixels.")] int? x = null,
        [Description("move: target top edge, physical pixels.")] int? y = null,
        [Description("resize: target width, physical pixels.")] int? width = null,
        [Description("resize: target height, physical pixels.")] int? height = null,
        [Description("Must be true for close; ignored otherwise.")] bool confirm = false)
        => Call(() => _driver.WindowAct(windowRef, action, x, y, width, height, confirm));

    /// <summary>Maps the driver's typed errors onto the MCP "slug: message" convention.</summary>
    private static string Call(Func<string> action)
    {
        try
        {
            return action();
        }
        catch (DriverException exception)
        {
            throw new McpException($"{exception.Slug}: {exception.Message}");
        }
    }
}
