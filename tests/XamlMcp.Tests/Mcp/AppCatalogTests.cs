using System.Diagnostics;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Server;
using Xunit;

namespace XamlMcp.Tests.Mcp;

public class AppCatalogTests
{
    private static DiscoveryInstanceDto Instance(int pid, DateTime processStartedUtc, string token = "t")
        => new(
            SchemaVersion: ProtocolInfo.DiscoverySchemaVersion,
            Pid: pid,
            ProcessStartedUtc: processStartedUtc,
            PipeName: $"xamlmcp.{pid}",
            Token: token,
            ProcessName: "App",
            MainWindowTitle: null,
            StartedUtc: DateTime.UtcNow,
            FrameworkId: "avalonia",
            FrameworkVersion: "11.3.18");

    [Fact]
    public void A_Dead_Pid_Entry_Should_Be_Pruned_And_Its_File_Deleted()
    {
        using var temp = new TempDiscoveryDirectory();

        int deadPid;
        using (var process = Process.Start(new ProcessStartInfo("dotnet", "--version")
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        })!)
        {
            process.WaitForExit();
            deadPid = process.Id;
        }

        McpTestSupport.WriteInstance(temp.Path, Instance(deadPid, DateTime.UtcNow));

        var live = AppCatalog.ListLive(temp.Path);

        Assert.Empty(live);
        Assert.False(File.Exists(Path.Combine(temp.Path, $"{deadPid}.json")));
    }

    [Fact]
    public void A_Live_Entry_With_Matching_Start_Time_Should_Be_Listed()
    {
        using var temp = new TempDiscoveryDirectory();

        var pid = Environment.ProcessId;
        DateTime startTimeUtc;
        using (var current = Process.GetCurrentProcess())
        {
            startTimeUtc = current.StartTime.ToUniversalTime();
        }

        McpTestSupport.WriteInstance(temp.Path, Instance(pid, startTimeUtc));

        var live = AppCatalog.ListLive(temp.Path);

        Assert.Single(live);
        Assert.Equal(pid, live[0].Pid);
        Assert.True(File.Exists(Path.Combine(temp.Path, $"{pid}.json")));
    }

    [Fact]
    public void A_Reused_Pid_With_A_Different_Start_Time_Should_Be_Pruned()
    {
        using var temp = new TempDiscoveryDirectory();

        var pid = Environment.ProcessId;
        DateTime startTimeUtc;
        using (var current = Process.GetCurrentProcess())
        {
            startTimeUtc = current.StartTime.ToUniversalTime();
        }

        var shifted = startTimeUtc - TimeSpan.FromHours(1);
        McpTestSupport.WriteInstance(temp.Path, Instance(pid, shifted));

        var live = AppCatalog.ListLive(temp.Path);

        Assert.Empty(live);
        Assert.False(File.Exists(Path.Combine(temp.Path, $"{pid}.json")));
    }

    [Fact]
    public void A_File_Whose_Name_Does_Not_Match_Its_Pid_Should_Be_Pruned()
    {
        using var temp = new TempDiscoveryDirectory();

        var pid = Environment.ProcessId;
        DateTime startTimeUtc;
        using (var current = Process.GetCurrentProcess())
        {
            startTimeUtc = current.StartTime.ToUniversalTime();
        }

        McpTestSupport.WriteInstance(temp.Path, Instance(pid, startTimeUtc), fileNamePid: 999999);

        var live = AppCatalog.ListLive(temp.Path);

        Assert.Empty(live);
        Assert.False(File.Exists(Path.Combine(temp.Path, "999999.json")));
    }

    [Fact]
    public void Pruning_Should_Not_Delete_A_File_Replaced_By_A_New_Token()
    {
        using var temp = new TempDiscoveryDirectory();

        var path = Path.Combine(temp.Path, "424242.json");
        var deadInstance = Instance(424242, DateTime.UtcNow, token: "old-token");
        File.WriteAllText(path, JsonSerializer.Serialize(deadInstance, InspectorJson.Options));

        // Simulate the race the guard exists for: between a pruning decision and the actual
        // delete, the pid was reused and a fresh agent wrote a new discovery file - a new
        // token - at the same path.
        var replacement = deadInstance with { Token = "new-token" };
        File.WriteAllText(path, JsonSerializer.Serialize(replacement, InspectorJson.Options));

        AppCatalog.DeleteIfUnchanged(path, deadInstance.Pid, deadInstance.Token);

        Assert.True(File.Exists(path));
    }
}
