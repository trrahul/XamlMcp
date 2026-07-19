namespace XamlMcp.Maui.Platform;

/// <summary>Serializes bounded work on the owning platform UI thread.</summary>
internal interface IMauiPlatformDispatcher
{
    Task<T> RunAsync<T>(
        Func<CancellationToken, Task<T>> callback,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);
}
