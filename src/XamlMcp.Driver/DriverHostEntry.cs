using XamlMcp.Driver.Contracts;
using XamlMcp.Driver.Preflight;
using XamlMcp.Driver.Uia;
using XamlMcp.Driver.Win32;

namespace XamlMcp.Driver;

/// Reflection entry point: the server's DriverHostFactory loads this assembly from
/// its driver/ payload folder and calls Create - keep the name and signature stable.
public static class DriverHostEntry
{
    public static IDriverHost Create(IReadOnlyList<string> fileRoots)
        => new DriverService(
            new WindowEnumerator(),
            new FlaUiSurface(),
            new WindowsDriverPreflight(),
            new ProcessMonitor(),
            DriverOptions.Default with { FileRoots = fileRoots });
}
