using Avalonia.Controls;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Observation;
using XamlMcp.Protocol;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Observation;

/// <summary>Tests for the fingerprint walk and structural diff engine: a bounded
/// reference-keyed capture and a capped structural diff.</summary>
public class FingerprintDiffTests
{
    [Fact]
    public async Task Collapsing_A_Panel_Should_Report_The_Visibility_Change_And_Removed_Descendants()
    {
        var (visibilityDigest, removalDigest) = await HeadlessFixture.Dispatch(() =>
        {
            var inner = new TextBlock { Text = "inside" };
            var panel = new Border { Name = "panel", Child = inner };
            var stack = new StackPanel { Children = { panel } };
            var window = new Window { Width = 200, Height = 100, Content = stack };
            window.Show();

            var roots = new[] { (TopLevel)window };
            var before = TreeFingerprint.Capture(roots);
            panel.IsVisible = false;
            var afterHide = TreeFingerprint.Capture(roots);
            var hide = ChangeDiff.Diff(before, afterHide, [], 0, null, 0);

            stack.Children.Remove(panel);
            var afterRemove = TreeFingerprint.Capture(roots);
            var remove = ChangeDiff.Diff(afterHide, afterRemove, [], 0, null, 0);

            window.Close();
            return (hide, remove);
        });

        var change = Assert.Single(visibilityDigest.PropertyChanges,
            c => c.Node.Name == "panel" && c.Property == "isVisible");
        Assert.Equal("true", change.OldValue);
        Assert.Equal("false", change.NewValue);

        Assert.Contains(removalDigest.NodesRemoved, n => n.Name == "panel" && n.Type == "Border");
        Assert.Contains(removalDigest.NodesRemoved, n => n.Type == "TextBlock");
        Assert.Equal(2, removalDigest.NodesRemovedTotal);
    }

    [Fact]
    public async Task Adding_A_Child_Should_Report_Node_Added_With_Path()
    {
        var digest = await HeadlessFixture.Dispatch(() =>
        {
            var stack = new StackPanel();
            var window = new Window { Width = 200, Height = 100, Content = stack };
            window.Show();

            var roots = new[] { (TopLevel)window };
            var before = TreeFingerprint.Capture(roots);
            stack.Children.Add(new Button { Name = "added", Content = "hi" });
            var after = TreeFingerprint.Capture(roots);

            window.Close();
            return ChangeDiff.Diff(before, after, [], 0, null, 0);
        });

        var added = Assert.Single(digest.NodesAdded, n => n.Type == "Button");
        Assert.Equal("added", added.Name);
        Assert.Contains("/Button#added", added.Path);
        Assert.Contains("StackPanel", added.Path);
    }

    [Fact]
    public async Task Text_And_Class_Changes_Should_Report_Old_And_New()
    {
        var digest = await HeadlessFixture.Dispatch(() =>
        {
            var text = new TextBlock { Name = "label", Text = "before" };
            var window = new Window { Width = 200, Height = 100, Content = text };
            window.Show();

            var roots = new[] { (TopLevel)window };
            var before = TreeFingerprint.Capture(roots);
            text.Text = "after";
            text.Classes.Add("highlight");
            var after = TreeFingerprint.Capture(roots);

            window.Close();
            return ChangeDiff.Diff(before, after, [], 0, null, 0);
        });

        var textChange = Assert.Single(digest.PropertyChanges,
            c => c.Node.Name == "label" && c.Property == "text");
        Assert.Equal("before", textChange.OldValue);
        Assert.Equal("after", textChange.NewValue);

        var classChange = Assert.Single(digest.PropertyChanges,
            c => c.Node.Name == "label" && c.Property == "classes");
        Assert.Contains("highlight", classChange.NewValue);
    }

    [Fact]
    public async Task Changing_Text_Past_The_Truncation_Cap_Should_Report_A_Text_Change()
    {
        var digest = await HeadlessFixture.Dispatch(() =>
        {
            // 300 identical chars, then a differing tail: the change is entirely past the
            // 256-char display cap, so a capture that truncates before diffing misses it.
            var prefix = new string('a', 300);
            var text = new TextBlock { Name = "label", Text = prefix + "old" };
            var window = new Window { Width = 200, Height = 100, Content = text };
            window.Show();

            var roots = new[] { (TopLevel)window };
            var before = TreeFingerprint.Capture(roots);
            text.Text = prefix + "new";
            var after = TreeFingerprint.Capture(roots);

            window.Close();
            return ChangeDiff.Diff(before, after, [], 0, null, 0);
        });

        var change = Assert.Single(digest.PropertyChanges,
            c => c.Node.Name == "label" && c.Property == "text");

        // The digest stays bounded: reported values are display-truncated (cap + ellipsis)
        // even though the comparison must not be.
        Assert.True(change.OldValue!.Length <= 258);
        Assert.True(change.NewValue!.Length <= 258);

        // And the old -> new contract holds: identical reported values would hide WHAT
        // changed, so the display window must shift to where the texts actually diverge.
        Assert.NotEqual(change.OldValue, change.NewValue);
        Assert.Contains("old", change.OldValue);
        Assert.Contains("new", change.NewValue);
    }

