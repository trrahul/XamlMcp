using XamlMcp.Maui.Platform;
using XamlMcp.Maui.Platforms.Windows;
using Xunit;

namespace XamlMcp.Maui.Tests.Windows;

public sealed class WindowsMauiInputBackendTests
{
    [Fact]
    public void Backend_Should_Declare_The_Raw_Mechanism()
    {
        var journal = new MauiPlatformJournal();
        var backend = new WindowsMauiInputBackend(
            new WindowsMauiWindowRegistry(journal),
            journal);

        Assert.True(backend.SupportsRaw);
        Assert.Equal("raw", backend.Mechanism);
    }

}
