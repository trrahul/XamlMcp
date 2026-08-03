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
    public void Record_Should_Redact_Paths_Strip_Controls_And_Bound_Text()
    {
        var journal = new FailureJournal();
        journal.BeginAttachment();
        var message = "Failed at C:\\users\\ada\\secret.xaml\r\n" + new string('x', 600);

        journal.Record("exception", "dispatcher", message, "InvalidOperationException");

        var entry = Assert.Single(journal.Read(new FailuresRequest()).Entries);
        Assert.DoesNotContain("users", entry.Message, StringComparison.OrdinalIgnoreCase);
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
}
