using XamlMcp.Server.Attachment;
using XamlMcp.Server.Catalog;
using XamlMcp.Server.Transport;
using Xunit;

namespace XamlMcp.Tests.Mcp;

public sealed class ReplacementAnchorTests
{
    [Fact]
    public void Desktop_Matching_Should_Use_Only_Stable_Fields()
    {
        var selected = Item("old", "windows", "avalonia", "App");
        var anchor = ReplacementAnchor.Create(selected, [selected]);
        var changedVolatileFields = selected with
        {
            InstanceId = "new",
            MainWindowTitle = "Renamed document",
            FrameworkVersion = "12.0.0",
            StartedUtc = selected.StartedUtc.AddMinutes(1),
            LocalProcessId = 999,
            LocalProcessStartedUtc = selected.StartedUtc.AddMinutes(1),
            Token = "replacement-secret",
        };

        Assert.True(anchor.Matches(changedVolatileFields));
        Assert.False(anchor.Matches(changedVolatileFields with { ProcessName = "RenamedApp" }));
        Assert.False(anchor.Matches(changedVolatileFields with { FrameworkId = "wpf" }));
        Assert.False(anchor.Matches(changedVolatileFields with { Platform = "android" }));
    }

    [Fact]
    public void Android_Matching_Should_Require_Device_And_Package()
    {
        var selected = Item("old", "android", "maui", "dev.example.app") with
        {
            Device = "Pixel (android-safehash)",
            Package = "dev.example.app",
        };
        var anchor = ReplacementAnchor.Create(selected, [selected]);

        Assert.True(anchor.Matches(selected with { InstanceId = "new" }));
        Assert.False(anchor.Matches(selected with { InstanceId = "new", Device = "Other device" }));
        Assert.False(anchor.Matches(selected with { InstanceId = "new", Package = "dev.example.renamed" }));
    }

    [Fact]
    public void Anchor_Should_Exclude_All_Preexisting_Stable_Key_Matches_Without_Secrets()
    {
        var selected = Item("selected", "windows", "wpf", "App");
        var sibling = selected with { InstanceId = "sibling", Token = "sibling-secret" };
        var unrelated = selected with { InstanceId = "other", ProcessName = "Other" };

        var anchor = ReplacementAnchor.Create(selected, [selected, sibling, unrelated]);

        Assert.Equal(
            ["selected", "sibling"],
            anchor.BaselineInstanceIds.Order(StringComparer.Ordinal));
        var propertyNames = typeof(ReplacementAnchor).GetProperties().Select(property => property.Name);
        Assert.DoesNotContain("Token", propertyNames);
        Assert.DoesNotContain("Connector", propertyNames);
        Assert.DoesNotContain("Pid", propertyNames);
    }

    private static AgentCatalogItem Item(
        string instanceId,
        string platform,
        string frameworkId,
        string processName)
        => new(
            instanceId,
            platform,
            processName,
            "Window",
            frameworkId,
            "1.0",
            DateTime.UtcNow,
            123,
            DateTime.UtcNow,
            null,
            null,
            "secret-token",
            new NeverConnector());

    private sealed class NeverConnector : IAgentConnector
    {
        public bool IsLocalWindowsProcess => false;

        public ValueTask<Stream> ConnectAsync(CancellationToken cancellationToken)
            => ValueTask.FromException<Stream>(new InvalidOperationException("Not used."));
    }
}
