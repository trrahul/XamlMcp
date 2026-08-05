namespace XamlMcp.Server.Diagnostics;

internal enum DiagnosticsState
{
    Pass,
    Warning,
    Fail,
}

internal sealed record DiagnosticsCheck(
    string Id,
    DiagnosticsState State,
    string Message,
    string? Remediation = null);

internal sealed record DiagnosticsReport(
    int SchemaVersion,
    string ServerVersion,
    IReadOnlyList<DiagnosticsCheck> Checks);

internal sealed record DiagnosticsSelector(int? Pid, string? InstanceId);

internal interface IDiagnosticsProbe
{
    IReadOnlyList<string> SensitiveValues { get; }

    DiagnosticsCheck CheckRuntime();

    DiagnosticsCheck CheckDiscoveryDirectory();

    DiagnosticsCheck CheckDesktopInstances();

    Task<IReadOnlyList<DiagnosticsCheck>> CheckAttachmentAsync(
        DiagnosticsSelector selector,
        string? sourceName,
        CancellationToken cancellationToken);

    DiagnosticsCheck CheckDriver();

    Task<DiagnosticsCheck> CheckAdbAsync(CancellationToken cancellationToken);
}
