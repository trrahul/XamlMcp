using XamlMcp.Server.Cli;
using Xunit;

namespace XamlMcp.Tests.Cli;

public sealed class CommandLineTests
{
    [Theory]
    [InlineData("Serve")]
    [InlineData("Serve", "--enable-driver")]
    [InlineData("Serve", "serve", "--enable-driver")]
    [InlineData("Check", "check", "--json")]
    [InlineData("Init", "init", "--client", "codex")]
    [InlineData("Run", "run", "scenario.json")]
    [InlineData("Version", "--version")]
    [InlineData("Help", "--help")]
    public void Parse_Should_Select_Command_And_Remove_Only_An_Explicit_Command(
        string expected,
        params string[] args)
    {
        var result = CommandLine.Parse(args);

        Assert.Equal(expected, result.Kind.ToString());
        var expectedArguments = args.Length > 0
            && args[0] is "serve" or "check" or "init" or "run" or "--version" or "--help" or "-h"
            ? args[1..]
            : args;
        Assert.Equal(expectedArguments, result.Arguments);
    }

    [Fact]
    public void Parse_Should_Reject_An_Unknown_Command()
    {
        var exception = Assert.Throws<ArgumentException>(() => CommandLine.Parse(["unknown"]));
        Assert.Contains("unknown command", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_Should_Reject_The_Retired_Command_Name()
    {
        var exception = Assert.Throws<ArgumentException>(() => CommandLine.Parse(["doctor"]));
        Assert.Contains("unknown command", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
