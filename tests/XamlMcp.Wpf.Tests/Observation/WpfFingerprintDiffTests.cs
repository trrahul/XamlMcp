using System.Windows;
using System.Windows.Controls;
using XamlMcp.Protocol;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Observation;
using Xunit;

namespace XamlMcp.Wpf.Tests.Observation;

public sealed class WpfFingerprintDiffTests
{
    [Fact]
    public async Task Diff_Should_Report_Structural_And_Selected_Property_Changes_With_Stable_Paths()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var label = new TextBlock { Name = "label", Text = "before" };
            var panel = new StackPanel { Name = "panel", Children = { label } };
            var before = WpfTreeFingerprint.Capture([panel]);

            label.Text = "after";
            label.IsEnabled = false;
            panel.Children.Add(new Button { Name = "added" });
            var after = WpfTreeFingerprint.Capture([panel]);
            var digest = WpfChangeDiff.Diff(before, after, [], 0, null, 12);

            Assert.Contains(digest.NodesAdded,
                node => node.Name == "added" && node.Path.Contains("/Button#added", StringComparison.Ordinal));
            Assert.Contains(digest.PropertyChanges,
                change => change.Node.Name == "label" && change.Property == "text"
                    && change.OldValue == "before" && change.NewValue == "after");
            Assert.Contains(digest.PropertyChanges,
                change => change.Node.Name == "label" && change.Property == "isEnabled"
                    && change.NewValue == "false");
            Assert.Equal(12, digest.SettleMs);
            Assert.Equal(ProtocolDigestRules.AttributionNote, digest.Attribution);

            panel.Children.Remove(label);
            var removed = WpfChangeDiff.Diff(
                after,
                WpfTreeFingerprint.Capture([panel]),
                [],
                0,
                null,
                0);
            Assert.Contains(removed.NodesRemoved, node => node.Name == "label");
            return 0;
        });
    }

    [Fact]
    public async Task Diff_Should_Cap_Lists_Preserve_Totals_And_Map_The_Transient_Journal()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var panel = new StackPanel();
            var before = WpfTreeFingerprint.Capture([panel]);
            for (var index = 0; index < 30; index++)
            {
                panel.Children.Add(new TextBlock { Text = $"row {index}" });
            }
            var after = WpfTreeFingerprint.Capture([panel]);
            var journal = new[]
            {
                new WpfTopLevelJournalEntry(1, "popup-opened", "Popup", "menu", DateTimeOffset.UtcNow),
                new WpfTopLevelJournalEntry(2, "popup-closed", "Popup", "menu", DateTimeOffset.UtcNow),
            };

            var digest = WpfChangeDiff.Diff(before, after, journal, 600, ["Window#main"], 0);

            Assert.Equal(ProtocolDigestRules.MaxEntriesPerCategory, digest.NodesAdded.Count);
            Assert.Equal(30, digest.NodesAddedTotal);
            Assert.Equal(2, digest.TopLevelChanges.Count);
            Assert.Equal(600, digest.TopLevelChangesTotal);
            Assert.Equal(["Window#main"], digest.RenderChanged);
            return 0;
        });
    }

    [Fact]
    public async Task Tail_Only_Text_Changes_Should_Stay_Distinguishable_In_The_Bounded_Digest()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var prefix = new string('a', 300);
            var label = new TextBlock { Name = "label", Text = prefix + "old" };
            var before = WpfTreeFingerprint.Capture([label]);
            label.Text = prefix + "new";
            var after = WpfTreeFingerprint.Capture([label]);

            var change = Assert.Single(
                WpfChangeDiff.Diff(before, after, [], 0, null, 0).PropertyChanges,
                row => row.Property == "text");

            Assert.NotEqual(change.OldValue, change.NewValue);
            Assert.Contains("old", change.OldValue);
            Assert.Contains("new", change.NewValue);
            Assert.True(change.OldValue!.Length <= WpfNodeText.DisplayLimit + 2);
            return 0;
        });
    }

    [Fact]
    public async Task Capture_Should_Mark_An_Over_Cap_Tree_As_Truncated()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var panel = new StackPanel();
            for (var index = 0; index < WpfTreeFingerprint.MaxNodes + 10; index++)
            {
                panel.Children.Add(new TextBlock());
            }

            var fingerprint = WpfTreeFingerprint.Capture([panel]);

            Assert.True(fingerprint.Truncated);
            Assert.Equal(WpfTreeFingerprint.MaxNodes, fingerprint.Nodes.Count);
            return 0;
        });
    }
}
