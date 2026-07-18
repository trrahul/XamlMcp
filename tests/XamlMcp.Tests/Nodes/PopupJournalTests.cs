using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Nodes;

/// <summary>M7's §8.5 journal on the popup registry: open/close and window show/hide events
/// recorded so a transient popup inside one settle window still reports both transitions.</summary>
public class PopupJournalTests
{
    [Fact]
    public async Task Opening_And_Closing_A_Popup_Should_Journal_Both_Entries()
    {
        var entries = await HeadlessFixture.Dispatch(() =>
        {
            using var registry = new PopupRegistry();
            var panel = new StackPanel();
            var popup = new Popup { Child = new TextBlock { Text = "transient" } };
            panel.Children.Add(popup);
            var window = new Window { Content = panel };
            window.Show();

            var version = registry.JournalVersion;
            popup.IsOpen = true;
            popup.IsOpen = false;

            var journaled = registry.JournalSince(version);
            window.Close();
            return journaled;
        });

        Assert.Equal(2, entries.Count);
        Assert.Equal("popup-opened", entries[0].Kind);
        Assert.Equal("popup-closed", entries[1].Kind);
        Assert.Equal("TextBlock", entries[0].TypeName);
    }

    [Fact]
    public async Task Hiding_A_Window_Should_Journal_Window_Hidden()
    {
        var entries = await HeadlessFixture.Dispatch(() =>
        {
            using var registry = new PopupRegistry();
            var window = new Window();
            window.Show();

            var version = registry.JournalVersion;
            window.Hide();

            var journaled = registry.JournalSince(version);
            window.Close();
            return journaled;
        });

        Assert.Contains(entries, entry => entry.Kind == "window-hidden" && entry.TypeName == "Window");
    }

    [Fact]
    public async Task JournalSince_Should_Not_Return_Entries_Before_The_Version()
    {
        var (firstBatch, secondBatch) = await HeadlessFixture.Dispatch(() =>
        {
            using var registry = new PopupRegistry();
            var panel = new StackPanel();
            var popup = new Popup { Child = new TextBlock() };
            panel.Children.Add(popup);
            var window = new Window { Content = panel };
            window.Show();

            var v0 = registry.JournalVersion;
            popup.IsOpen = true;
            popup.IsOpen = false;
            var v1 = registry.JournalVersion;
            popup.IsOpen = true;

            var first = registry.JournalSince(v0);
            var second = registry.JournalSince(v1);
            window.Close();
            return (first, second);
        });

        Assert.Equal(3, firstBatch.Count);
        var entry = Assert.Single(secondBatch);
        Assert.Equal("popup-opened", entry.Kind);
    }

    [Fact]
    public async Task The_Journal_Should_Cap_At_Capacity()
    {
        var (count, version) = await HeadlessFixture.Dispatch(() =>
        {
            using var registry = new PopupRegistry();
            var panel = new StackPanel();
            var popup = new Popup { Child = new TextBlock() };
            panel.Children.Add(popup);
            var window = new Window { Content = panel };
            window.Show();

            var v0 = registry.JournalVersion;
            for (var i = 0; i < 300; i++)
            {
                popup.IsOpen = true;
                popup.IsOpen = false;
            }

            var retained = registry.JournalSince(v0).Count;
            var journalVersion = registry.JournalVersion - v0;
            window.Close();
            return (retained, journalVersion);
        });

        Assert.True(count <= 256, $"retained {count} entries, expected at most 256");
        Assert.Equal(600, version);
    }
}
