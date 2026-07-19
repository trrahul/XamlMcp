using XamlMcp.Maui.Platforms.Android;
using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidActionPolicyTests
{
    [Fact]
    public void Advertised_Patterns_Should_Come_From_Live_Accessibility_Actions()
    {
        var patterns = AndroidActionPolicy.GetPatterns(
            [16, 4, 8, 262144, 524288, 2097152, 16908349, 4096, 8192],
            enabled: true,
            editable: true,
            rangeWritable: true,
            multiSelect: true);

        Assert.Equal([
            "invoke", "select", "removeFromSelection", "addToSelection",
            "expand", "collapse", "value", "rangeValue", "scroll",
        ], patterns);
        Assert.DoesNotContain("value", AndroidActionPolicy.GetPatterns(
            [2097152], true, editable: false, rangeWritable: false, multiSelect: false));
        Assert.Empty(AndroidActionPolicy.GetPatterns(
            [16], enabled: false, editable: true, rangeWritable: true, multiSelect: true));
    }

    [Theory]
    [InlineData("invoke", 16)]
    [InlineData("select", 4)]
    [InlineData("removeFromSelection", 8)]
    [InlineData("expand", 262144)]
    [InlineData("collapse", 524288)]
    [InlineData("value", 2097152)]
    [InlineData("rangeValue", 16908349)]
    public void Pattern_Should_Map_To_The_Android_Action_Id(string pattern, int actionId)
        => Assert.Equal(actionId, AndroidActionPolicy.ActionId(pattern));
}
