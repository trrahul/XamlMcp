using XamlMcp.Driver.Contracts;
using XamlMcp.Driver.Preflight;
using XamlMcp.Driver.Uia;
using XamlMcp.Driver.Win32;

namespace XamlMcp.Driver;

/// Reflection entry point loaded by name from the driver payload folder; keep this signature stable.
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
