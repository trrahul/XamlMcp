using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Tests.Hosting;

public sealed class FailureJournalTests
{
    [Fact]
    public void Read_Should_Return_Only_Entries_After_The_Action_Cursor()
    {
        var journal = new FailureJournal();
        journal.BeginAttachment();
        journal.Record("binding", "path-error", "before", "TextBlock");
        var actionCursor = journal.Cursor;
        journal.Record("binding", "converter-error", "after", "TextBox");

        var result = journal.Read(new FailuresRequest { Cursor = actionCursor });

        var entry = Assert.Single(result.Entries);
        Assert.Equal("after", entry.Message);
        Assert.Equal(2, entry.Sequence);
        Assert.Equal(2, result.NextCursor.Version);
        Assert.False(result.Truncated);
    }

    [Fact]
    public void New_Attachment_Should_Reject_The_Previous_Attachment_Cursor()
    {
        var journal = new FailureJournal();
        journal.BeginAttachment();
        var oldCursor = journal.Cursor;
        journal.BeginAttachment();

        var error = Assert.Throws<InspectorRpcException>(
            () => journal.Read(new FailuresRequest { Cursor = oldCursor }));

        Assert.Equal(InspectorErrorCode.StaleFailureCursor, error.Code);
    }

    [Fact]
    public void Read_Should_Bound_Entries_And_Report_The_Uncapped_Total()
    {
        var journal = new FailureJournal();
        journal.BeginAttachment();
        var cursor = journal.Cursor;
        for (var index = 0; index < 120; index++)
        {
            journal.Record("binding", "path-error", index.ToString(), null);
        }

        var result = journal.Read(new FailuresRequest
        {
            Cursor = cursor,
            MaxEntries = FailureRules.MaximumMaxEntries,
        });

        Assert.Equal(100, result.Entries.Count);
        Assert.Equal(120, result.Total);
        Assert.True(result.Truncated);
    }

    [Fact]
    public void Read_Should_Page_Without_Skipping_Undelivered_Entries()
    {
        var journal = StartedJournal();
        for (var sequence = 1; sequence <= 300; sequence++)
        {
            journal.Record("binding", "path-error", sequence.ToString(), null);
        }

        FailureCursorDto? cursor = null;
        var delivered = new List<long>();
        for (var page = 0; page < 3; page++)
        {
            var result = journal.Read(new FailuresRequest { Cursor = cursor, MaxEntries = 100 });
            delivered.AddRange(result.Entries.Select(entry => entry.Sequence));
            cursor = result.NextCursor;
        }

        Assert.Equal(Enumerable.Range(1, 300).Select(value => (long)value), delivered);
    }

    [Fact]
    public void Read_Should_Filter_Categories_Before_Paging()
    {
        var journal = StartedJournal();
        journal.Record("binding", "path-error", "one", null);
        journal.Record("binding", "converter-error", "two", null);
        journal.Record("exception", "dispatcher-unhandled", "three", null);

        var result = journal.Read(new FailuresRequest
        {
            Categories = ["path-error", "dispatcher-unhandled"],
            MaxEntries = 1,
        });

        Assert.Equal(2, result.Total);
        Assert.Equal("path-error", Assert.Single(result.Entries).Category);
        Assert.True(result.Truncated);
    }

    [Fact]
    public void Record_Should_Evict_The_Oldest_Entry_Beyond_The_Retention_Bound()
    {
        var journal = StartedJournal();
        for (var sequence = 1; sequence <= 513; sequence++)
        {
            journal.Record("binding", "path-error", sequence.ToString(), null);
        }

        var result = journal.Read(new FailuresRequest { MaxEntries = 100 });

        Assert.Equal(2, result.Entries[0].Sequence);
        Assert.Equal(512, result.Total);
    }

    [Theory]
    [MemberData(nameof(InvalidCategories))]
    public void Read_Should_Reject_Invalid_Category_Filters(IReadOnlyList<string> categories)
    {
        var journal = StartedJournal();

        var error = Assert.Throws<InspectorRpcException>(
            () => journal.Read(new FailuresRequest { Categories = categories }));

        Assert.Equal(InspectorErrorCode.InvalidQuery, error.Code);
    }

    [Fact]
    public void Record_Should_Redact_Paths_Strip_Controls_And_Bound_Text()
    {
        var journal = new FailureJournal();
        journal.BeginAttachment();
        var message = "Failed value 'hunter2' at C:\\users\\ada\\secret.xaml\r\n" + new string('x', 600);

        journal.Record("exception", "dispatcher", message, "InvalidOperationException");

        var entry = Assert.Single(journal.Read(new FailuresRequest()).Entries);
        Assert.DoesNotContain("users", entry.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("hunter2", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', entry.Message);
        Assert.DoesNotContain('\n', entry.Message);
        Assert.True(entry.Message.Length <= FailureRules.MaximumMessageLength + 1);
        Assert.EndsWith("…", entry.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Read_Should_Reject_Query_Limits_Outside_The_Contract(int maxEntries)
    {
        var journal = new FailureJournal();
        journal.BeginAttachment();

        var error = Assert.Throws<InspectorRpcException>(
            () => journal.Read(new FailuresRequest { MaxEntries = maxEntries }));

        Assert.Equal(InspectorErrorCode.InvalidQuery, error.Code);
    }

    public static TheoryData<IReadOnlyList<string>> InvalidCategories => new()
    {
        Array.Empty<string>(),
        Enumerable.Range(0, 17).Select(index => $"category-{index}").ToArray(),
        new[] { new string('x', 65) },
        new[] { "path-error", "path-error" },
        new[] { "" },
    };

    private static FailureJournal StartedJournal()
    {
        var journal = new FailureJournal();
        journal.BeginAttachment();
        return journal;
    }
}
