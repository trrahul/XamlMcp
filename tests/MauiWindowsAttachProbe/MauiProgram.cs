using XamlMcp.Maui;

namespace MauiWindowsAttachProbe;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
#if DEBUG
        builder.UseXamlMcp();
#endif
        return builder.Build();
    }
}
