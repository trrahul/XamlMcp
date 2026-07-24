using System.Diagnostics;
using System.Reflection;
using Avalonia;
using XamlMcp.Avalonia;
using Xunit;

namespace XamlMcp.Tests.Attach;

public sealed class AttachExtensionsTests
{
    [Fact]
    public void Application_Overload_Should_Be_Conditional_On_Debug()
    {
        var method = RequireOverload(typeof(Application));

        var conditional = Assert.Single(method.GetCustomAttributes<ConditionalAttribute>());
        Assert.Equal("DEBUG", conditional.ConditionString);
    }

    [Fact]
    public void AppBuilder_Overload_Should_Not_Be_Conditional()
    {
        var method = RequireOverload(typeof(AppBuilder));

        Assert.Empty(method.GetCustomAttributes<ConditionalAttribute>());
    }

    [Fact]
    public void AppBuilder_Overload_Should_Return_The_Same_Builder_When_Attach_Is_Disabled()
    {
        var prior = Environment.GetEnvironmentVariable("XAML_MCP");
        try
        {
            Environment.SetEnvironmentVariable("XAML_MCP", null);
            var builder = AppBuilder.Configure<TestApplication>();

            Assert.Same(builder, builder.AttachXamlMcp());
        }
        finally
        {
            Environment.SetEnvironmentVariable("XAML_MCP", prior);
        }
    }

    [Fact]
    public void AppBuilder_Overload_Should_Return_Null_For_A_Null_Builder_When_Attach_Is_Disabled()
    {
        var prior = Environment.GetEnvironmentVariable("XAML_MCP");
        try
        {
            Environment.SetEnvironmentVariable("XAML_MCP", null);

            Assert.Null(RequireOverload(typeof(AppBuilder)).Invoke(null, [null]));
        }
        finally
        {
            Environment.SetEnvironmentVariable("XAML_MCP", prior);
        }
    }

    private static MethodInfo RequireOverload(Type parameterType)
        => typeof(AttachExtensions).GetMethod(
            nameof(AttachExtensions.AttachXamlMcp),
            BindingFlags.Public | BindingFlags.Static,
            [parameterType])
            ?? throw new InvalidOperationException(
                $"AttachXamlMcp({parameterType.Name}) was not found.");

    private sealed class TestApplication : Application;
}
