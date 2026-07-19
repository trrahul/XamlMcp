using Microsoft.UI.Xaml;

namespace MauiSampleApp.WinUI;

/// <summary>Windows application entry point for the unpackaged MAUI sample.</summary>
public partial class App : MauiWinUIApplication
{
    public App() => InitializeComponent();

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
