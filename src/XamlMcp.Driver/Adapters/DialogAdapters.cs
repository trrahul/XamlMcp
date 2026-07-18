using XamlMcp.Driver.Contracts;
using XamlMcp.Driver.Uia;

namespace XamlMcp.Driver.Adapters;

/// File-dialog and message-box selectors/actions, derived from the spike's Draft v1 adapter
/// selector table (docs/specs/2026-07-18-driver-uia-spike-findings.md, F4-F6).
public static class DialogAdapters
{
    private const int StructureCap = 40;

    // spike F4: the item-dialog edit carries aid='1001', the classic-template edit carries
    // aid='1148'; the folder-picker edit carries aid='1152' (verified live on the Win11
    // IFileDialog folder mode, M11 T8) — no other aid is a valid file-name edit.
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
            // design §dialog-wait: password controls never appear in the structure, not even as a count.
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

    /// Sets the file-name edit's value (spike F4: ValuePattern.SetValue).
    public static void SetFileName(IUiaNode dialog, string path)
    {
        var edit = FindFileNameEdit(dialog)
            ?? throw new DriverException("unsupported-dialog", "No file-name edit control found on the dialog.");
        edit.SetValue(path);
    }

    /// Invokes the direct-child Button matching automationId (spike F4 caveat: never AutomationId alone —
    /// scoped to direct children, ControlType=Button, so nested ListItems sharing the same aid never match).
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

    /// spike F5: Save/Open/OK = Button aid='1' (Win32 IDOK).
    public static void Accept(IUiaNode dialog) => InvokeButton(dialog, "1");

    /// spike F5: Cancel = Button aid='2' (Win32 IDCANCEL).
    public static void Cancel(IUiaNode dialog) => InvokeButton(dialog, "2");

    private static IUiaNode? FindFileNameEdit(IUiaNode dialog)
    {
        // spike F4: ControlType+ClassName narrows past decoys sharing the aid (e.g. a ToolBar
        // aid='1001'), which aren't ControlType Edit; the aid allow-list stays as the safety net
        // (this method's caller WRITES a path into the winner) but must not be defeated by an
        // unrelated Edit earlier in tree order (review finding Codex M7).
        return dialog.FindDescendants("Edit", className: "Edit", maxDepth: 4)
            .FirstOrDefault(e => e.AutomationId is { } aid && s_fileNameEditAutomationIds.Contains(aid));
    }
}
