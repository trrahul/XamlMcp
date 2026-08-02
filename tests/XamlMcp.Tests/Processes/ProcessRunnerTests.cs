using XamlMcp.Server.Processes;
using Xunit;

namespace XamlMcp.Tests.Processes;

public sealed class ProcessRunnerTests
{
    [Fact]
    public void Start_Info_Should_Use_Argument_List_And_Explicit_Environment_Without_A_Shell()
    {
        var spec = new ProcessSpec(
            "client-tool",
            ["first argument", "$not-shell-syntax"],
            WorkingDirectory: "working",
            Environment: new Dictionary<string, string?>
            {
                ["XAMLMCP_INIT_TEST"] = "enabled",
                ["XAMLMCP_INIT_REMOVE"] = null,
            });

        var start = ProcessRunner.CreateStartInfo(spec);

        Assert.False(start.UseShellExecute);
        Assert.Equal(["first argument", "$not-shell-syntax"], start.ArgumentList);
        Assert.Equal("working", start.WorkingDirectory);
        Assert.Equal("enabled", start.Environment["XAMLMCP_INIT_TEST"]);
        Assert.False(start.Environment.ContainsKey("XAMLMCP_INIT_REMOVE"));
    }
}
