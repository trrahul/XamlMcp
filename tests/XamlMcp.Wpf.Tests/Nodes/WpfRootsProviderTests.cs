using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using XamlMcp.Wpf.Nodes;
using Xunit;

namespace XamlMcp.Wpf.Tests.Nodes;

public sealed class WpfRootsProviderTests
{
    [Fact]
    public async Task Roots_Should_Include_Visible_Windows_And_Hwnd_Roots_Once_On_The_Attachment_Dispatcher()
    {
        await using var primary = new WpfStaFixture();
        await using var secondary = new WpfStaFixture();
        Window? visible = null;
        Window? hidden = null;
        Window? foreign = null;
        HwndSource? popupSource = null;
        HwndSource? foreignSource = null;

        try
        {
            await primary.InvokeAsync(() =>
            {
                visible = new Window { Width = 1, Height = 1, ShowActivated = false, Left = -10000 };
                hidden = new Window { Width = 1, Height = 1, ShowActivated = false, Left = -10000 };
                visible.Show();
                popupSource = NewSource("primary-popup", new Border { Name = "popupRoot" });
                return 0;
            });
            await secondary.InvokeAsync(() =>
            {
                foreign = new Window { Width = 1, Height = 1, ShowActivated = false, Left = -10000 };
                foreign.Show();
                foreignSource = NewSource("foreign-popup", new Border());
                return 0;
            });

            var provider = new WpfRootsProvider(
                primary.Dispatcher,
                () => [visible!, hidden!, foreign!],
                () => [popupSource!, popupSource!, foreignSource!]);
            var roots = await primary.InvokeAsync(provider.GetRoots);

            Assert.Equal(2, roots.Count);
            Assert.Contains(visible, roots);
            Assert.Contains(popupSource!.RootVisual, roots);
            Assert.DoesNotContain(hidden, roots);
            Assert.DoesNotContain(foreign, roots);
            Assert.DoesNotContain(foreignSource!.RootVisual, roots);
        }
        finally
        {
            await primary.InvokeAsync(() =>
            {
                visible?.Close();
                hidden?.Close();
                popupSource?.Dispose();
                return 0;
            });
            await secondary.InvokeAsync(() =>
            {
                foreign?.Close();
                foreignSource?.Dispose();
                return 0;
            });
        }
    }

    private static HwndSource NewSource(string name, Visual root)
        => new(new HwndSourceParameters(name) { Width = 1, Height = 1, WindowStyle = 0 })
        {
            RootVisual = root,
        };
}