    [Fact]
    public async Task Category_Caps_Should_Truncate_But_Count_All()
    {
        var digest = await HeadlessFixture.Dispatch(() =>
        {
            var stack = new StackPanel();
            var window = new Window { Width = 200, Height = 400, Content = stack };
            window.Show();

            var roots = new[] { (TopLevel)window };
            var before = TreeFingerprint.Capture(roots);
            for (var i = 0; i < 30; i++)
            {
                stack.Children.Add(new TextBlock { Text = $"row {i}" });
            }

            var after = TreeFingerprint.Capture(roots);

            window.Close();
            return ChangeDiff.Diff(before, after, [], 0, null, 0);
        });

        Assert.Equal(ProtocolDigestRules.MaxEntriesPerCategory, digest.NodesAdded.Count);
        Assert.Equal(30, digest.NodesAddedTotal);
    }

    [Fact]
    public async Task Capture_Should_Contain_The_Window_And_Stay_Bounded()
    {
        var count = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 200, Height = 100, Content = new Button() };
            window.Show();

            var fingerprint = TreeFingerprint.Capture(new[] { (TopLevel)window });

            var contains = fingerprint.Nodes.ContainsKey(window);
            var total = fingerprint.Nodes.Count;
            window.Close();
            return contains && total > 1 && total <= TreeFingerprint.MaxNodes ? total : -1;
        });

        Assert.True(count > 0, "fingerprint must contain the window and stay within the cap");
    }

    [Fact]
    public async Task Journal_Entries_Should_Map_Into_TopLevelChanges()
    {
        var digest = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 100, Height = 100 };
            window.Show();
            var roots = new[] { (TopLevel)window };
            var fingerprint = TreeFingerprint.Capture(roots);

            var journal = new[]
            {
                new TopLevelJournalEntry("popup-opened", "TextBlock", "flyoutContent"),
                new TopLevelJournalEntry("popup-closed", "TextBlock", "flyoutContent"),
            };

            window.Close();
            return ChangeDiff.Diff(fingerprint, fingerprint, journal, journalTotal: 2, null, 42);
        });

        Assert.Equal(2, digest.TopLevelChanges.Count);
        Assert.Equal(2, digest.TopLevelChangesTotal);
        Assert.Equal("popup-opened", digest.TopLevelChanges[0].Kind);
        Assert.Equal(42, digest.SettleMs);
        Assert.Equal(ProtocolDigestRules.AttributionNote, digest.Attribution);
        Assert.False(digest.Truncated);
    }

    [Fact]
    public async Task A_Ring_Capped_Journal_Should_Still_Report_The_True_Total()
    {
        // The registry's ring keeps 256 entries; the digest's *Total contract is the REAL
        // magnitude - the version delta, not the retained count.
        var digest = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 100, Height = 100 };
            window.Show();
            var fingerprint = TreeFingerprint.Capture(new[] { (TopLevel)window });
            var journal = Enumerable.Range(0, 256)
                .Select(_ => new TopLevelJournalEntry("popup-opened", "TextBlock", null))
                .ToArray();

            window.Close();
            return ChangeDiff.Diff(fingerprint, fingerprint, journal, journalTotal: 600, null, 0);
        });

        Assert.Equal(ProtocolDigestRules.MaxEntriesPerCategory, digest.TopLevelChanges.Count);
        Assert.Equal(600, digest.TopLevelChangesTotal);
    }

    [Fact]
    public async Task An_Over_Cap_Tree_Should_Mark_The_Digest_Truncated()
    {
        var digest = await HeadlessFixture.Dispatch(() =>
        {
            var stack = new StackPanel();
            // Enough children to blow past the 10k fingerprint ceiling (window chrome adds more).
            for (var i = 0; i < TreeFingerprint.MaxNodes + 100; i++)
            {
                stack.Children.Add(new TextBlock());
            }

            var window = new Window { Width = 200, Height = 200, Content = stack };
            window.Show();

            var roots = new[] { (TopLevel)window };
            var before = TreeFingerprint.Capture(roots);
            stack.Children.Add(new TextBlock());
            var after = TreeFingerprint.Capture(roots);

            window.Close();
            return ChangeDiff.Diff(before, after, [], journalTotal: 0, null, 0);
        });

        // Capped captures cannot promise complete add/remove totals - the digest must say so.
        Assert.True(digest.Truncated);
    }
}
