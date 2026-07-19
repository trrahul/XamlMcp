using XamlMcp.Maui.Platforms.Android;
using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidMauiLifecyclePolicyTests
{
    [Fact]
    public void Create_And_Resume_Should_Be_Idempotent_And_Request_One_Lazy_Start()
    {
        var policy = new AndroidMauiLifecyclePolicy<object>();
        var activity = new object();

        Assert.False(policy.Created(activity).EnsureStarted);
        Assert.False(policy.Created(activity).EnsureStarted);
        Assert.True(policy.Resumed(activity).EnsureStarted);
        Assert.False(policy.Resumed(activity).EnsureStarted);
        Assert.Same(activity, policy.CurrentActivity);
        Assert.Equal(1, policy.ActivityCount);
    }

    [Fact]
    public void Pause_And_Stop_Should_Retain_The_Activity_Without_Stopping_The_Agent()
    {
        var policy = new AndroidMauiLifecyclePolicy<object>();
        var activity = new object();
        policy.Created(activity);
        policy.Resumed(activity);

        Assert.False(policy.Paused(activity).StopAgent);
        Assert.False(policy.Stopped(activity).StopAgent);
        Assert.Same(activity, policy.CurrentActivity);
        Assert.Equal(1, policy.ActivityCount);
    }

    [Fact]
    public void Destroy_Should_Stop_Only_After_The_Last_Known_Activity_And_Only_Once()
    {
        var policy = new AndroidMauiLifecyclePolicy<object>();
        var first = new object();
        var second = new object();
        policy.Created(first);
        policy.Resumed(first);
        policy.Created(second);
        policy.Resumed(second);

        Assert.False(policy.Destroyed(second).StopAgent);
        Assert.Same(first, policy.CurrentActivity);
        Assert.True(policy.Destroyed(first).StopAgent);
        Assert.False(policy.Destroyed(first).StopAgent);
        Assert.Null(policy.CurrentActivity);
        Assert.Equal(0, policy.ActivityCount);
    }

    [Fact]
    public void Resume_Without_Create_Should_Register_An_Activity()
    {
        var policy = new AndroidMauiLifecyclePolicy<object>();
        var activity = new object();

        Assert.True(policy.Resumed(activity).EnsureStarted);
        Assert.Same(activity, policy.CurrentActivity);
        Assert.Equal(1, policy.ActivityCount);
    }

    [Fact]
    public void Successful_Start_From_Create_Should_Still_Stop_On_Destroy()
    {
        var policy = new AndroidMauiLifecyclePolicy<object>();
        var activity = new object();
        policy.Created(activity);
        policy.AgentStarted();

        Assert.True(policy.Destroyed(activity).StopAgent);
    }
}
