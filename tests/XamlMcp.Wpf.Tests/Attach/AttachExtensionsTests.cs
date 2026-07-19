using System.Reflection;
using System.IO;
using System.Windows;
using XamlMcp.Wpf;
using Xunit;

namespace XamlMcp.Wpf.Tests.Attach;

public sealed class AttachExtensionsTests
{
    [Fact]
    public void Attach_Should_Reject_A_Null_Application()
    {
        Assert.Throws<ArgumentNullException>(() => AttachExtensions.AttachXamlMcp(null!));
    }

    [Fact]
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
    public async Task Repeated_Attach_Should_Create_One_Process_Discovery_File_And_Clean_Up_On_Exit()
    {
        var directory = Path.Combine(
            Path.GetTempPath(), $"xamlmcp-wpf-attach-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var previous = Environment.GetEnvironmentVariable("XAML_MCP_DIR");
        Environment.SetEnvironmentVariable("XAML_MCP_DIR", directory);
        var ready = new TaskCompletionSource<Application>(TaskCreationOptions.RunContinuationsAsynchronously);
        Exception? threadError = null;
        var thread = new Thread(() =>
        {
            try
            {
                var application = new Application();
                application.AttachXamlMcp();
                var first = File.ReadAllText(Path.Combine(directory, $"{Environment.ProcessId}.json"));
                application.AttachXamlMcp();
                Assert.Equal(first, File.ReadAllText(Path.Combine(directory, $"{Environment.ProcessId}.json")));
                ready.SetResult(application);
                application.Run();
            }
            catch (Exception exception)
            {
                threadError = exception;
                ready.TrySetException(exception);
            }
        })
        {
            IsBackground = true,
            Name = "XamlMcp.Wpf attach test",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        try
        {
            var application = await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Single(Directory.EnumerateFiles(directory, "*.json"));
            await application.Dispatcher.InvokeAsync(application.Shutdown);
            Assert.True(thread.Join(TimeSpan.FromSeconds(5)));
            Assert.Null(threadError);
            Assert.Empty(Directory.EnumerateFiles(directory, "*.json"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("XAML_MCP_DIR", previous);
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
