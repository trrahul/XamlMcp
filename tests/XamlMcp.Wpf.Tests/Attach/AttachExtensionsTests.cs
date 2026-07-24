using System.Reflection;
using System.IO;
using System.Diagnostics;
using System.Windows;
using XamlMcp.Wpf;
using Xunit;

namespace XamlMcp.Wpf.Tests.Attach;

public sealed class AttachExtensionsTests
{
    [Fact]
    [Trait("ReleaseContract", "true")]
    public void Attach_Should_Reject_A_Null_Application()
    {
        var method = typeof(AttachExtensions).GetMethod(
            nameof(AttachExtensions.AttachXamlMcp),
            BindingFlags.Public | BindingFlags.Static,
            [typeof(Application)]);
        var error = Assert.Throws<TargetInvocationException>(
            () => method!.Invoke(null, [null]));
        Assert.IsType<ArgumentNullException>(error.InnerException);
    }

    [Fact]
    [Trait("ReleaseContract", "true")]
    public void Attach_Should_Be_Conditional_On_Debug()
    {
        var method = typeof(AttachExtensions)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(candidate =>
                candidate.Name == nameof(AttachExtensions.AttachXamlMcp)
                && candidate.GetParameters() is [{ ParameterType: var parameterType }]
                && parameterType == typeof(Application));

        var conditional = Assert.Single(method!.GetCustomAttributes<System.Diagnostics.ConditionalAttribute>());
        Assert.Equal("DEBUG", conditional.ConditionString);
    }

    [Fact]
    [Trait("ReleaseContract", "true")]
    public async Task Repeated_Attach_Should_Create_One_Process_Discovery_File_And_Clean_Up_On_Exit()
    {
        var directory = Path.Combine(
            Path.GetTempPath(), $"xamlmcp-wpf-attach-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var configuration = AppContext.BaseDirectory.Contains(
                $"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}",
                StringComparison.OrdinalIgnoreCase)
                ? "Release"
                : "Debug";
            var probe = Path.Combine(
                LocateRepoRoot(),
                "tests", "WpfAttachProbe", "bin", configuration,
                "net10.0-windows", "WpfAttachProbe.dll");
            var start = new ProcessStartInfo("dotnet", $"\"{probe}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            start.Environment["XAML_MCP_DIR"] = directory;
            using var process = Process.Start(start)
                ?? throw new InvalidOperationException("Could not launch WpfAttachProbe.");
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));

            Assert.Equal(0, process.ExitCode);
            Assert.Empty(Directory.EnumerateFiles(directory, "*.json"));
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static string LocateRepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "XamlMcp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate XamlMcp.slnx above the test output.");
    }
}
