using Avalonia.Controls;
using Xunit;

namespace AvaloniaAiInspector.Tests.Compat;

public class HeadlessSessionTests
{
    [Fact]
    public async Task Dispatching_To_The_Headless_Session_Should_Create_And_Show_A_Window()
    {
        var shown = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 200, Height = 100 };
            window.Show();
            var visible = window.IsVisible;
            window.Close();
            return visible;
        });

        Assert.True(shown);
    }

    [Fact]
    public void Loaded_Avalonia_Version_Should_Match_The_Matrix_Pivot()
    {
        var version = HeadlessFixture.LoadedAvaloniaVersion;
        Assert.True(version.Major is 11 or 12, $"unexpected Avalonia major {version}");
    }
}
