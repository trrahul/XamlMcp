using Microsoft.UI.Xaml.Controls.Primitives;
using XamlMcp.WinUI.Observation;
using Xunit;

namespace XamlMcp.WinUI.Tests.Observation;

public sealed class WinUiTopLevelJournalTests
{
    [Fact]
    public async Task Journal_Should_Retain_Transient_Popup_Open_And_Close_Events()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Microsoft.UI.Xaml.Controls.Grid>(window.Content);
            var popup = new Popup
            {
                XamlRoot = root.XamlRoot,
                Child = new Microsoft.UI.Xaml.Controls.Border { Name = "briefPopup", Width = 10, Height = 10 },
            };
            var journal = new WinUiTopLevelJournal();
            using var watch = journal.Watch(popup);
            var baseline = journal.Version;

            popup.IsOpen = true;
            await Task.Delay(25);
            popup.IsOpen = false;
            await Task.Delay(25);
            var slice = journal.Since(baseline, 20);

            Assert.Equal(2, slice.Total);
            Assert.Collection(slice.Entries,
                opened => Assert.Equal("popup-opened", opened.Kind),
                closed => Assert.Equal("popup-closed", closed.Kind));
            return true;
        });
    }
}
