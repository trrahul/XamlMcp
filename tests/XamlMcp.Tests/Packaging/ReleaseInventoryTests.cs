using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace XamlMcp.Tests.Packaging;

public sealed class ReleaseInventoryTests
{
    [Fact]
    public void Release_Inventory_Should_Match_Every_Packable_Source_Project()
    {
        var root = RepoRoot();
        using var document = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(root, "eng", "release-packages.json")));
        var packages = document.RootElement.GetProperty("packages").EnumerateArray()
            .Select(item => (
                Id: item.GetProperty("id").GetString()!,
                Project: item.GetProperty("project").GetString()!))
            .ToArray();

        var declared = Directory.GetFiles(Path.Combine(root, "src"), "*.csproj",
                SearchOption.AllDirectories)
            .Where(path => XDocument.Load(path).Descendants("IsPackable")
                .Any(value => value.Value == "true"))
            .Select(path => (
                Id: Path.GetFileNameWithoutExtension(path),
                Project: Path.GetRelativePath(root, path).Replace('\\', '/')))
            .OrderBy(item => item.Id, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(8, packages.Length);
        Assert.Equal(declared, packages.OrderBy(item => item.Id, StringComparer.Ordinal));
        Assert.Equal(packages.Length, packages.Select(item => item.Id).Distinct().Count());
    }

    [Fact]
    public void Release_Sdk_Policy_Should_Be_Run_Local()
    {
        var root = RepoRoot();
        Assert.False(File.Exists(Path.Combine(root, "global.json")));
        using var document = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(root, "eng", "release-packages.json")));
        var sdk = document.RootElement.GetProperty("sdk");
        Assert.Equal("10.0.301", sdk.GetProperty("version").GetString());
        Assert.Equal("latestPatch", sdk.GetProperty("rollForward").GetString());
        Assert.False(sdk.GetProperty("allowPrerelease").GetBoolean());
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
