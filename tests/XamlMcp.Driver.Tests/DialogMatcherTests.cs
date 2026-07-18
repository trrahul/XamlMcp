using XamlMcp.Driver;
using Xunit;

namespace XamlMcp.Driver.Tests;

public class DialogMatcherTests
{
    private static TopLevelWindow W(nint hwnd, string cls, bool visible, nint owner)
        => new(hwnd, cls, visible, owner);

    [Fact]
    public void A_New_Visible_Owned_Window_Should_Match()
    {
        var app = W(100, "Avalonia-abc", true, 0);
        var dialog = W(200, "#32770", true, 100);
        var found = DialogMatcher.FindNewOwnedDialogs([app], [app, dialog]);
        Assert.Equal(200, Assert.Single(found).Hwnd);
    }

    [Fact]
    public void Invisible_Helper_Windows_Should_Not_Match()
    {
        // Spike F3: IME/MSCTFIME/tooltips etc. appear in the delta but are invisible.
        var app = W(100, "Avalonia-abc", true, 0);
        var ime = W(300, "IME", false, 100);
        Assert.Empty(DialogMatcher.FindNewOwnedDialogs([app], [app, ime]));
    }

    [Fact]
    public void A_Window_Owned_By_The_Dialog_Should_Match_Through_The_Chain()
    {
        var app = W(100, "A", true, 0);
        var dialog = W(200, "#32770", true, 100);
        var comboPopup = W(300, "ComboLBox", true, 200);
        var found = DialogMatcher.FindNewOwnedDialogs([app], [app, dialog, comboPopup]);
        Assert.Contains(found, w => w.Hwnd == 200);
    }

    [Fact]
    public void An_Unowned_New_Window_Should_Not_Match()
    {
        var app = W(100, "A", true, 0);
        var stray = W(400, "#32770", true, 0);
        Assert.Empty(DialogMatcher.FindNewOwnedDialogs([app], [app, stray]));
    }

    [Fact]
    public void Baseline_Windows_Should_Never_Match()
    {
        var app = W(100, "A", true, 0);
        var old = W(200, "#32770", true, 100);
        Assert.Empty(DialogMatcher.FindNewOwnedDialogs([app, old], [app, old]));
    }
}
