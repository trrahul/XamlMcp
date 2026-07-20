using Microsoft.Maui.Controls;

namespace XamlMcp.Maui;

internal static class MauiTargetAgent
{
    public static void RecordServerFault() { }

    public static IMauiAgentServer Start(Application application)
        => throw new PlatformNotSupportedException(
            "XamlMcp.Maui hosting is unavailable for this target.");
}
