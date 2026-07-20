using XamlMcp.Maui.Platforms.Android;
using Microsoft.Maui.Controls;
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
            "select", "removeFromSelection", "addToSelection",
            "expand", "collapse", "value", "rangeValue",
        ], patterns);
        Assert.DoesNotContain("invoke", AndroidActionPolicy.GetPatterns(
            [16], true, editable: false, rangeWritable: false, multiSelect: false));
        Assert.DoesNotContain("scroll", AndroidActionPolicy.GetPatterns(
            [4096, 8192], true, editable: false, rangeWritable: false, multiSelect: false));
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

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 1073741824)]
    [InlineData(7, 1503238528)]
    [InlineData(10, 2147483648)]
    public void Logical_Range_Values_Should_Scale_To_The_Native_Accessibility_Range(
        double logicalValue,
        float expectedNative)
        => Assert.Equal(expectedNative, AndroidActionPolicy.ToNativeRangeValue(
            logicalValue,
            logicalMinimum: 0,
            logicalMaximum: 10,
            nativeMinimum: 0,
            nativeMaximum: 2147483648));

    [Theory]
    [InlineData(-1)]
    [InlineData(11)]
    [InlineData(double.NaN)]
    public void Invalid_Logical_Range_Values_Should_Be_Rejected(double value)
        => Assert.Throws<ArgumentOutOfRangeException>(() =>
            AndroidActionPolicy.ToNativeRangeValue(value, 0, 10, 0, 100));

    [Fact]
    public void Value_Postcondition_Should_Prefer_The_Maui_Text_Over_Accessibility_Placeholder_Text()
    {
        var entry = new Entry { Text = string.Empty, Placeholder = "Name" };

        Assert.Equal(string.Empty, AndroidActionPolicy.PostActionText(entry, "Name"));
        Assert.Equal("native", AndroidActionPolicy.PostActionText(new Label(), "native"));
    }

    [Theory]
    [InlineData(26, true)]
    [InlineData(32, true)]
    [InlineData(33, false)]
    [InlineData(36, false)]
    public void Accessibility_Nodes_Should_Only_Be_Recycled_While_Android_Pools_Them(
        int apiLevel,
        bool expected)
        => Assert.Equal(expected, AndroidActionPolicy.ShouldRecycleAccessibilityNode(apiLevel));
}
