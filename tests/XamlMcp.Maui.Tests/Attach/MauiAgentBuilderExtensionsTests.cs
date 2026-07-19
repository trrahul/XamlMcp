using Microsoft.Maui.Hosting;
using Xunit;

namespace XamlMcp.Maui.Tests.Attach;

public sealed class MauiAgentBuilderExtensionsTests
{
    [Fact]
    public void Calling_UseXamlMcp_Should_Return_The_Same_Builder()
    {
        var builder = MauiApp.CreateBuilder();

        var result = builder.UseXamlMcp();

        Assert.Same(builder, result);
    }

    [Fact]
    public void Calling_UseXamlMcp_With_Null_Should_Throw()
        => Assert.Throws<ArgumentNullException>(() => MauiAgentBuilderExtensions.UseXamlMcp(null!));
}
