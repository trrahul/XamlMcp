using System.Diagnostics;
using System.Windows.Threading;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Wpf.Diagnostics;

internal static class WpfFailureMonitor
{
    public static IDisposable Start(FailureJournal journal, Dispatcher? dispatcher)
    {
        ArgumentNullException.ThrowIfNull(journal);
        // WPF suppresses its internal AvTrace sources unless tracing has been refreshed,
        // even when a listener is added programmatically afterward.
        PresentationTraceSources.Refresh();
        var source = PresentationTraceSources.DataBindingSource;
        var listener = new FailureTraceListener(journal);
        var previousLevel = source.Switch.Level;
        var enabledLevel = previousLevel | SourceLevels.Warning;
        source.Listeners.Add(listener);
        source.Switch.Level = enabledLevel;

        void OnUnhandled(object? _, DispatcherUnhandledExceptionEventArgs args)
            => RecordDispatcherException(journal, args.Exception);

        if (dispatcher is not null)
        {
            dispatcher.UnhandledException += OnUnhandled;
        }

        return new Subscription(() =>
        {
            if (dispatcher is not null)
            {
                dispatcher.UnhandledException -= OnUnhandled;
            }
            source.Listeners.Remove(listener);
            listener.Dispose();
            if (source.Switch.Level == enabledLevel)
            {
                source.Switch.Level = previousLevel;
            }
        });
    }

    internal static void RecordDispatcherException(FailureJournal journal, Exception exception)
        => journal.Record(
            "exception",
            "dispatcher-unhandled",
            "Unhandled dispatcher exception.",
            exception.GetType().Name);

    private sealed class FailureTraceListener(FailureJournal journal) : TraceListener
    {
        public override void TraceEvent(
            TraceEventCache? eventCache,
            string source,
            TraceEventType eventType,
            int id,
            string? message)
        {
            if (eventType is TraceEventType.Critical or TraceEventType.Error or TraceEventType.Warning)
            {
                Record(message);
            }
        }

        public override void Write(string? message) => Record(message);
        public override void WriteLine(string? message) => Record(message);

        private void Record(string? message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            journal.Record("binding", Classify(message), message, null);
        }

        private static string Classify(string message)
        {
            if (message.Contains("convert", StringComparison.OrdinalIgnoreCase))
            {
                return "converter-error";
            }
            if (message.Contains("find", StringComparison.OrdinalIgnoreCase)
                || message.Contains("resolve", StringComparison.OrdinalIgnoreCase)
                || message.Contains("property", StringComparison.OrdinalIgnoreCase))
            {
                return "path-error";
            }
            return "binding-error";
        }
    }
}
