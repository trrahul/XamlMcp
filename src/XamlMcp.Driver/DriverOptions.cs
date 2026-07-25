namespace XamlMcp.Driver;

/// <summary>Driver limits: allowed filesystem roots and bounded waits.</summary>
public sealed record DriverOptions(
    IReadOnlyList<string> FileRoots,
    TimeSpan DefaultWait,
    TimeSpan MaxWait,
    TimeSpan PollInterval,
    TimeSpan CloseSettleDelay)
{
    public static DriverOptions Default { get; } = new(
        [Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)],
        DefaultWait: TimeSpan.FromSeconds(5),
        MaxWait: TimeSpan.FromSeconds(30),
        PollInterval: TimeSpan.FromMilliseconds(200),
        CloseSettleDelay: TimeSpan.FromMilliseconds(500));
}
