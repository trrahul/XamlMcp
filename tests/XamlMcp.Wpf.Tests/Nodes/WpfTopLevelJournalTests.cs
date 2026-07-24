using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Threading;
using XamlMcp.Wpf.Nodes;
using Xunit;

namespace XamlMcp.Wpf.Tests.Nodes;

public sealed class WpfTopLevelJournalTests
{
    [Fact]
    public async Task Watching_A_FrameworkContentElement_Should_Record_Its_Name()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(async () =>
        {
            using var host = new HwndSource(new HwndSourceParameters("journal-content-host")
            {
                Width = 10,
                Height = 10,
                WindowStyle = 0,
            });
            var target = new Button { Name = "target" };
            host.RootVisual = target;
            var run = new Run("hi") { Name = "briefRun" };
            var textBlock = new TextBlock();
            textBlock.Inlines.Add(run);
            var popup = new Popup { PlacementTarget = target, Child = textBlock };
            var journal = new WpfTopLevelJournal();
            var baseline = journal.Version;
            using var watch = journal.Watch(run);

            popup.IsOpen = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            popup.IsOpen = false;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var (entries, total) = journal.Since(baseline, maxEntries: 10);

            Assert.Equal(2, total);
            Assert.All(entries, entry => Assert.Equal("briefRun", entry.Name));
            return 0;
        });
    }

    [Fact]
    public async Task Watching_A_Popup_Child_Should_Record_Open_And_Close_Before_The_After_Tree()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(async () =>
        {
            using var host = new HwndSource(new HwndSourceParameters("journal-host")
            {
                Width = 10,
                Height = 10,
                WindowStyle = 0,
            });
            var target = new Button { Name = "target" };
            host.RootVisual = target;
            var child = new Border { Name = "briefPopup" };
            var popup = new Popup { PlacementTarget = target, Child = child };
            var journal = new WpfTopLevelJournal();
            var baseline = journal.Version;
            using var watch = journal.Watch(child);

            popup.IsOpen = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            popup.IsOpen = false;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var (entries, total) = journal.Since(baseline, maxEntries: 10);

            Assert.Equal(2, total);
            Assert.Equal(["popup-opened", "popup-closed"], entries.Select(entry => entry.Kind));
            Assert.All(entries, entry => Assert.Equal("briefPopup", entry.Name));
            return 0;
        });
    }

    [Fact]
    public async Task Journal_Should_Preserve_Total_When_The_Returned_List_Is_Capped()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var journal = new WpfTopLevelJournal();
            journal.Record("window-shown", "Window", "one");
            journal.Record("window-hidden", "Window", "one");
            journal.Record("window-closed", "Window", "one");

            var (entries, total) = journal.Since(0, maxEntries: 2);

            Assert.Equal(3, total);
            Assert.Equal(2, entries.Count);
            return 0;
        });
    }
}
