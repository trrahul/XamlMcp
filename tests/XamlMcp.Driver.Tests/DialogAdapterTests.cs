using XamlMcp.Driver.Adapters;
using XamlMcp.Driver.Contracts;
using Xunit;

namespace XamlMcp.Driver.Tests;

public class DialogAdapterTests
{
    // spike F4: item-dialog shape — Edit aid='1001' class='Edit' inside a ComboBox/AppControlHost;
    // a ToolBar also carries aid='1001' but is not ControlType Edit, so it must not be picked.
    [Fact]
    public void SetFileName_Should_Find_Item_Dialog_Edit_By_ControlType_And_ClassName_Not_AutomationId_Alone()
    {
        var edit = new FakeUiaNode { ControlType = "Edit", ClassName = "Edit", AutomationId = "1001" };
        var comboHost = new FakeUiaNode { ControlType = "ComboBox", ClassName = "AppControlHost", AutomationId = "FileNameControlHost" };
        comboHost.ChildNodes.Add(edit);
        var toolBarDecoy = new FakeUiaNode { ControlType = "ToolBar", AutomationId = "1001" };
        var dialog = new FakeUiaNode { ControlType = "Window" };
        dialog.ChildNodes.Add(toolBarDecoy);
        dialog.ChildNodes.Add(comboHost);

        DialogAdapters.SetFileName(dialog, "C:\\temp\\file.txt");

        Assert.Equal("C:\\temp\\file.txt", Assert.Single(edit.SetValues));
        Assert.Empty(toolBarDecoy.SetValues);
    }

    // spike F4: classic-template shape — Edit aid='1148' class='Edit'.
    [Fact]
    public void SetFileName_Should_Find_Classic_Dialog_Edit_By_AutomationId_1148()
    {
        var edit = new FakeUiaNode { ControlType = "Edit", ClassName = "Edit", AutomationId = "1148" };
        var combo = new FakeUiaNode { ControlType = "ComboBox", ClassName = "ComboBox", AutomationId = "1148" };
        combo.ChildNodes.Add(edit);
        var dialog = new FakeUiaNode { ControlType = "Window" };
        dialog.ChildNodes.Add(combo);

        DialogAdapters.SetFileName(dialog, "C:\\temp\\open.txt");

        Assert.Equal("C:\\temp\\open.txt", Assert.Single(edit.SetValues));
    }

    // Folder-picker shape (verified live against the Win11 IFileDialog folder mode, M11 T8):
    // the folder edit is a direct child — Edit aid='1152' class='Edit' name='Folder:'.
    [Fact]
    public void SetFileName_Should_Find_Folder_Picker_Edit_By_AutomationId_1152()
    {
        var edit = new FakeUiaNode { ControlType = "Edit", ClassName = "Edit", AutomationId = "1152" };
        var dialog = new FakeUiaNode { ControlType = "Window" };
        dialog.ChildNodes.Add(edit);

        DialogAdapters.SetFileName(dialog, "C:\\Users\\user\\Pictures");

        Assert.Equal("C:\\Users\\user\\Pictures", Assert.Single(edit.SetValues));
    }

    [Fact]
    public void Describe_Should_Classify_FileDialog_For_A_Folder_Picker()
    {
        var edit = new FakeUiaNode { ControlType = "Edit", ClassName = "Edit", AutomationId = "1152" };
        var select = new FakeUiaNode { ControlType = "Button", AutomationId = "1" };
        var cancel = new FakeUiaNode { ControlType = "Button", AutomationId = "2" };
        var dialog = new FakeUiaNode { ControlType = "Window" };
        dialog.ChildNodes.Add(edit);
        dialog.ChildNodes.Add(select);
        dialog.ChildNodes.Add(cancel);

        var result = DialogAdapters.Describe(dialog);

        Assert.Equal(DialogKind.FileDialog, result.Kind);
        Assert.True(result.HasFileNameEdit);
    }

    // Review finding (Codex M7): the file-name edit must be found even when a decoy Edit with
    // class 'Edit' but a foreign aid precedes it in tree order.
    [Fact]
    public void SetFileName_Should_Skip_A_Decoy_Edit_That_Precedes_The_File_Name_Edit()
    {
        var decoy = new FakeUiaNode { ControlType = "Edit", ClassName = "Edit", AutomationId = "999" };
        var edit = new FakeUiaNode { ControlType = "Edit", ClassName = "Edit", AutomationId = "1001" };
        var dialog = new FakeUiaNode { ControlType = "Window" };
        dialog.ChildNodes.Add(decoy);
        dialog.ChildNodes.Add(edit);

        DialogAdapters.SetFileName(dialog, "C:\\temp\\real.txt");

        Assert.Equal("C:\\temp\\real.txt", Assert.Single(edit.SetValues));
        Assert.Empty(decoy.SetValues);
    }

