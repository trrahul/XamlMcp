using XamlMcp.Avalonia.Compat;
using Xunit;

namespace XamlMcp.Tests.Compat;

public class CompatCoreTests
{
    [Fact]
    public void Probe_Should_Capture_Factory_Exceptions_As_Failure_Reasons()
    {
        var member = CompatMember<Func<int>>.Probe("broken", () => throw new MissingMethodException("gone in 13.0"));

        Assert.False(member.IsResolved);
        Assert.Contains("gone in 13.0", member.FailureReason);

        var ex = Assert.Throws<InvalidOperationException>(() => member.Require());
        Assert.Contains("broken", ex.Message);
        Assert.Contains(member.FailureReason!, ex.Message);
    }

    [Fact]
    public void Require_On_A_Failed_Member_Should_Throw_With_Name_And_Reason()
    {
        var member = CompatMember<Func<int>>.Failed("styleFrames", "no GetValueStoreDiagnostic");

        var ex = Assert.Throws<InvalidOperationException>(() => member.Require());
        Assert.Contains("styleFrames", ex.Message);
        Assert.Contains("no GetValueStoreDiagnostic", ex.Message);
    }

    [Fact]
    public void Resolved_Member_Should_Return_Its_Delegate()
    {
        var member = CompatMember<Func<int>>.Resolved("answer", () => 42);

        Assert.True(member.IsResolved);
        Assert.Null(member.FailureReason);
        Assert.Equal(42, member.Require()());
    }

    [Fact]
    public void Resolved_With_A_Null_Delegate_Should_Throw_Instead_Of_Creating_A_Half_Resolved_Member()
    {
        Assert.Throws<ArgumentNullException>(() => CompatMember<Func<int>>.Resolved("answer", null!));
    }

    [Fact]
    public void Create_Should_Report_The_Loaded_Avalonia_Version()
    {
        var compat = AvaloniaCompat.Create();

        Assert.Equal(HeadlessFixture.LoadedAvaloniaVersion.Major, compat.AvaloniaVersion.Major);
        Assert.Equal(compat.AvaloniaVersion.ToString(), compat.Capabilities.AvaloniaVersion);
    }
}
