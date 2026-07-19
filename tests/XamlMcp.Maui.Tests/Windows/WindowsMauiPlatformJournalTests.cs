using XamlMcp.Maui.Platforms.Windows;
using Xunit;

namespace XamlMcp.Maui.Tests.Windows;

public sealed class WindowsMauiPlatformJournalTests
{
    [Fact]
    public void Since_Should_Return_Bounded_Entries_After_The_Requested_Version()
    {
        var journal = new WindowsMauiPlatformJournal(capacity: 3);

        journal.Record("window-created", "/windows/0");
        var first = journal.Version;
        journal.Record("window-activated", "/windows/0");
        journal.Record("window-closed", "/windows/0");
        journal.Record("window-created", "/windows/1");

        var slice = journal.Since(first, maxEntries: 2);

        Assert.Equal(3, slice.Total);
        Assert.Equal(2, slice.Entries.Count);
        Assert.Equal(["window-activated", "window-closed"],
            slice.Entries.Select(entry => entry.Kind));
        Assert.All(slice.Entries, entry => Assert.True(entry.Version > first));
    }

    [Fact]
    public void Since_Should_Validate_Bounds_And_Record_Should_Sanitize_Path_Length()
    {
        var journal = new WindowsMauiPlatformJournal();
        journal.Record("changed", new string('x', 5000));

        Assert.Equal(1024, Assert.Single(journal.Since(0, 1).Entries).Path.Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => journal.Since(-1, 1));
        var totalsOnly = journal.Since(0, 0);
        Assert.Empty(totalsOnly.Entries);
        Assert.Equal(1, totalsOnly.Total);
    }
}
