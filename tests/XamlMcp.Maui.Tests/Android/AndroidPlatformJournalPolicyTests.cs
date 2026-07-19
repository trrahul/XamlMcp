using XamlMcp.Maui.Platforms.Android;
using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidPlatformJournalPolicyTests
{
    [Fact]
    public void Journal_Should_Bound_Entries_Paths_And_Slices()
    {
        var journal = new AndroidMauiPlatformJournal(capacity: 2, maxPathLength: 8);
        journal.Record("activity", "/one");
        journal.Record("window", "/two");
        journal.Record("view", "/three-long");

        var slice = journal.Since(0, maxEntries: 1);

        Assert.Equal(3, journal.Version);
        Assert.Single(slice.Entries);
        Assert.Equal(2, slice.Total);
        Assert.Equal("/two", slice.Entries[0].Path);
        Assert.All(journal.Since(0, 10).Entries, entry => Assert.True(entry.Path.Length <= 8));
        var totalsOnly = journal.Since(0, 0);
        Assert.Empty(totalsOnly.Entries);
        Assert.Equal(2, totalsOnly.Total);
    }
}
