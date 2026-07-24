namespace XamlMcp.Maui.Tests.Live;

internal static class AndroidScreenshotExpectation
{
    public static bool Current => Parse(
        Environment.GetEnvironmentVariable("XAMLMCP_ANDROID_EXPECT_SCREENSHOT"));

    public static bool Parse(string? value) => value switch
    {
        "0" => false,
        "1" => true,
        _ => throw new InvalidOperationException(
            "XAMLMCP_ANDROID_EXPECT_SCREENSHOT must be exactly 0 or 1."),
    };
}
