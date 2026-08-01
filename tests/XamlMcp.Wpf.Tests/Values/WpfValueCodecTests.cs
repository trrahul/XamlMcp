using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Values;
using XamlMcp.Tests.Shared;
using Xunit;

namespace XamlMcp.Wpf.Tests.Values;

public sealed class WpfValueCodecTests
{
    [Fact]
    public void ConvertForSet_Should_Match_The_Canonical_Mutation_Matrix()
        => ValueMutationConformanceCases.AssertAll(
            WpfValueCodec.ConvertForSet,
            ValueMutationFramework.Wpf);

    public static TheoryData<object?, ValueKind> EncodableValues => new()
    {
        { null, ValueKind.Null },
        { true, ValueKind.Boolean },
        { 12.5m, ValueKind.Number },
        { "hello", ValueKind.String },
        { HorizontalAlignment.Center, ValueKind.Enum },
        { Colors.CornflowerBlue, ValueKind.Color },
        { new SolidColorBrush(Colors.Red), ValueKind.Brush },
        { new LinearGradientBrush(), ValueKind.Brush },
        { new Thickness(1, 2, 3, 4), ValueKind.Thickness },
        { new Rect(1, 2, 3, 4), ValueKind.Rect },
        { new Point(1, 2), ValueKind.Point },
        { new Binding("Name"), ValueKind.Binding },
        { new[] { 1, 2, 3, 4 }, ValueKind.Collection },
        { new object(), ValueKind.Complex },
        { DependencyProperty.UnsetValue, ValueKind.Unset },
    };

    [Theory]
    [MemberData(nameof(EncodableValues))]
    public void Encode_Should_Classify_The_Bounded_Wire_Vocabulary(object? value, ValueKind kind)
    {
        var encoded = WpfValueCodec.Encode(value);

        Assert.Equal(kind, encoded.Kind);
        Assert.True(encoded.Text is null || encoded.Text.Length <= WpfValueCodec.MaxTextLength);
    }

    [Fact]
    public async Task Encode_Should_Classify_Templates_And_Control_References_On_The_Ui_Thread()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            Assert.Equal(
                ValueKind.Template,
                WpfValueCodec.Encode(new ControlTemplate(typeof(Button))).Kind);
            var control = WpfValueCodec.Encode(new Button { Name = "target" });
            Assert.Equal(ValueKind.ControlRef, control.Kind);
            Assert.Equal("Button#target", control.Summary);
            return 0;
        });
    }

    [Fact]
    public void Encode_Should_Use_Invariant_Numbers_And_Bounded_Depth_One_Summaries()
    {
        using var culture = new CultureScope("fr-FR");

        Assert.Equal("12.5", WpfValueCodec.Encode(12.5).Text);
        var collection = WpfValueCodec.Encode(new[] { "one", "two", "three", "four" });
        Assert.Contains("count: 4", collection.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("four", collection.Summary, StringComparison.Ordinal);

        var longText = WpfValueCodec.Encode(new string('x', 300));
        Assert.True(longText.Truncated);
        Assert.Equal(WpfValueCodec.MaxTextLength, longText.Text!.Length);
    }

    [Fact]
    public void ConvertForSet_Should_Use_Public_Invariant_Converters_And_Reject_Read_Only_Kinds()
    {
        Assert.Equal(
            new Thickness(1, 2, 3, 4),
            WpfValueCodec.ConvertForSet(Dto(ValueKind.Thickness, "1,2,3,4"), typeof(Thickness)));
        Assert.Equal(
            HorizontalAlignment.Right,
            WpfValueCodec.ConvertForSet(Dto(ValueKind.Enum, "Right"), typeof(HorizontalAlignment)));
        Assert.Equal(
            12.5,
            WpfValueCodec.ConvertForSet(Dto(ValueKind.Number, "12.5"), typeof(double)));

        var notSettable = Assert.Throws<InspectorRpcException>(() =>
            WpfValueCodec.ConvertForSet(Dto(ValueKind.Binding, null), typeof(object)));
        Assert.Equal(InspectorErrorCode.NotSettable, notSettable.Code);

        var invalid = Assert.Throws<InspectorRpcException>(() =>
            WpfValueCodec.ConvertForSet(Dto(ValueKind.Number, "not-a-number"), typeof(double)));
        Assert.Equal(InspectorErrorCode.InvalidQuery, invalid.Code);
        Assert.DoesNotContain("FormatException", invalid.Message, StringComparison.Ordinal);
    }

    private static ValueDto Dto(ValueKind kind, string? text)
        => new(kind, text, null, null, false);

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentCulture;

        public CultureScope(string culture)
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        }

        public void Dispose() => CultureInfo.CurrentCulture = _previous;
    }
}
