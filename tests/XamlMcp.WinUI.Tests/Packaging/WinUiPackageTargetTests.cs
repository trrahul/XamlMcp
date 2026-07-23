using System.Xml.Linq;
using Xunit;

namespace XamlMcp.WinUI.Tests.Packaging;

public sealed class WinUiPackageTargetTests
{
    [Fact]
    public void Package_Should_Compile_At_19041_And_Run_From_17763()
    {
        var project = XDocument.Load(Path.Combine(
            RepoRoot(), "src", "XamlMcp.WinUI", "XamlMcp.WinUI.csproj"));

        Assert.Equal("net8.0-windows10.0.19041.0",
            project.Descendants("TargetFramework").Single().Value);
        Assert.Equal("10.0.17763.0",
            project.Descendants("SupportedOSPlatformVersion").Single().Value);
        Assert.Equal("10.0.17763.0",
            project.Descendants("TargetPlatformMinVersion").Single().Value);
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
