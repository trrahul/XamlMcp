using Microsoft.UI.Xaml;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace XamlMcp.WinUI.Tests;

public sealed class FixtureLifetimeTests
{
    [Fact]
    public async Task Fixture_Should_Create_A_Window_On_Its_Dispatcher()
    {
        var fixture = WinUiDispatcherFixture.Shared;

        var evidence = await fixture.InvokeAsync(window => new
        {
            HasThreadAccess = window.DispatcherQueue.HasThreadAccess,
            Content = window.Content,
            ThreadId = Environment.CurrentManagedThreadId,
        });

        Assert.True(evidence.HasThreadAccess);
        Assert.IsAssignableFrom<FrameworkElement>(evidence.Content);
        Assert.Equal(fixture.ThreadId, evidence.ThreadId);

        Assert.True(fixture.IsThreadAlive);
    }
}
