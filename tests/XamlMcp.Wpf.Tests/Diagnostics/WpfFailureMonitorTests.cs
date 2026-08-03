using System.Diagnostics;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Wpf.Diagnostics;
using Xunit;

namespace XamlMcp.Wpf.Tests.Diagnostics;

public sealed class WpfFailureMonitorTests
{
    [Fact]
    public void Binding_Trace_Should_Be_Captured_Without_Removing_Existing_Listeners()
    {
        var source = PresentationTraceSources.DataBindingSource;
        var existing = new CountingListener();
        source.Listeners.Add(existing);
        var journal = new FailureJournal();
        journal.BeginAttachment();

        try
        {
            using var monitor = WpfFailureMonitor.Start(journal, dispatcher: null);
            source.TraceEvent(TraceEventType.Warning, 0, "Cannot find property 'MissingName'.");
            source.Flush();

            var entry = Assert.Single(journal.Read(new FailuresRequest()).Entries);
            Assert.Equal("binding", entry.Kind);
            Assert.Equal("path-error", entry.Category);
            Assert.True(existing.WriteCount > 0);
        }
        finally
        {
            source.Listeners.Remove(existing);
        }
    }

    [Fact]
    public void Dispatcher_Exception_Should_Record_Type_And_Redacted_Message()
    {
        var journal = new FailureJournal();
        journal.BeginAttachment();

        WpfFailureMonitor.RecordDispatcherException(
            journal,
            new InvalidOperationException("bad state at C:\\private\\View.xaml"));

        var entry = Assert.Single(journal.Read(new FailuresRequest()).Entries);
        Assert.Equal("exception", entry.Kind);
        Assert.Equal("dispatcher-unhandled", entry.Category);
        Assert.Equal(nameof(InvalidOperationException), entry.SourceType);
        Assert.Equal("Unhandled dispatcher exception.", entry.Message);
        Assert.DoesNotContain("bad state", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Binding_Trace_Should_Redact_Quoted_Source_Values()
    {
        var source = PresentationTraceSources.DataBindingSource;
        var journal = new FailureJournal();
        journal.BeginAttachment();

        using var monitor = WpfFailureMonitor.Start(journal, dispatcher: null);
        source.TraceEvent(
            TraceEventType.Warning,
            0,
            "ConvertBack cannot convert value 'hunter2' (type 'String').");
        source.Flush();

        var entry = Assert.Single(journal.Read(new FailuresRequest()).Entries);
        Assert.Equal("converter-error", entry.Category);
        Assert.DoesNotContain("hunter2", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("String", entry.Message, StringComparison.Ordinal);
        Assert.Contains("<redacted>", entry.Message, StringComparison.Ordinal);
    }

    private sealed class CountingListener : TraceListener
    {
        public int WriteCount { get; private set; }
        public override void Write(string? message) => WriteCount++;
        public override void WriteLine(string? message) => WriteCount++;
    }
}
