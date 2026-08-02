using XamlMcp.Server.Cli;

namespace XamlMcp.Server.Doctor;

internal sealed class DoctorCommand : ICommandHandler
{
    private readonly string _serverVersion;
    private readonly IDoctorProbe _probe;

    public DoctorCommand(string serverVersion, string? directoryOverride)
        : this(serverVersion, new DoctorChecks(directoryOverride))
    {
    }

    internal DoctorCommand(string serverVersion, IDoctorProbe probe)
    {
        _serverVersion = serverVersion;
        _probe = probe;
    }

    public async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        var json = false;
        var android = false;
        var driver = false;
        int? pid = null;
        string? instanceId = null;
        string? sourceName = null;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--json":
                    json = true;
                    break;
                case "--android":
                    android = true;
                    break;
                case "--driver":
                    driver = true;
                    break;
                case "--pid" when index + 1 < args.Length
                    && int.TryParse(args[++index], out var parsedPid)
                    && parsedPid > 0:
                    pid = parsedPid;
                    break;
                case "--instance" when index + 1 < args.Length:
                    instanceId = args[++index];
                    break;
                case "--source-name" when index + 1 < args.Length:
                    sourceName = args[++index];
                    break;
                default:
                    await error.WriteLineAsync($"unknown option '{args[index]}'").ConfigureAwait(false);
                    return ExitCodes.Usage;
            }
        }

        if (pid is not null && instanceId is not null)
        {
            await error.WriteLineAsync("doctor accepts either --pid or --instance, not both")
                .ConfigureAwait(false);
            return ExitCodes.Usage;
        }
        if (sourceName is not null && pid is null && instanceId is null)
        {
            await error.WriteLineAsync("--source-name requires --pid or --instance")
                .ConfigureAwait(false);
            return ExitCodes.Usage;
        }

        var checks = new List<DoctorCheck>
        {
            _probe.CheckRuntime(),
            new("server-version", DoctorState.Pass, _serverVersion),
            _probe.CheckDiscoveryDirectory(),
            _probe.CheckDesktopInstances(),
        };
        if (pid is not null || instanceId is not null)
        {
            checks.AddRange(await _probe.CheckAttachmentAsync(
                new DoctorSelector(pid, instanceId),
                sourceName,
                cancellationToken).ConfigureAwait(false));
        }
        if (driver)
        {
            checks.Add(_probe.CheckDriver());
        }
        if (android)
        {
            checks.Add(await _probe.CheckAdbAsync(cancellationToken).ConfigureAwait(false));
        }

        var report = new DoctorReport(1, _serverVersion, checks);
        await DoctorRenderer.WriteAsync(
            report, json, _probe.SensitiveValues, output).ConfigureAwait(false);
        return checks.Any(check => check.State == DoctorState.Fail)
            ? ExitCodes.Failure
            : ExitCodes.Success;
    }
}
