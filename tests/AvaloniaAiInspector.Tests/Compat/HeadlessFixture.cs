using Avalonia;
using Avalonia.Headless;
using Avalonia.Skia;
using Avalonia.Themes.Simple;

namespace AvaloniaAiInspector.Tests.Compat;

/// <summary>Headless Avalonia application used by the shared test session.</summary>
public sealed class TestApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new SimpleTheme());
    }

    /// <summary>Entry point convention consumed by <see cref="HeadlessUnitTestSession.StartNew"/>.
    /// Real Skia drawing (not the default stub, whose <c>Save</c> writes nothing) so tests can
    /// assert actual PNG bytes off <see cref="Avalonia.Media.Imaging.RenderTargetBitmap"/>.</summary>
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<TestApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>
/// One shared headless UI session for the whole test run. Framework-agnostic on purpose:
/// Avalonia.Headless.XUnit depends on xunit v2 on the 11.x line and v3 on 12.x, which would
/// break the version matrix; HeadlessUnitTestSession works identically on both.
/// </summary>
public static class HeadlessFixture
{
    private static readonly Lazy<HeadlessUnitTestSession> s_session =
        new(() => HeadlessUnitTestSession.StartNew(typeof(TestApp)));

    /// <summary>Assembly version of the Avalonia actually loaded (pivoted by AvaloniaTestVersion).</summary>
    public static Version LoadedAvaloniaVersion
        => typeof(AvaloniaObject).Assembly.GetName().Version!;

    /// <summary>Runs <paramref name="func"/> on the session's UI thread.</summary>
    public static Task<T> Dispatch<T>(Func<T> func)
        => s_session.Value.Dispatch(func, CancellationToken.None);

    /// <summary>Async variant: the session pumps dispatcher jobs while the body awaits.</summary>
    public static Task<T> Dispatch<T>(Func<Task<T>> func)
        => s_session.Value.Dispatch(func, CancellationToken.None);
}