    // Review finding (A5): the fake explored one level deeper than the production BFS; the
    // depth-4 boundary must behave identically in both.
    [Fact]
    public void SetFileName_Should_Not_Find_An_Edit_Beyond_Depth_Four()
    {
        var edit = new FakeUiaNode { ControlType = "Edit", ClassName = "Edit", AutomationId = "1001" };
        var dialog = new FakeUiaNode { ControlType = "Window" };
        var current = dialog;
        for (var i = 0; i < 4; i++)
        {
            var pane = new FakeUiaNode { ControlType = "Pane" };
            current.ChildNodes.Add(pane);
            current = pane;
        }

        current.ChildNodes.Add(edit); // level 5 - one past the adapter's maxDepth of 4

        var ex = Assert.Throws<DriverException>(() => DialogAdapters.SetFileName(dialog, "C:\\temp\\x.txt"));

        Assert.Equal("unsupported-dialog", ex.Slug);
        Assert.Empty(edit.SetValues);
    }

    [Fact]
    public void SetFileName_Should_Find_An_Edit_At_Depth_Four()
    {
        var edit = new FakeUiaNode { ControlType = "Edit", ClassName = "Edit", AutomationId = "1001" };
        var dialog = new FakeUiaNode { ControlType = "Window" };
        var current = dialog;
        for (var i = 0; i < 3; i++)
        {
            var pane = new FakeUiaNode { ControlType = "Pane" };
            current.ChildNodes.Add(pane);
            current = pane;
        }

        current.ChildNodes.Add(edit); // level 4 - the deepest level the adapter searches

        DialogAdapters.SetFileName(dialog, "C:\\temp\\deep.txt");

        Assert.Equal("C:\\temp\\deep.txt", Assert.Single(edit.SetValues));
    }

    // spike F4/F5: accept/cancel are direct-child Buttons aid 1/2; a nested ListItem aid='1' must not match.
    [Fact]
    public void Accept_And_Cancel_Should_Invoke_Only_Direct_Child_Buttons_Not_Nested_ListItems()
    {
        var acceptButton = new FakeUiaNode { ControlType = "Button", AutomationId = "1" };
        var cancelButton = new FakeUiaNode { ControlType = "Button", AutomationId = "2" };
        var nestedListItemDecoy = new FakeUiaNode { ControlType = "ListItem", AutomationId = "1" };
        var listContainer = new FakeUiaNode { ControlType = "List" };
        listContainer.ChildNodes.Add(nestedListItemDecoy);
        var dialog = new FakeUiaNode { ControlType = "Window" };
        dialog.ChildNodes.Add(listContainer);
        dialog.ChildNodes.Add(acceptButton);
        dialog.ChildNodes.Add(cancelButton);

        DialogAdapters.Accept(dialog);
        DialogAdapters.Cancel(dialog);

        Assert.Equal(1, acceptButton.InvokedCount);
        Assert.Equal(1, cancelButton.InvokedCount);
        Assert.Equal(0, nestedListItemDecoy.InvokedCount);
    }

    // spike F6: MessageBoxW(MB_YESNOCANCEL) direct-child Buttons carry the Win32 command IDs.
    [Fact]
    public void InvokeButton_Should_Invoke_MessageBox_Buttons_By_Win32_Command_Id()
    {
        var yes = new FakeUiaNode { ControlType = "Button", AutomationId = "6" };
        var no = new FakeUiaNode { ControlType = "Button", AutomationId = "7" };
        var cancel = new FakeUiaNode { ControlType = "Button", AutomationId = "2" };
        var dialog = new FakeUiaNode { ControlType = "Window" };
        dialog.ChildNodes.Add(yes);
        dialog.ChildNodes.Add(no);
        dialog.ChildNodes.Add(cancel);

        DialogAdapters.InvokeButton(dialog, "6");
        DialogAdapters.InvokeButton(dialog, "7");
        DialogAdapters.InvokeButton(dialog, "2");

        Assert.Equal(1, yes.InvokedCount);
        Assert.Equal(1, no.InvokedCount);
        Assert.Equal(1, cancel.InvokedCount);
    }

    [Fact]
    public void Describe_Should_Classify_MessageBox_When_No_FileNameEdit_But_Direct_Child_Buttons_Present()
    {
        var ok = new FakeUiaNode { ControlType = "Button", AutomationId = "1" };
        var dialog = new FakeUiaNode { ControlType = "Window" };
        dialog.ChildNodes.Add(ok);

        var result = DialogAdapters.Describe(dialog);

        Assert.Equal(DialogKind.MessageBox, result.Kind);
        Assert.False(result.HasFileNameEdit);
    }

