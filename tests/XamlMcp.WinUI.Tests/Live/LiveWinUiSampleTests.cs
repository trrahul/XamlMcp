using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit;

namespace XamlMcp.WinUI.Tests.Live;

internal sealed class WinUiSampleFactAttribute : FactAttribute
{
    public WinUiSampleFactAttribute()
    {
#if !DEBUG
        Skip = "WinUiSampleApp attaches XamlMcp only in Debug builds.";
#endif
    }
}

public sealed class WinUiSampleAgentDiagnostics
{
    [WinUiSampleFact]
    public async Task Sample_Should_Authenticate_A_Direct_Agent_Connection()
    {
        await using var host = await WinUiProcessFixture.StartSampleAsync(connect: true);

        var capabilities = await host.CallResultAsync("getCapabilities");

        Assert.Equal("winui", capabilities.GetProperty("frameworkId").GetString());
    }
}

[Collection(WinUiSampleMcpFixture.CollectionName)]
public sealed class LiveWinUiSampleTests(WinUiSampleMcpFixture fixture)
{
    [WinUiSampleFact]
    public async Task Sample_Should_Attach_Through_The_Real_Mcp_Server()
    {
        var apps = await LiveWinUiMcpTests.CallText(fixture.Client, "list-apps");

        Assert.Contains(
            $"\"pid\":{fixture.ProcessId}",
            apps.Replace(" ", "", StringComparison.Ordinal),
            StringComparison.Ordinal);
        var tree = await fixture.TreeAsync();
        Assert.Contains("counterText", tree.ToString(), StringComparison.Ordinal);
        Assert.True(
            await WaitForOffScreenAsync(fixture.ProcessId),
            "The --hidden sample window remained on-screen.");
    }

    private static async Task<bool> WaitForOffScreenAsync(int processId)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            using var process = Process.GetProcessById(processId);
            process.Refresh();
            if (process.MainWindowHandle != IntPtr.Zero
                && GetWindowRect(process.MainWindowHandle, out var bounds)
                && bounds.Left <= -30_000)
            {
                return true;
            }
            await Task.Delay(50);
        }
        return false;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out WindowBounds bounds);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowBounds
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
