using Microsoft.Maui.Controls;

namespace XamlMcp.Maui;

internal static class MauiAgentRuntime
{
    private static readonly MauiAgentLifetime s_lifetime = new(
        StartServer,
        static () => Application.Current?.Windows.FirstOrDefault()?.Title,
        static cleanup => AppDomain.CurrentDomain.ProcessExit += (_, _) => cleanup(),
        MauiTargetAgent.RecordServerFault);

    public static void EnsureStarted() => s_lifetime.EnsureStarted();

    public static void Stop() => s_lifetime.Stop();

    private static IMauiAgentServer StartServer()
    {
        var application = Application.Current
            ?? throw new InvalidOperationException(
                "UseXamlMcp requires an initialized MAUI Application.");
        return MauiTargetAgent.Start(application);
    }
}
