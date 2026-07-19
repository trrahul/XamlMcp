using XamlMcp.Server.Android;
using Xunit;

namespace XamlMcp.Tests.Mcp.Android;

public sealed class AndroidServerOptionsTests
{
    [Fact]
    public void Parse_Should_Accept_Repeated_Packages_And_One_Device_Alongside_Other_Server_Options()
    {
        var options = AndroidServerOptions.Parse([
            "--enable-driver",
            "--android-package", "dev.xamlmcp.one",
            "--android-device=emulator-5554",
            "--android-package=dev.xamlmcp.two",
            "--file-root", "C:\\fixtures",
        ]);

        Assert.Equal(["dev.xamlmcp.one", "dev.xamlmcp.two"], options.Packages);
        Assert.Equal("emulator-5554", options.DeviceSerial);
        Assert.True(options.Enabled);
    }

    [Fact]
    public void Parse_Without_Android_Options_Should_Remain_Disabled()
    {
        var options = AndroidServerOptions.Parse(["--enable-driver"]);

        Assert.False(options.Enabled);
        Assert.Empty(options.Packages);
        Assert.Null(options.DeviceSerial);
    }

    [Theory]
    [InlineData("--android-package")]
    [InlineData("--android-device")]
    [InlineData("--android-package=")]
    [InlineData("--android-device=")]
    public void Parse_Should_Reject_Missing_Values(string option)
        => Assert.Throws<ArgumentException>(() => AndroidServerOptions.Parse([option]));

    [Theory]
    [InlineData("not a package")]
    [InlineData("singlepart")]
    [InlineData("1dev.xamlmcp")]
    public void Parse_Should_Reject_Unsafe_Application_Ids(string package)
        => Assert.Throws<ArgumentException>(() => AndroidServerOptions.Parse([
            "--android-package", package,
        ]));

    [Theory]
    [InlineData("serial with spaces")]
    [InlineData("serial;command")]
    [InlineData("../serial")]
    public void Parse_Should_Reject_Unsafe_Device_Serials(string serial)
        => Assert.Throws<ArgumentException>(() => AndroidServerOptions.Parse([
            "--android-device", serial,
        ]));

    [Fact]
    public void Parse_Should_Reject_Multiple_Device_Filters()
        => Assert.Throws<ArgumentException>(() => AndroidServerOptions.Parse([
            "--android-device", "first",
            "--android-device", "second",
        ]));
}
