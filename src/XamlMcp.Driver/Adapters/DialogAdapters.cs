using XamlMcp.Driver.Contracts;
using XamlMcp.Driver.Uia;

namespace XamlMcp.Driver.Adapters;

/// File-dialog and message-box selectors and actions.
public static class DialogAdapters
{
    private const int StructureCap = 40;

    // The item-dialog edit carries aid='1001', the classic-template edit carries aid='1148',
    // and the folder-picker edit carries aid='1152' (verified live on Win11 IFileDialog folder
    // mode) — no other aid is a valid file-name edit.
    private static readonly string[] s_fileNameEditAutomationIds = ["1001", "1148", "1152"];

    /// Classifies the dialog and produces a bounded structure description — never control values.
    public static DialogDescription Describe(IUiaNode dialog)
    {
        // One direct-children read for the whole description: every Children access is a fresh
        // cross-process UIA enumeration on the real surface.
        var children = dialog.Children;
        var hasFileNameEdit = FindFileNameEdit(dialog) is not null;
        var hasDirectChildButton = children.Any(c => c.ControlType == "Button");
        var kind = hasFileNameEdit
            ? DialogKind.FileDialog
            : hasDirectChildButton ? DialogKind.MessageBox : DialogKind.Unsupported;

        var buttons = new List<DialogButton>();
        var described = 0;
        var truncated = false;
        foreach (var child in children)
        {
            // Password controls never appear in the structure, not even as a count.
            if (child.IsPassword) continue;

            if (described == StructureCap)
            {
                truncated = true;
                break;
            }

            described++;
            if (child.ControlType == "Button" && child.AutomationId is { } aid)
            {
                buttons.Add(new DialogButton(aid, child.ControlType));
            }
        }

        return new DialogDescription(kind, buttons, hasFileNameEdit, described, truncated);
    }

    public static void SetFileName(IUiaNode dialog, string path)
    {
        var edit = FindFileNameEdit(dialog)
            ?? throw new DriverException("unsupported-dialog", "No file-name edit control found on the dialog.");
        edit.SetValue(path);
    }

    /// Invokes the direct-child Button matching automationId; scoped to direct children so a nested
    /// ListItem sharing the same id never matches instead.
    public static void InvokeButton(IUiaNode dialog, string automationId)
    {
        var matches = dialog.Children
            .Where(c => c.ControlType == "Button" && c.AutomationId == automationId)
            .ToList();

        if (matches.Count == 0)
        {
            throw new DriverException("unsupported-dialog", $"No button with automationId '{automationId}' found.");
        }

        if (matches.Count > 1)
        {
            throw new DriverException("ambiguous-target", $"Multiple buttons with automationId '{automationId}' found.");
        }

        matches[0].Invoke();
    }

    /// Save/Open/OK button (Win32 IDOK, aid='1').
    public static void Accept(IUiaNode dialog) => InvokeButton(dialog, "1");

    /// Cancel button (Win32 IDCANCEL, aid='2').
    public static void Cancel(IUiaNode dialog) => InvokeButton(dialog, "2");

    private static IUiaNode? FindFileNameEdit(IUiaNode dialog)
    {
        // ControlType+ClassName narrows past decoys sharing the aid (e.g. a ToolBar aid='1001') that
        // aren't ControlType Edit; the aid allow-list is a safety net, since a path is written into
        // whichever edit this returns, so an unrelated Edit earlier in tree order must not win instead.
        return dialog.FindDescendants("Edit", className: "Edit", maxDepth: 4)
            .FirstOrDefault(e => e.AutomationId is { } aid && s_fileNameEditAutomationIds.Contains(aid));
    }
}
