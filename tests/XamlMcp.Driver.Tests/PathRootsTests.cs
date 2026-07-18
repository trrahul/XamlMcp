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
}
