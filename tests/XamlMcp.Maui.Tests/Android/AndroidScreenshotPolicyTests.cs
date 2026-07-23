using XamlMcp.Maui.Platforms.Android;
using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidScreenshotPolicyTests
{
    [Fact]
    public void Screen_Rectangle_Should_Translate_And_Clip_To_Window_Pixels()
    {
        var result = AndroidScreenshotPolicy.ToWindowRect(
            new AndroidPixelRect(120, 250, 320, 450),
            windowScreenX: 100,
            windowScreenY: 200,
            windowWidth: 180,
            windowHeight: 400);

        Assert.Equal(new AndroidPixelRect(20, 50, 180, 250), result);
    }

    [Theory]
    [InlineData(0, "Success")]
    [InlineData(1, "UnknownFailure")]
    [InlineData(2, "Timeout")]
    [InlineData(3, "SourceUnavailable")]
    [InlineData(4, "SourceInvalid")]
    [InlineData(5, "DestinationInvalid")]
    public void PixelCopy_Status_Should_Map_To_Stable_Outcomes(
        int status,
        string expected)
        => Assert.Equal(expected, AndroidScreenshotPolicy.MapStatus(status).ToString());

    [Theory]
    [InlineData(24, false)]
    [InlineData(25, false)]
    [InlineData(26, true)]
    [InlineData(35, true)]
    public void PixelCopy_Availability_Should_Start_At_Api_26(int apiLevel, bool expected)
        => Assert.Equal(expected, AndroidScreenshotPolicy.IsPixelCopyAvailable(apiLevel));

    [Fact]
    public void Dimension_And_Fallback_Policies_Should_Be_Honest()
    {
        Assert.Equal(AndroidScreenshotSizeOutcome.Valid,
            AndroidScreenshotPolicy.ValidateSize(100, 100, 4096, 16_000_000));
        Assert.Equal(AndroidScreenshotSizeOutcome.SideTooLarge,
            AndroidScreenshotPolicy.ValidateSize(4097, 1, 4096, 16_000_000));
        Assert.Equal(AndroidScreenshotSizeOutcome.TotalTooLarge,
            AndroidScreenshotPolicy.ValidateSize(4000, 4001, 4096, 16_000_000));
        Assert.True(AndroidScreenshotPolicy.CanUseCanvasFallback(isSurfaceBacked: false));
        Assert.False(AndroidScreenshotPolicy.CanUseCanvasFallback(isSurfaceBacked: true));
    }
}
