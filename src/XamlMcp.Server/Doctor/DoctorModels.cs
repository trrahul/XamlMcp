namespace XamlMcp.Server.Doctor;

internal enum DoctorState
{
    Pass,
    Warning,
    Fail,
}

internal sealed record DoctorCheck(
    string Id,
    DoctorState State,
    string Message,
    string? Remediation = null);

internal sealed record DoctorReport(
    int SchemaVersion,
    string ServerVersion,
    IReadOnlyList<DoctorCheck> Checks);

internal sealed record DoctorSelector(int? Pid, string? InstanceId);

internal interface IDoctorProbe
{
    IReadOnlyList<string> SensitiveValues { get; }

    DoctorCheck CheckRuntime();

    DoctorCheck CheckDiscoveryDirectory();

    DoctorCheck CheckDesktopInstances();

    Task<IReadOnlyList<DoctorCheck>> CheckAttachmentAsync(
        DoctorSelector selector,
        string? sourceName,
        CancellationToken cancellationToken);

    DoctorCheck CheckDriver();

    Task<DoctorCheck> CheckAdbAsync(CancellationToken cancellationToken);
}
