using Android.OS;
using Microsoft.Maui.Dispatching;
using XamlMcp.Maui.Dispatch;
using XamlMcp.Maui.Platform;

namespace XamlMcp.Maui.Platforms.Android;

/// <summary>Routes shared serialized dispatch semantics through Android's main looper.</summary>
internal sealed class AndroidMauiDispatcher : IMauiPlatformDispatcher
{
    private readonly MauiDispatcher _inner = new(new MainLooperDispatcher());

    public Task<T> RunAsync<T>(
        Func<T> callback,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
        => _inner.RunAsync(callback, timeout, cancellationToken);

    public Task<T> RunAsync<T>(
        Func<CancellationToken, Task<T>> callback,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
        => _inner.RunAsync(callback, timeout, cancellationToken);

    private sealed class MainLooperDispatcher : IDispatcher
    {
        private readonly Looper _looper = Looper.MainLooper
            ?? throw new InvalidOperationException("Android has no main looper.");
        private readonly Handler _handler;

        public MainLooperDispatcher() => _handler = new Handler(_looper);

        public bool IsDispatchRequired => !_looper.IsCurrentThread;

        public bool Dispatch(Action action) => _handler.Post(action);

        public bool DispatchDelayed(TimeSpan delay, Action action)
            => _handler.PostDelayed(action, checked((long)delay.TotalMilliseconds));

        public IDispatcherTimer CreateTimer()
            => throw new NotSupportedException("The inspector does not create dispatcher timers.");
    }
}
