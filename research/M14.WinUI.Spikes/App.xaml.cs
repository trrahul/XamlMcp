using Microsoft.UI.Xaml;

namespace M14.WinUI.Spikes;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
        _ = RunSelectedCaseAsync(_window);
    }

    private static async Task RunSelectedCaseAsync(MainWindow window)
    {
        await window.WaitForLoadedAsync();

        var arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
        var caseId = arguments.ElementAtOrDefault(0) ?? "harness-smoke";
        var outputPath = arguments.ElementAtOrDefault(1) ??
            Path.Combine("artifacts", "m14", $"{caseId}.jsonl");
        var deploymentMode = arguments.ElementAtOrDefault(2) ?? "unpackaged";

        var windows = new WindowRegistry();
        windows.Register(window);
        var runner = new SpikeRunner([
            new Cases.HarnessSmokeCase(),
            new Cases.LifecycleAndWindowsCase(),
            new Cases.TreeAndPopupCase(),
            new Cases.DispatcherCase(),
            new Cases.DependencyPropertiesCase(),
            new Cases.StylesResourcesStatesCase(),
            new Cases.RenderingCase(),
            new Cases.InputCase(),
            new Cases.AutomationAndCommandsCase(),
            new Cases.AssetsCase(),
            new Cases.ObservationCase(),
            new Cases.HostingBoundaryCase(),
        ]);
        var exitCode = await runner.RunAsync(
            caseId,
            new SpikeContext(window, window.RootElement, windows, deploymentMode),
            outputPath,
            CancellationToken.None);

        window.Close();
        Environment.Exit(exitCode);
    }
}
