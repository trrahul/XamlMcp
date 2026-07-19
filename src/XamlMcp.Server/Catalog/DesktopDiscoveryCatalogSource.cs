using System.Security.Cryptography;
using System.Text;
using XamlMcp.Protocol;
using XamlMcp.Server.Transport;

namespace XamlMcp.Server.Catalog;

/// <summary>Projects current desktop discovery files into transport-neutral catalog items.</summary>
internal sealed class DesktopDiscoveryCatalogSource(string? directoryOverride) : IAgentCatalogSource
{
    private readonly string? _directoryOverride = directoryOverride;

    public ValueTask<IReadOnlyList<AgentCatalogItem>> ListAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var items = AppCatalog.ListLive(_directoryOverride)
            .Select(ToCatalogItem)
            .ToArray();
        return ValueTask.FromResult<IReadOnlyList<AgentCatalogItem>>(items);
    }

    private static AgentCatalogItem ToCatalogItem(DiscoveryInstanceDto instance)
        => new(
            InstanceId: CreateInstanceId(instance),
            Platform: CurrentPlatform(),
            ProcessName: instance.ProcessName,
            MainWindowTitle: instance.MainWindowTitle,
            FrameworkId: instance.FrameworkId,
            FrameworkVersion: instance.FrameworkVersion,
            StartedUtc: instance.StartedUtc,
            LocalProcessId: instance.Pid,
            LocalProcessStartedUtc: instance.ProcessStartedUtc,
            Device: null,
            Package: null,
            Token: instance.Token,
            Connector: new NamedPipeAgentConnector(instance.PipeName, instance.Pid));

    private static string CreateInstanceId(DiscoveryInstanceDto instance)
    {
        var material = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"desktop\n{instance.Pid}\n{instance.ProcessStartedUtc.Ticks}");
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(material));
        return "desktop-" + Convert.ToBase64String(digest)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string CurrentPlatform()
        => OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsLinux() ? "linux"
            : OperatingSystem.IsMacOS() ? "macos"
            : "desktop";
}