    [Fact]
    public void Describe_Should_Classify_Unsupported_When_No_FileNameEdit_And_No_Direct_Child_Buttons()
    {
        var stray = new FakeUiaNode { ControlType = "Text" };
        var dialog = new FakeUiaNode { ControlType = "Window" };
        dialog.ChildNodes.Add(stray);

        var result = DialogAdapters.Describe(dialog);

        Assert.Equal(DialogKind.Unsupported, result.Kind);
    }

    [Fact]
    public void Describe_Should_Classify_FileDialog_When_FileNameEdit_Present()
    {
        var edit = new FakeUiaNode { ControlType = "Edit", ClassName = "Edit", AutomationId = "1001" };
        var comboHost = new FakeUiaNode { ControlType = "ComboBox", ClassName = "AppControlHost", AutomationId = "FileNameControlHost" };
        comboHost.ChildNodes.Add(edit);
        var dialog = new FakeUiaNode { ControlType = "Window" };
        dialog.ChildNodes.Add(comboHost);

        var result = DialogAdapters.Describe(dialog);

        Assert.Equal(DialogKind.FileDialog, result.Kind);
        Assert.True(result.HasFileNameEdit);
    }

    // design §dialog-wait: structure only, never values — password controls must be invisible to
    // Describe, and Describe must not read ClassName off arbitrary siblings (e.g. list items) to get there.
    [Fact]
    public void Describe_Should_Omit_Password_Controls_And_Never_Read_ClassName_On_Siblings()
    {
        var password = new FakeUiaNode { ControlType = "Edit", IsPassword = true, AutomationId = "pwd" };
        var listItem = new FakeUiaNode { ControlType = "ListItem", AutomationId = "1", ThrowOnClassNameAccess = true };
        var okButton = new FakeUiaNode { ControlType = "Button", AutomationId = "1" };
        var dialog = new FakeUiaNode { ControlType = "Window" };
        dialog.ChildNodes.Add(password);
        dialog.ChildNodes.Add(listItem);
        dialog.ChildNodes.Add(okButton);

        var result = DialogAdapters.Describe(dialog);

        Assert.DoesNotContain(result.Buttons, b => b.AutomationId == "pwd");
        Assert.Equal(2, result.DescribedControls); // listItem + okButton; password skipped and not counted
        Assert.Single(result.Buttons);
        Assert.Equal(DialogKind.MessageBox, result.Kind);
    }

    [Fact]
    public void SetFileName_Should_Throw_Unsupported_Dialog_When_No_Matching_Edit()
    {
        var dialog = new FakeUiaNode { ControlType = "Window" };

        var ex = Assert.Throws<DriverException>(() => DialogAdapters.SetFileName(dialog, "C:\\temp\\x.txt"));

        Assert.Equal("unsupported-dialog", ex.Slug);
    }

    [Fact]
    public void InvokeButton_Should_Throw_Unsupported_Dialog_When_No_Matching_Button()
    {
        var dialog = new FakeUiaNode { ControlType = "Window" };

        var ex = Assert.Throws<DriverException>(() => DialogAdapters.InvokeButton(dialog, "99"));

        Assert.Equal("unsupported-dialog", ex.Slug);
    }

    [Fact]
    public void InvokeButton_Should_Throw_Ambiguous_Target_When_Multiple_Direct_Child_Buttons_Share_AutomationId()
    {
        var first = new FakeUiaNode { ControlType = "Button", AutomationId = "1" };
        var second = new FakeUiaNode { ControlType = "Button", AutomationId = "1" };
        var dialog = new FakeUiaNode { ControlType = "Window" };
        dialog.ChildNodes.Add(first);
        dialog.ChildNodes.Add(second);

        var ex = Assert.Throws<DriverException>(() => DialogAdapters.InvokeButton(dialog, "1"));

        Assert.Equal("ambiguous-target", ex.Slug);
    }

    [Fact]
    public void Describe_Should_Cap_Structure_At_40_And_Set_Truncated()
    {
        var dialog = new FakeUiaNode { ControlType = "Window" };
        for (var i = 0; i < 45; i++)
        {
            dialog.ChildNodes.Add(new FakeUiaNode { ControlType = "Button", AutomationId = i.ToString() });
        }

        var result = DialogAdapters.Describe(dialog);

        Assert.Equal(40, result.DescribedControls);
        Assert.True(result.Truncated);
        Assert.Equal(40, result.Buttons.Count);
    }
}
