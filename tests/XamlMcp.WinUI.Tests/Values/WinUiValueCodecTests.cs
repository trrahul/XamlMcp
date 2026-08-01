using System.Collections;
using System.Globalization;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Values;
using XamlMcp.Tests.Shared;
using Xunit;

namespace XamlMcp.WinUI.Tests.Values;

public sealed class WinUiValueCodecTests
{
    [Fact]
    public void ConvertForSet_Should_Match_The_Canonical_Mutation_Matrix()
        => ValueMutationConformanceCases.AssertAll(
            WinUiValueCodec.ConvertForSet,
            ValueMutationFramework.WinUi);

    [Fact]
    public async Task Encode_Should_Classify_The_Bounded_Protocol_Vocabulary()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var values = new (object? Value, ValueKind Kind)[]
            {
                (null, ValueKind.Null),
                (true, ValueKind.Boolean),
                (12.5, ValueKind.Number),
                ("hello", ValueKind.String),
                (HorizontalAlignment.Center, ValueKind.Enum),
                (Colors.CornflowerBlue, ValueKind.Color),
                (new SolidColorBrush(Colors.Red), ValueKind.Brush),
                (new LinearGradientBrush(), ValueKind.Brush),
                (new Thickness(1, 2, 3, 4), ValueKind.Thickness),
                (new Rect(1, 2, 3, 4), ValueKind.Rect),
                (new Point(1, 2), ValueKind.Point),
                (new Binding { Path = new PropertyPath("Name") }, ValueKind.Binding),
                (new ControlTemplate(), ValueKind.Template),
                (new Button { Name = "target" }, ValueKind.ControlRef),
                (new[] { 1, 2, 3, 4 }, ValueKind.Collection),
                (new object(), ValueKind.Complex),
                (DependencyProperty.UnsetValue, ValueKind.Unset),
            };

            foreach (var (value, kind) in values)
            {
                var encoded = WinUiValueCodec.Encode(value);
                Assert.Equal(kind, encoded.Kind);
                Assert.True(encoded.Text is null || encoded.Text.Length <= WinUiValueCodec.MaxTextLength);
            }

            Assert.Equal("Button#target", WinUiValueCodec.Encode(values[13].Value).Summary);
            return true;
        });
    }

    [Fact]
    public void Encode_Should_Use_Invariant_Bounded_Depth_One_Summaries()
    {
        using var culture = new CultureScope("fr-FR");

        Assert.Equal("12.5", WinUiValueCodec.Encode(12.5).Text);
        var collection = WinUiValueCodec.Encode(new[] { "one", "two", "three", "four" });
        Assert.Contains("count: 4", collection.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("four", collection.Summary, StringComparison.Ordinal);
        var hostile = WinUiValueCodec.Encode(new ThrowingEnumerable());
        Assert.Contains("InvalidOperationException", hostile.Summary, StringComparison.Ordinal);

        var longText = WinUiValueCodec.Encode(new string('x', 300));
        Assert.True(longText.Truncated);
        Assert.Equal(WinUiValueCodec.MaxTextLength, longText.Text!.Length);
    }

    [Fact]
    public async Task ConvertForSet_Should_Convert_Public_WinUi_Types_And_Reject_ReadOnly_Kinds()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            Assert.Equal(new Thickness(1, 2, 3, 4),
                WinUiValueCodec.ConvertForSet(Dto(ValueKind.Thickness, "1,2,3,4"), typeof(Thickness)));
            Assert.Equal(HorizontalAlignment.Right,
                WinUiValueCodec.ConvertForSet(Dto(ValueKind.Enum, "Right"), typeof(HorizontalAlignment)));
            Assert.Equal(12.5,
                WinUiValueCodec.ConvertForSet(Dto(ValueKind.Number, "12.5"), typeof(double)));
            Assert.Equal(Colors.Red,
                WinUiValueCodec.ConvertForSet(Dto(ValueKind.Color, "#FFFF0000"), typeof(Color)));
            Assert.IsType<SolidColorBrush>(
                WinUiValueCodec.ConvertForSet(Dto(ValueKind.Brush, "#FFFF0000"), typeof(Brush)));

            AssertCode(InspectorErrorCode.NotSettable, () =>
                WinUiValueCodec.ConvertForSet(Dto(ValueKind.Binding, null), typeof(object)));
            AssertCode(InspectorErrorCode.NotSettable, () =>
                WinUiValueCodec.ConvertForSet(Dto(ValueKind.Complex, "x"), typeof(object)));
            AssertCode(InspectorErrorCode.InvalidQuery, () =>
                WinUiValueCodec.ConvertForSet(Dto(ValueKind.Number, "bad"), typeof(double)));
            return true;
        });
    }

    private static ValueDto Dto(ValueKind kind, string? text) => new(kind, text, null, null, false);

    private static void AssertCode(InspectorErrorCode code, Action action)
        => Assert.Equal(code, Assert.Throws<InspectorRpcException>(action).Code);

    private sealed class ThrowingEnumerable : IEnumerable
    {
        public IEnumerator GetEnumerator() => throw new InvalidOperationException("probe");
    }

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentCulture;
        public CultureScope(string culture) => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        public void Dispose() => CultureInfo.CurrentCulture = _previous;
    }
}
