using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace XamlMcp.Tests.Packaging;

public sealed class ServerPackageMetadataTests
{
    [Fact]
    public void Server_Project_Should_Require_A_Rendered_Manifest_For_Local_Preview()
    {
        var project = XDocument.Load(Path.Combine(
            RepoRoot(), "src", "XamlMcp.Server", "XamlMcp.Server.csproj"));
        Assert.Equal("true", project.Descendants("PackAsTool").Single().Value);
        Assert.Equal("McpServer", project.Descendants("PackageType").Single().Value);
        Assert.Contains(project.Descendants("None"), item =>
            (string?)item.Attribute("PackagePath") == ".mcp/");
        Assert.Contains(project.Descendants("Error"), item =>
            ((string?)item.Attribute("Text"))?.Contains(
                "McpServerManifestPath", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Server_Manifest_Template_Should_Have_One_Version_Source()
    {
        var text = File.ReadAllText(Path.Combine(
            RepoRoot(), "eng", "release", "templates", "server.json"));
        Assert.Equal(2, Regex.Matches(text, "__VERSION__").Count);
        using var parsed = JsonDocument.Parse(text.Replace("__VERSION__", "1.0.0-preview.1"));
        Assert.Equal("io.github.trrahul/xamlmcp",
            parsed.RootElement.GetProperty("name").GetString());
        Assert.Equal("nuget",
            parsed.RootElement.GetProperty("packages")[0].GetProperty("registryType").GetString());
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "XamlMcp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate XamlMcp.slnx.");
    }
}
