using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidBackendSourceTests
{
    [Fact]
    public void Screenshot_Should_Use_Window_PixelCopy_And_Only_An_Ordinary_View_Fallback()
    {
        var source = Read("AndroidMauiScreenshotBackend.cs");

        Assert.Contains("PixelCopy.Request(window, rect, bitmap", source, StringComparison.Ordinal);
        Assert.Contains("view.Draw(canvas)", source, StringComparison.Ordinal);
        Assert.Contains("IsSurfaceBacked", source, StringComparison.Ordinal);
        Assert.Contains("ResponseLimits.MaxSidePixels", source, StringComparison.Ordinal);
        Assert.Contains("ResponseLimits.MaxTotalPixels", source, StringComparison.Ordinal);
        Assert.Contains("InspectorErrorCode.UnsupportedCapability", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Input_Should_Route_Through_Decor_Activity_And_Focused_Input_Connection()
    {
        var source = Read("AndroidMauiInputBackend.cs");

        Assert.Contains("MotionEvent.Obtain", source, StringComparison.Ordinal);
        Assert.Contains("decor.DispatchTouchEvent", source, StringComparison.Ordinal);
        Assert.Contains("decor.DispatchGenericMotionEvent", source, StringComparison.Ordinal);
        Assert.Contains("activity.DispatchKeyEvent", source, StringComparison.Ordinal);
        Assert.Contains("view.RequestFocus()", source, StringComparison.Ordinal);
        Assert.Contains("OnCreateInputConnection", source, StringComparison.Ordinal);
        Assert.Contains("CommitText", source, StringComparison.Ordinal);
        Assert.Contains("connection.Dispose()", source, StringComparison.Ordinal);
        Assert.Contains("motion.Recycle()", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Actions_And_Assets_Should_Use_The_Public_Android_And_Maui_APIs()
    {
        var actions = Read("AndroidMauiActionBackend.cs");
        var assets = ReadShared("MauiPackagedFileBackend.cs");
        var composition = Read("AndroidMauiComposition.cs");

        Assert.Contains("CreateAccessibilityNodeInfo", actions, StringComparison.Ordinal);
        Assert.Contains("view.PerformAccessibilityAction", actions, StringComparison.Ordinal);
        Assert.Contains("Verify(target, request", actions, StringComparison.Ordinal);
        Assert.Contains("ShouldRecycleAccessibilityNode", actions, StringComparison.Ordinal);
        Assert.Contains("node.Recycle()", actions, StringComparison.Ordinal);
        Assert.Contains("node.Dispose()", actions, StringComparison.Ordinal);
        Assert.Contains("absolute percentage scroll", actions, StringComparison.Ordinal);
        Assert.DoesNotContain("ScrollAction(", actions, StringComparison.Ordinal);
        Assert.Contains("ActionArgumentSetTextCharsequence", actions, StringComparison.Ordinal);
        Assert.Contains("ActionArgumentProgressValue", actions, StringComparison.Ordinal);
        Assert.Contains("FileSystem.Current.OpenAppPackageFileAsync", assets, StringComparison.Ordinal);
        Assert.Contains("OperatingSystem.IsAndroidVersionAtLeast(26)", composition, StringComparison.Ordinal);
        Assert.Contains("screenshotAvailable ? s_screenshot : null", composition, StringComparison.Ordinal);
    }

    private static string Read(string file)
        => File.ReadAllText(Path.Combine(
            RepoRoot(), "src", "XamlMcp.Maui", "Platforms", "Android", file));

    private static string ReadShared(string file)
        => File.ReadAllText(Path.Combine(
            RepoRoot(), "src", "XamlMcp.Maui", "Platform", file));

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
