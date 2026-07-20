using XamlMcp.Maui.Platforms.Android;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidInputPolicyTests
{
    [Theory]
    [InlineData("click", new[] { 0, 2 })]
    [InlineData("move", new[] { 1 })]
    [InlineData("wheel", new[] { 3 })]
    [InlineData("key", new[] { 4, 5 })]
    [InlineData("type", new[] { 6 })]
    public void Routed_Input_Should_Have_Deterministic_Order(
        string kind,
        int[] expected)
    {
        var request = new InputRequest
        {
            Kind = kind,
            Key = kind == "key" ? "enter" : null,
            Text = kind == "type" ? "hello" : null,
        };

        Assert.Equal(expected, AndroidInputPolicy.Plan(request).Select(step => (int)step.Kind));
    }

    [Fact]
    public void Wheel_And_Keys_Should_Map_Without_Claiming_Raw_Input()
    {
        var scroll = Assert.Single(AndroidInputPolicy.Plan(new InputRequest
        {
            Kind = "wheel",
            DeltaX = 2,
            DeltaY = -3,
        }));
        Assert.Equal(2, scroll.Horizontal);
        Assert.Equal(-3, scroll.Vertical);
        Assert.Equal(66, AndroidInputPolicy.KeyCode("enter"));
        Assert.Equal(111, AndroidInputPolicy.KeyCode("escape"));
        Assert.Equal(122, AndroidInputPolicy.KeyCode("home"));
        Assert.Equal(123, AndroidInputPolicy.KeyCode("end"));
        Assert.Throws<ArgumentException>(() => AndroidInputPolicy.Plan(new InputRequest
        {
            Kind = "click",
            Mechanism = "raw",
        }));
    }

    [Theory]
    [InlineData(5, false, true, true)]
    [InlineData(5, false, false, false)]
    [InlineData(4, false, false, false)]
    [InlineData(1, false, false, true)]
    [InlineData(0, false, false, false)]
    [InlineData(2, false, true, false)]
    [InlineData(2, true, true, true)]
    public void Routed_Step_Should_Complete_Only_When_Dispatched_Or_Part_Of_A_Started_Sequence(
        int kind,
        bool handled,
        bool sequenceStarted,
        bool expected)
    {
        Assert.Equal(expected, AndroidInputPolicy.CompletesStep(
            (AndroidInputStepKind)kind, handled, sequenceStarted));
    }
}
