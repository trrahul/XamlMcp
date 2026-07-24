using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using XamlMcp.Protocol;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Observation;
using Xunit;

namespace XamlMcp.WinUI.Tests.Observation;

public sealed class WinUiFingerprintDiffTests
{
    [Fact]
    public async Task Diff_Should_Report_Bounded_Structural_And_Selected_Property_Changes()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var label = new TextBlock { Name = "label", Text = "before" };
            var panel = new StackPanel { Name = "panel", Children = { label } };
            var before = WinUiTreeFingerprint.Capture([panel]);

            label.Text = "after";
            panel.Children.Add(new Button { Name = "added" });
            var after = WinUiTreeFingerprint.Capture([panel]);
            var digest = WinUiChangeDiff.Diff(before, after, [], 0, null, 12);

            Assert.Contains(digest.NodesAdded, node => node.Name == "added");
            Assert.Contains(digest.PropertyChanges, change =>
                change.Node.Name == "label" && change.Property == "text"
                && change.OldValue == "before" && change.NewValue == "after");
            Assert.Equal(12, digest.SettleMs);
            Assert.Equal(ProtocolDigestRules.AttributionNote, digest.Attribution);

            panel.Children.Remove(label);
            var removed = WinUiChangeDiff.Diff(
                after, WinUiTreeFingerprint.Capture([panel]), [], 0, null, 0);
            Assert.Contains(removed.NodesRemoved, node => node.Name == "label");
            return true;
        });
    }

    [Fact]
    public async Task Diff_Should_Cap_Categories_Preserve_Totals_And_Distinguish_Long_Text_Tails()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var prefix = new string('a', 300);
            var label = new TextBlock { Name = "label", Text = prefix + "old" };
            var panel = new StackPanel { Children = { label } };
            var before = WinUiTreeFingerprint.Capture([panel]);
            label.Text = prefix + "new";
            for (var index = 0; index < 30; index++)
            {
                panel.Children.Add(new TextBlock { Text = $"row {index}" });
            }
            var journal = new[]
            {
                new WinUiTopLevelJournalEntry(1, "popup-opened", "Popup", "menu", DateTimeOffset.UtcNow),
                new WinUiTopLevelJournalEntry(2, "popup-closed", "Popup", "menu", DateTimeOffset.UtcNow),
            };

            var digest = WinUiChangeDiff.Diff(
                before, WinUiTreeFingerprint.Capture([panel]), journal, 600, ["Grid#root"], 0);

            Assert.Equal(ProtocolDigestRules.MaxEntriesPerCategory, digest.NodesAdded.Count);
            Assert.Equal(30, digest.NodesAddedTotal);
            Assert.Equal(600, digest.TopLevelChangesTotal);
            var change = Assert.Single(digest.PropertyChanges, row => row.Property == "text");
            Assert.NotEqual(change.OldValue, change.NewValue);
            Assert.Contains("old", change.OldValue);
            Assert.Contains("new", change.NewValue);
            return true;
        });
    }
}
