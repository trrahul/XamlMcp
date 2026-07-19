using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace XamlMcp.Wpf.Tests;

/// <summary>A disposable real WPF dispatcher and hidden HWND hosted on one background STA thread.</summary>
public sealed class WpfStaFixture : IAsyncDisposable
{
    private readonly TaskCompletionSource<Dispatcher> _ready =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread _thread;
    private HwndSource? _source;
    private int _disposed;

    /// <summary>Starts the STA thread and waits until its dispatcher and presentation source exist.</summary>
    public WpfStaFixture()
    {
        _thread = new Thread(RunDispatcher)
        {
            IsBackground = true,
            Name = "XamlMcp.Wpf test dispatcher",
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        Dispatcher = _ready.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
    }

    /// <summary>The fixture's WPF dispatcher.</summary>
    public Dispatcher Dispatcher { get; }

    /// <summary>Managed id of the fixture's owning thread.</summary>
    public int ThreadId => _thread.ManagedThreadId;

    /// <summary>Whether the fixture thread remains alive.</summary>
    public bool IsThreadAlive => _thread.IsAlive;

    /// <summary>Runs a synchronous delegate on the fixture dispatcher.</summary>
    public Task<T> InvokeAsync<T>(Func<T> operation)
        => Dispatcher.InvokeAsync(operation, DispatcherPriority.Normal).Task;

    /// <summary>Runs an asynchronous delegate from the fixture dispatcher.</summary>
    public Task<T> InvokeAsync<T>(Func<Task<T>> operation)
        => Dispatcher.InvokeAsync(operation, DispatcherPriority.Normal).Task.Unwrap();

    /// <summary>Closes presentation sources, shuts down the dispatcher, and joins its thread.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                _source?.Dispose();
                _source = null;
                Dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
            }, DispatcherPriority.Send).Task.WaitAsync(TimeSpan.FromSeconds(5));
        }

        var joined = await Task.Run(() => _thread.Join(TimeSpan.FromSeconds(5)));
        if (!joined)
        {
            throw new TimeoutException("The WPF fixture dispatcher thread did not terminate.");
        }
    }

    private void RunDispatcher()
    {
        try
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            _source = new HwndSource(new HwndSourceParameters("XamlMcp.Wpf test host")
            {
                Width = 1,
                Height = 1,
                WindowStyle = 0,
            })
            {
                RootVisual = new Border { Width = 1, Height = 1 },
            };
            _ready.SetResult(dispatcher);
            Dispatcher.Run();
        }
        catch (Exception exception)
        {
            _ready.TrySetException(exception);
        }
        finally
        {
            _source?.Dispose();
            _source = null;
        }
    }
}
