using XamlMcp.Driver;
using XamlMcp.Driver.Contracts;
using Xunit;

namespace XamlMcp.Driver.Tests;

public class PathRootsTests
{
    private static readonly string[] Root = [@"C:\Users\user"];

    [Fact]
    public void A_Path_Under_The_Root_Should_Be_Allowed()
    {
        Assert.Equal(@"C:\Users\user\Pictures\a.txt", PathRoots.Validate(@"C:\Users\user\Pictures\a.txt", Root));
    }

    [Fact]
    public void A_Path_Outside_The_Root_Should_Be_Rejected()
    {
        var ex = Assert.Throws<DriverException>(() => PathRoots.Validate(@"C:\Windows\evil.txt", Root));
        Assert.Equal("path-not-allowed", ex.Slug);
    }

    [Fact]
    public void A_Sibling_With_The_Root_As_A_Name_Prefix_Should_Be_Rejected()
    {
        // C:\Users\user-evil must not pass a C:\Users\user root (boundary-safe prefix).
        var ex = Assert.Throws<DriverException>(() => PathRoots.Validate(@"C:\Users\user-evil\x.txt", Root));
        Assert.Equal("path-not-allowed", ex.Slug);
    }

    [Fact]
    public void A_Traversal_Escaping_The_Root_Should_Be_Rejected()
    {
        var ex = Assert.Throws<DriverException>(
            () => PathRoots.Validate(@"C:\Users\user\..\Public\x.txt", Root));
        Assert.Equal("path-not-allowed", ex.Slug);
    }

    [Fact]
    public void A_Relative_Path_Should_Be_Rejected()
    {
        var ex = Assert.Throws<DriverException>(() => PathRoots.Validate(@"Pictures\a.txt", Root));
        Assert.Equal("path-not-allowed", ex.Slug);
    }

    [Fact]
    public void The_Root_Itself_Should_Be_Allowed()
    {
        Assert.Equal(@"C:\Users\user", PathRoots.Validate(@"C:\Users\user", Root));
    }

    [Fact]
    public void A_Malformed_Configured_Root_Should_Be_Skipped_Not_Thrown()
    {
        // A bad root ahead of the good one must not turn validation into an untyped crash.
        string[] roots = ["C:\\bad\0root", @"C:\Users\user"];

        Assert.Equal(@"C:\Users\user\a.txt", PathRoots.Validate(@"C:\Users\user\a.txt", roots));
        var ex = Assert.Throws<DriverException>(() => PathRoots.Validate(@"C:\Windows\x.txt", roots));
        Assert.Equal("path-not-allowed", ex.Slug);
    }

    [Fact]
    public void A_Junction_Escaping_The_Root_Should_Be_Rejected()
    {
        var temp = Path.Combine(Path.GetTempPath(), "xamlmcp-roots-" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(temp, "root");
        var outside = Path.Combine(temp, "outside");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);
        try
        {
            var junction = Path.Combine(root, "j");
            // mklink /J needs no privilege; if this environment still cannot create junctions,
            // there is nothing to assert against.
            var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "cmd.exe", $"/c mklink /J \"{junction}\" \"{outside}\"")
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
            mklink!.WaitForExit();
            if (mklink.ExitCode != 0 || !Directory.Exists(junction))
            {
                return;
            }

            var ex = Assert.Throws<DriverException>(
                () => PathRoots.Validate(Path.Combine(junction, "escape.txt"), [root]));
            Assert.Equal("path-not-allowed", ex.Slug);
        }
        finally
        {
            // Recursive delete refuses to traverse the junction; remove the link itself first.
            var link = Path.Combine(root, "j");
            if (Directory.Exists(link))
            {
                Directory.Delete(link, recursive: false);
            }

            Directory.Delete(temp, recursive: true);
        }
    }
}
