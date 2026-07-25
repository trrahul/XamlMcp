using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using XamlMcp.WinUI.Observation;
using Xunit;

namespace XamlMcp.WinUI.Tests.Observation;

public sealed class WinUiTreeFingerprintTests
{
    [Fact]
    public async Task Capture_Should_Report_Provider_State_From_A_Peer_That_Implements_The_Provider_Directly()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var element = new DirectToggleProviderElement();
            root.Children.Add(element);
            try
            {
                root.UpdateLayout();
                var fingerprint = WinUiTreeFingerprint.Capture([root]);
                var facts = Assert.Single(fingerprint.Nodes, pair => ReferenceEquals(pair.Key, element)).Value;

                Assert.True(facts.Properties.TryGetValue("isChecked", out var isChecked));
                Assert.Equal("true", isChecked);
            }
            finally
            {
                root.Children.Remove(element);
            }
            return true;
        });
    }

    // Models a peer that implements a provider interface directly without routing it through
    // GetPatternCore - the same "peer as T" fallback shape that WinUiActionPatterns.Discover and
    // WinUiActionService.Provider/TryProvider already honor.
    private sealed class DirectToggleProviderElement : FrameworkElement
    {
        public bool IsOn { get; set; } = true;

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(DirectToggleProviderElement owner)
            : FrameworkElementAutomationPeer(owner), IToggleProvider
        {
            public ToggleState ToggleState => owner.IsOn ? ToggleState.On : ToggleState.Off;

            public void Toggle() => owner.IsOn = !owner.IsOn;
        }
    }
}
