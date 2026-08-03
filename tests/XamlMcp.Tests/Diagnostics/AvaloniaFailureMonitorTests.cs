using Avalonia.Logging;
using XamlMcp.Agent.Hosting;
using XamlMcp.Avalonia.Diagnostics;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Diagnostics;

public sealed class AvaloniaFailureMonitorTests
{
    [Fact]
    public void Binding_Log_Should_Be_Captured_And_Forwarded_To_The_Application_Sink()
    {
        var previous = Logger.Sink;
        var applicationSink = new CapturingSink();
        Logger.Sink = applicationSink;
        var journal = new FailureJournal();
        journal.BeginAttachment();

        try
        {
            using var monitor = AvaloniaFailureMonitor.Start(journal);
            Logger.Sink!.Log(
                LogEventLevel.Warning,
                LogArea.Binding,
                new SourceControl(),
                "Could not find property {Property}",
                "hunter2");

            var entry = Assert.Single(journal.Read(new FailuresRequest()).Entries);
            Assert.Equal("binding", entry.Kind);
            Assert.Equal("path-error", entry.Category);
            Assert.Equal(nameof(SourceControl), entry.SourceType);
            Assert.Contains("{Property}", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("hunter2", entry.Message, StringComparison.Ordinal);
            Assert.Equal(1, applicationSink.LogCount);
        }
        finally
        {
            Logger.Sink = previous;
        }
    }

    [Fact]
    public void Dispatcher_Exception_Should_Record_Type_And_Message_Without_A_Stack_Trace()
    {
        var journal = new FailureJournal();
        journal.BeginAttachment();

        AvaloniaFailureMonitor.RecordDispatcherException(
            journal,
            new InvalidOperationException("bad state at C:\\private\\View.axaml"));

        var entry = Assert.Single(journal.Read(new FailuresRequest()).Entries);
        Assert.Equal("exception", entry.Kind);
        Assert.Equal("dispatcher-unhandled", entry.Category);
        Assert.Equal(nameof(InvalidOperationException), entry.SourceType);
        Assert.Equal("Unhandled dispatcher exception.", entry.Message);
        Assert.DoesNotContain("bad state", entry.Message, StringComparison.Ordinal);
    }

    private sealed class SourceControl;

    private sealed class CapturingSink : ILogSink
    {
        public int LogCount { get; private set; }

        public bool IsEnabled(LogEventLevel level, string area) => true;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate)
            => LogCount++;

        public void Log(
            LogEventLevel level,
            string area,
            object? source,
            string messageTemplate,
            params object?[] propertyValues)
            => LogCount++;
    }
}
