using XamlMcp.Agent.Hosting;
using Xunit;

namespace XamlMcp.Tests.Hosting;

public sealed class VersionedJournalTests
{
    private sealed record Entry(string Kind);

    [Fact]
    public void Recording_Entries_Should_Increment_Version_Monotonically()
    {
        var journal = new VersionedJournal<Entry>();
        Assert.Equal(0, journal.Version);

        journal.Record(new Entry("a"));
        Assert.Equal(1, journal.Version);

        journal.Record(new Entry("b"));
        Assert.Equal(2, journal.Version);
    }

    [Fact]
    public void Recording_Past_Capacity_Should_Evict_The_Oldest_Entries()
    {
        var journal = new VersionedJournal<Entry>(retainedEntries: 3);

        for (var i = 0; i < 5; i++)
        {
            journal.Record(new Entry(i.ToString()));
        }

        var (entries, total) = journal.Since(0, maxEntries: 10);
        Assert.Equal(3, entries.Count);
        Assert.Equal("2", entries[0].Kind);
        Assert.Equal("4", entries[^1].Kind);
        Assert.Equal(5, total);
    }

    [Fact]
    public void Since_Should_Slice_By_Baseline_And_Cap_While_Reporting_The_True_Total()
    {
        var journal = new VersionedJournal<Entry>();
        for (var i = 0; i < 10; i++)
        {
            journal.Record(new Entry(i.ToString()));
        }

        var (entries, total) = journal.Since(baseline: 5, maxEntries: 2);

        Assert.Equal(2, entries.Count);
        Assert.Equal("5", entries[0].Kind);
        Assert.Equal("6", entries[1].Kind);
        Assert.Equal(5, total);
    }

    [Fact]
    public void Since_With_A_Baseline_Equal_To_The_Current_Version_Should_Return_Nothing()
    {
        var journal = new VersionedJournal<Entry>();
        journal.Record(new Entry("a"));

        var (entries, total) = journal.Since(journal.Version, maxEntries: 10);

        Assert.Empty(entries);
        Assert.Equal(0, total);
    }

    [Fact]
    public void Subscription_Dispose_Should_Be_Safe_To_Call_Twice()
    {
        var unsubscribeCalls = 0;
        var subscription = new Subscription(() => unsubscribeCalls++);

        subscription.Dispose();
        subscription.Dispose();

        Assert.Equal(1, unsubscribeCalls);
    }
}
