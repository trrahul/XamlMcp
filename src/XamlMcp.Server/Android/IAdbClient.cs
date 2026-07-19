namespace XamlMcp.Server.Android;

internal enum AdbDeviceState
{
    Device,
    Offline,
    Unauthorized,
    Unknown,
}

internal sealed record AdbDevice(string Serial, AdbDeviceState State, string? Model);

internal interface IAdbClient
{
    Task<IReadOnlyList<AdbDevice>> ListDevicesAsync(CancellationToken cancellationToken);

    Task<string> ReadPrivateDescriptorAsync(
        string serial,
        string package,
        CancellationToken cancellationToken);

    Task<string> ReadProcessStatAsync(
        string serial,
        string package,
        int devicePid,
        CancellationToken cancellationToken);

    Task<int> CreateForwardAsync(
        string serial,
        int devicePort,
        CancellationToken cancellationToken);

    Task RemoveForwardAsync(
        string serial,
        int hostPort,
        CancellationToken cancellationToken);
}
