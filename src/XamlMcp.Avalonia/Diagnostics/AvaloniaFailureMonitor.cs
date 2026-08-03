using Avalonia.Logging;
using Avalonia.Threading;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Avalonia.Diagnostics;

internal static class AvaloniaFailureMonitor
{
    public static IDisposable Start(FailureJournal journal)
    {
        ArgumentNullException.ThrowIfNull(journal);
        var previous = Logger.Sink;
        var forwarding = new FailureLogSink(previous, journal);
        Logger.Sink = forwarding;

        void OnUnhandled(object? _, DispatcherUnhandledExceptionEventArgs args)
            => RecordDispatcherException(journal, args.Exception);

        Dispatcher.UIThread.UnhandledException += OnUnhandled;
        return new Subscription(() =>
        {
            Dispatcher.UIThread.UnhandledException -= OnUnhandled;
            if (ReferenceEquals(Logger.Sink, forwarding))
            {
                Logger.Sink = previous;
            }
        });
    }

    internal static void RecordDispatcherException(FailureJournal journal, Exception exception)
        => journal.Record(
            "exception",
            "dispatcher-unhandled",
            exception.Message,
            exception.GetType().Name);

    private sealed class FailureLogSink(ILogSink? inner, FailureJournal journal) : ILogSink
    {
        public bool IsEnabled(LogEventLevel level, string area)
            => ShouldCapture(level, area) || inner?.IsEnabled(level, area) == true;

        public void Log(
            LogEventLevel level,
            string area,
            object? source,
            string messageTemplate)
            => Log(level, area, source, messageTemplate, []);

        public void Log(
            LogEventLevel level,
            string area,
            object? source,
            string messageTemplate,
            params object?[] propertyValues)
        {
            if (ShouldCapture(level, area))
            {
                var details = propertyValues.Length == 0
                    ? messageTemplate
                    : $"{messageTemplate} [{string.Join(", ", propertyValues.Select(value => value?.ToString()))}]";
                journal.Record(
                    "binding",
                    Classify(details),
                    details,
                    source?.GetType().Name);
            }

            if (inner?.IsEnabled(level, area) == true)
            {
                inner.Log(level, area, source, messageTemplate, propertyValues);
            }
        }

        private static bool ShouldCapture(LogEventLevel level, string area)
            => string.Equals(area, LogArea.Binding, StringComparison.Ordinal)
                && level >= LogEventLevel.Warning;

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
