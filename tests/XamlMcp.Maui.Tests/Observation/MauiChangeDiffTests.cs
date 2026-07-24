using Microsoft.Maui.Controls;
using XamlMcp.Maui.Observation;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Maui.Tests.Observation;

public sealed class MauiChangeDiffTests
{
    [Fact]
    public void Diff_Should_Report_Add_Remove_Move_And_Selected_Property_Changes()
    {
        var label = new Label { AutomationId = "label", Text = "before" };
        var left = new Grid { AutomationId = "left", Children = { label } };
        var right = new Grid { AutomationId = "right" };
        var removed = new Label { AutomationId = "removed" };
        var root = new Grid { Children = { left, right, removed } };
        var before = MauiTreeFingerprint.Capture([root]);

        left.Children.Remove(label);
        right.Children.Add(label);
        label.Text = "after";
        label.IsVisible = false;
        var added = new Button { AutomationId = "added" };
        root.Children.Add(added);
        root.Children.Remove(removed);
        var after = MauiTreeFingerprint.Capture([root]);

        var digest = MauiChangeDiff.Diff(before, after, [], 0, null, 12);

        Assert.Contains(digest.NodesAdded, node => node.Name == "added");
        Assert.Contains(digest.NodesRemoved, node => node.Name == "removed");
        // D1: path-shift reporting is dropped. Moving the label between grids changes its path
        // but no tracked property, so the canonical digest emits NO 'path' entry for it.
        Assert.DoesNotContain(digest.PropertyChanges, change => change.Property == "path");
        Assert.Contains(digest.PropertyChanges, change =>
            change.Node.Name == "label" && change.Property == "text"
            && change.OldValue == "before" && change.NewValue == "after");
        Assert.Contains(digest.PropertyChanges, change =>
            change.Node.Name == "label" && change.Property == "isVisible"
            && change.NewValue == "false");
        Assert.Equal(12, digest.SettleMs);
        Assert.Equal(ProtocolDigestRules.AttributionNote, digest.Attribution);
    }

    [Fact]
    public void Diff_Should_Cap_Lists_While_Preserving_Totals_And_Transient_Journal()
    {
        var root = new Grid();
        var before = MauiTreeFingerprint.Capture([root]);
        for (var index = 0; index < 300; index++)
        {
            root.Children.Add(new Label { Text = index.ToString() });
        }
        var journal = Enumerable.Range(1, 300).Select(index =>
            new MauiLogicalJournalEntry("child-added", "Label", index.ToString(), DateTimeOffset.UtcNow)).ToArray();

        var digest = MauiChangeDiff.Diff(
            before,
            MauiTreeFingerprint.Capture([root]),
            journal,
            journalTotal: 300,
            renderChanged: ["Grid"],
            settleMs: 0);

        Assert.Equal(ProtocolDigestRules.MaxEntriesPerCategory, digest.NodesAdded.Count);
        Assert.Equal(300, digest.NodesAddedTotal);
        Assert.Equal(ProtocolDigestRules.MaxEntriesPerCategory, digest.TopLevelChanges.Count);
        Assert.Equal(300, digest.TopLevelChangesTotal);
        Assert.Equal(["Grid"], digest.RenderChanged);
    }
}
