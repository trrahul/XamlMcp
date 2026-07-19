using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.DynamicDependency;

namespace XamlMcp.WinUI.Tests;

/// <summary>Owns one real unpackaged WinUI application, Window, and UI thread for live tests.</summary>
public sealed class WinUiDispatcherFixture
{
    private static readonly Lazy<WinUiDispatcherFixture> s_shared = new(() => new());
    private readonly TaskCompletionSource<Window> _ready =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread _thread;
    private Application? _application;
    private Window? _window;

    /// <summary>The process-scoped WinUI runtime used by all live tests.</summary>
    public static WinUiDispatcherFixture Shared => s_shared.Value;

    /// <summary>Starts WinUI and waits for a live Window on its application thread.</summary>
    private WinUiDispatcherFixture()
    {
        _thread = new Thread(RunApplication)
        {
            IsBackground = true,
            Name = "XamlMcp.WinUI test dispatcher",
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        Window = _ready.Task.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
    }

    /// <summary>The fixture's live Window.</summary>
    public Window Window { get; }

    /// <summary>Managed id of the fixture's owning UI thread.</summary>
    public int ThreadId => _thread.ManagedThreadId;

    /// <summary>Whether the fixture thread remains alive.</summary>
    public bool IsThreadAlive => _thread.IsAlive;

    /// <summary>Runs a synchronous delegate on the fixture's DispatcherQueue.</summary>
    public Task<T> InvokeAsync<T>(Func<Window, T> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (Window.DispatcherQueue.HasThreadAccess)
        {
            return Task.FromResult(operation(Window));
        }

        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Window.DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    completion.TrySetResult(operation(Window));
                }
                catch (Exception exception)
                {
                    completion.TrySetException(exception);
                }
            }))
        {
            completion.TrySetException(new InvalidOperationException(
                "The WinUI test DispatcherQueue rejected fixture work."));
        }

        return completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>Runs an asynchronous delegate from the fixture's DispatcherQueue.</summary>
    public Task<T> InvokeAsync<T>(Func<Window, Task<T>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Window.DispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    completion.TrySetResult(await operation(Window));
                }
                catch (Exception exception)
                {
                    completion.TrySetException(exception);
                }
            }))
        {
            completion.TrySetException(new InvalidOperationException(
                "The WinUI test DispatcherQueue rejected asynchronous fixture work."));
        }

        return completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private void RunApplication()
    {
        try
        {
            Bootstrap.Initialize(0x00020003);
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(initialization =>
            {
                _ = initialization;
                var queue = DispatcherQueue.GetForCurrentThread()
                    ?? throw new InvalidOperationException("WinUI did not create a DispatcherQueue.");
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherQueueSynchronizationContext(queue));

                _application = new FixtureApplication();
                var root = new Grid { Width = 320, Height = 240 };
                var window = new Window
                {
                    Title = "XamlMcp.WinUI test host",
                    Content = root,
                };
                _window = window;
                root.Loaded += (_, _) => _ready.TrySetResult(window);
                window.Activate();
            });
        }
        catch (Exception exception)
        {
            _ready.TrySetException(exception);
        }
    }

    private sealed class FixtureApplication : Application;
}
