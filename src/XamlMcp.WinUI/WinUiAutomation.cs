using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;

namespace XamlMcp.WinUI;

internal static class WinUiAutomation
{
    public static AutomationPeer? TryGetPeer(FrameworkElement element)
    {
        try
        {
            return FrameworkElementAutomationPeer.FromElement(element)
                ?? FrameworkElementAutomationPeer.CreatePeerForElement(element);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static T? TryGetProvider<T>(AutomationPeer? peer, PatternInterface pattern)
        where T : class
        => peer?.GetPattern(pattern) as T ?? peer as T;
}
