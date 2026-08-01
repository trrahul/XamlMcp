using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using XamlMcp.Maui.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Shared;
using Xunit;

namespace XamlMcp.Maui.Tests.Values;

public sealed class MauiValueCodecTests
{
    [Fact]
    public void ConvertForSet_Should_Match_The_Canonical_Mutation_Matrix()
        => ValueMutationConformanceCases.AssertAll(
            MauiValueCodec.ConvertForSet,
            ValueMutationFramework.Maui);

    public static TheoryData<object?, ValueKind> EncodedKinds => new()
    {
        { null, ValueKind.Null },
        { true, ValueKind.Boolean },
        { 12.5, ValueKind.Number },
        { "hello", ValueKind.String },
        { BindingMode.TwoWay, ValueKind.Enum },
        { Colors.Red, ValueKind.Color },
        { new SolidColorBrush(Colors.Blue), ValueKind.Brush },
        { new Thickness(1, 2, 3, 4), ValueKind.Thickness },
        { new Rect(1, 2, 3, 4), ValueKind.Rect },
        { new Point(1, 2), ValueKind.Point },
        { new[] { 1, 2, 3 }, ValueKind.Collection },
    };

    [Theory]
    [MemberData(nameof(EncodedKinds))]
    public void Calling_Encode_Should_Use_The_Expected_Wire_Kind(object? value, ValueKind expected)
        => Assert.Equal(expected, MauiValueCodec.Encode(value).Kind);

    [Theory]
    [InlineData(ValueKind.Boolean, "true", typeof(bool), true)]
    [InlineData(ValueKind.Number, "42", typeof(int), 42)]
    [InlineData(ValueKind.String, "hello", typeof(string), "hello")]
    [InlineData(ValueKind.Enum, "TwoWay", typeof(BindingMode), BindingMode.TwoWay)]
    public void Calling_ConvertForSet_Should_Use_Invariant_Conversion(
        ValueKind kind,
        string text,
        Type targetType,
        object expected)
    {
        var result = MauiValueCodec.ConvertForSet(new ValueDto(kind, text, null, null, false), targetType);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void Converting_A_Color_Should_Accept_Argb_Hex()
    {
        var result = Assert.IsType<Color>(MauiValueCodec.ConvertForSet(
            new ValueDto(ValueKind.Color, "#FFFF0000", null, null, false),
            typeof(Color)));

        Assert.Equal(Colors.Red, result);
    }

    [Fact]
    public void Converting_Thickness_Rect_And_Point_Should_Use_Comma_Separated_Invariant_Values()
    {
        Assert.Equal(
            new Thickness(1, 2, 3, 4),
            MauiValueCodec.ConvertForSet(
                new ValueDto(ValueKind.Thickness, "1,2,3,4", null, null, false),
                typeof(Thickness)));
        Assert.Equal(
            new Rect(1, 2, 3, 4),
            MauiValueCodec.ConvertForSet(
                new ValueDto(ValueKind.Rect, "1,2,3,4", null, null, false),
                typeof(Rect)));
        Assert.Equal(
            new Point(1, 2),
            MauiValueCodec.ConvertForSet(
                new ValueDto(ValueKind.Point, "1,2", null, null, false),
                typeof(Point)));
    }

    [Fact]
    public void Converting_A_Complex_Kind_Should_Return_Not_Settable()
    {
        var exception = Assert.Throws<InspectorRpcException>(() => MauiValueCodec.ConvertForSet(
            new ValueDto(ValueKind.Complex, null, "Object", "Object", false),
            typeof(object)));

        Assert.Equal(InspectorErrorCode.NotSettable, exception.Code);
    }

    [Fact]
    public void Converting_Empty_Text_To_A_Nullable_Value_Should_Return_Null()
    {
        var result = MauiValueCodec.ConvertForSet(
            new ValueDto(ValueKind.Number, string.Empty, "Double", null, false),
            typeof(double?));

        Assert.Null(result);
    }
}
