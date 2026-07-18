using System.Reflection;
using System.Runtime.Loader;
using XamlMcp.Driver.Contracts;

namespace XamlMcp.Server;

/// <summary>
/// Builds the driver seam: on Windows with --enable-driver, loads XamlMcp.Driver.dll from the
/// driver/ folder beside the server (design §Packaging); everywhere else, a NullDriverHost.
/// </summary>
public static class DriverHostFactory
{
    /// <summary>The driver host, or a NullDriverHost naming why driver tools are unavailable.</summary>
    public static IDriverHost Create(bool enabled, IReadOnlyList<string> fileRoots)
    {
        if (!enabled)
        {
            return new NullDriverHost("start the server with --enable-driver to use driver tools.");
        }

        if (!OperatingSystem.IsWindows())
        {
            return new NullDriverHost("driver tools are Windows-only.");
        }

        var driverDirectory = Path.Combine(AppContext.BaseDirectory, "driver");
        var driverPath = Path.Combine(driverDirectory, "XamlMcp.Driver.dll");
        if (!File.Exists(driverPath))
        {
            return new NullDriverHost("the driver payload is missing beside the server executable.");
        }

        // Contracts resolves from beside the server (already loaded); this handler only
        // fires for the driver's own dependencies (FlaUI et al.) living in driver/.
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            var candidate = Path.Combine(driverDirectory, name.Name + ".dll");
            return File.Exists(candidate) ? context.LoadFromAssemblyPath(candidate) : null;
        };

        // A present-but-broken payload (partial copy, quarantined dependency) degrades to the
        // null host exactly like a missing one - it must never take the whole server down.
        try
        {
            var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(driverPath);
            var entry = assembly.GetType("XamlMcp.Driver.DriverHostEntry")
                ?? throw new InvalidOperationException("XamlMcp.Driver.dll exposes no DriverHostEntry type.");
            var create = entry.GetMethod("Create", BindingFlags.Public | BindingFlags.Static)
                ?? throw new InvalidOperationException("DriverHostEntry exposes no static Create method.");
            return (IDriverHost)create.Invoke(null, [fileRoots])!;
        }
        catch (Exception ex)
        {
            return new NullDriverHost($"the driver payload failed to load: {ex.GetBaseException().Message}");
        }
    }

    /// <summary>Whether --enable-driver was passed.</summary>
    public static bool ParseEnableDriver(string[] args) => args.Contains("--enable-driver");

    /// <summary>Parses --driver-file-roots (';'-separated); missing/empty falls back to the user profile.</summary>
    public static IReadOnlyList<string> ParseFileRoots(string[] args)
    {
        string[] defaultRoots = [Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)];
        var index = Array.IndexOf(args, "--driver-file-roots");
        if (index < 0 || index == args.Length - 1)
        {
            return defaultRoots;
        }

        var roots = args[index + 1].Split(
            ';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return roots.Length == 0 ? defaultRoots : roots;
    }
}
