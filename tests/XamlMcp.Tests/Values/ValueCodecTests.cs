using System.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using XamlMcp.Tests.Shared;
using Xunit;

namespace XamlMcp.Tests.Values;

public class ValueCodecTests
{
    [Fact]
    public void ConvertForSet_Should_Match_The_Canonical_Mutation_Matrix()
        => ValueMutationConformanceCases.AssertAll(
            ValueCodec.ConvertForSet,
            ValueMutationFramework.Avalonia);

    // --- Encode: one fact per ValueKind ---

    [Fact]
    public void Encode_Null_Should_Return_Null_Kind()
    {
        var dto = ValueCodec.Encode(null);

        Assert.Equal(ValueKind.Null, dto.Kind);
        Assert.Null(dto.Text);
    }

    [Fact]
    public void Encode_Bool_Should_Return_Boolean_Kind()
    {
        var dto = ValueCodec.Encode(true);

        Assert.Equal(ValueKind.Boolean, dto.Kind);
        Assert.Equal("True", dto.Text);
        Assert.Equal("Boolean", dto.TypeName);
    }

    [Theory]
    [InlineData(42)]
    [InlineData(3.5)]
    [InlineData(1_000_000L)]
    public void Encode_Numeric_Primitive_Should_Return_Number_Kind(object numeric)
    {
        var dto = ValueCodec.Encode(numeric);

        Assert.Equal(ValueKind.Number, dto.Kind);
        Assert.Equal(numeric.GetType().Name, dto.TypeName);
    }

    [Fact]
    public void Encode_Decimal_Should_Return_Number_Kind()
    {
        var dto = ValueCodec.Encode(1.5m);

        Assert.Equal(ValueKind.Number, dto.Kind);
        Assert.Equal("1.5", dto.Text);
        Assert.Equal("Decimal", dto.TypeName);
    }

    [Fact]
    public void Encode_Double_Should_Use_Invariant_Culture_Decimal_Point()
    {
        var dto = ValueCodec.Encode(3.25d);

        Assert.Equal(ValueKind.Number, dto.Kind);
        Assert.Equal("3.25", dto.Text);
    }

    [Fact]
    public void Encode_String_Should_Return_String_Kind()
    {
        var dto = ValueCodec.Encode("hello");

        Assert.Equal(ValueKind.String, dto.Kind);
        Assert.Equal("hello", dto.Text);
        Assert.Equal("String", dto.TypeName);
    }

    [Fact]
    public void Encode_Enum_Should_Return_Enum_Kind_With_Member_Name_As_Text()
    {
        var dto = ValueCodec.Encode(Orientation.Horizontal);

        Assert.Equal(ValueKind.Enum, dto.Kind);
        Assert.Equal("Horizontal", dto.Text);
        Assert.Equal("Orientation", dto.TypeName);
    }

    [Fact]
    public void Encode_Color_Should_Return_Color_Kind_With_ToString_Text()
    {
        var color = Color.FromArgb(0xFF, 0x11, 0x22, 0x33);

        var dto = ValueCodec.Encode(color);

        Assert.Equal(ValueKind.Color, dto.Kind);
        Assert.Equal(color.ToString(), dto.Text);
        Assert.Equal("Color", dto.TypeName);
    }

    [Fact]
    public async Task Encode_SolidColorBrush_Should_Return_Brush_Kind_With_Color_And_Opacity_Summary()
    {
        // Brush : Animatable : AvaloniaObject - construction requires the UI thread once the
        // shared headless session is active (as it is for the rest of the suite).
        var dto = await HeadlessFixture.Dispatch(() =>
        {
            var brush = new SolidColorBrush(Colors.Red, 0.5);
            return ValueCodec.Encode(brush);
        });

        Assert.Equal(ValueKind.Brush, dto.Kind);
        Assert.Equal("SolidColorBrush", dto.TypeName);
        Assert.Contains(Colors.Red.ToString(), dto.Summary);
        Assert.Contains("0.5", dto.Summary);
    }

    [Fact]
    public async Task Encode_Non_Solid_Brush_Should_Return_Brush_Kind_With_Type_Name_Summary()
    {
        var dto = await HeadlessFixture.Dispatch(() =>
        {
            var brush = new LinearGradientBrush();
            return ValueCodec.Encode(brush);
        });

        Assert.Equal(ValueKind.Brush, dto.Kind);
        Assert.Equal("LinearGradientBrush", dto.TypeName);
        Assert.Equal("LinearGradientBrush", dto.Summary);
    }

    [Fact]
    public void Encode_Thickness_Should_Return_Thickness_Kind_With_Invariant_ToString_Text()
    {
        var thickness = new global::Avalonia.Thickness(1, 2, 3, 4);

        var dto = ValueCodec.Encode(thickness);

        Assert.Equal(ValueKind.Thickness, dto.Kind);
        Assert.Equal(thickness.ToString(), dto.Text);
    }

    [Fact]
    public void Encode_Rect_Should_Return_Rect_Kind_With_Invariant_ToString_Text()
    {
        var rect = new global::Avalonia.Rect(0, 0, 100, 50);

        var dto = ValueCodec.Encode(rect);

        Assert.Equal(ValueKind.Rect, dto.Kind);
        Assert.Equal(rect.ToString(), dto.Text);
    }

    [Fact]
    public void Encode_Point_Should_Return_Point_Kind_With_Invariant_ToString_Text()
    {
        var point = new global::Avalonia.Point(1.5, 2.5);

        var dto = ValueCodec.Encode(point);

        Assert.Equal(ValueKind.Point, dto.Kind);
        Assert.Equal(point.ToString(), dto.Text);
    }

    [Fact]
    public void Encode_Binding_Should_Return_Binding_Kind_With_Type_Name_Summary()
    {
        // Binding, not IBinding: the marker interface was removed entirely on the 12.x line
        // (BindingBase implements no interfaces there), so classification goes through the
        // BindingBase base class instead - see ValueCodec's comment on that branch.
        var binding = new Binding("Text");

        var dto = ValueCodec.Encode(binding);

        Assert.Equal(ValueKind.Binding, dto.Kind);
        Assert.Equal("Binding", dto.TypeName);
        Assert.Equal("Binding", dto.Summary);
    }

    [Fact]
    public void Encode_DataTemplate_Should_Return_Template_Kind()
    {
        IDataTemplate template = new FuncDataTemplate<object>((_, _) => new TextBlock());

        var dto = ValueCodec.Encode(template);

        Assert.Equal(ValueKind.Template, dto.Kind);
    }

    [Fact]
    public void Encode_StylingTemplate_Should_Return_Template_Kind()
    {
        // global::Avalonia.Styling.ITemplate does not cover the 2-arg ITemplate<TParam,TControl> family
        // (IDataTemplate) - this test exercises that other branch.
        global::Avalonia.Styling.ITemplate template = new FuncTemplate<Control>(() => new TextBlock());

        var dto = ValueCodec.Encode(template);

        Assert.Equal(ValueKind.Template, dto.Kind);
    }

    [Fact]
    public async Task Encode_Named_Control_Should_Return_ControlRef_Kind_With_TypeAndName_Summary()
    {
        var dto = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Name = "ok" };
            return ValueCodec.Encode(button);
        });

        Assert.Equal(ValueKind.ControlRef, dto.Kind);
        Assert.Equal("Button", dto.TypeName);
        Assert.Equal("Button#ok", dto.Summary);
    }

    [Fact]
    public async Task Encode_Unnamed_Control_Should_Return_ControlRef_Kind_With_Type_Name_Only()
    {
        var dto = await HeadlessFixture.Dispatch(() => ValueCodec.Encode(new Button()));

        Assert.Equal(ValueKind.ControlRef, dto.Kind);
        Assert.Equal("Button", dto.Summary);
    }

    [Fact]
    public async Task Encode_Collection_Should_Return_Collection_Kind_With_Count_And_First_Three()
    {
        var dto = await HeadlessFixture.Dispatch(() =>
        {
            var children = new List<int> { 1, 2, 3, 4, 5 };
            return ValueCodec.Encode(children);
        });

        Assert.Equal(ValueKind.Collection, dto.Kind);
        Assert.Equal("count: 5; first: 1, 2, 3", dto.Summary);
    }

    [Fact]
    public void Encode_NonCollection_Enumerable_Should_Omit_Count_From_Summary()
    {
        var dto = ValueCodec.Encode(EnumerateThree());

        Assert.Equal(ValueKind.Collection, dto.Kind);
        Assert.Equal("first: a, b, c", dto.Summary);
    }

    private static IEnumerable<string> EnumerateThree()
    {
        yield return "a";
        yield return "b";
        yield return "c";
    }

    [Fact]
    public void Encode_Complex_Object_Should_Return_Complex_Kind_With_TypeName_Summary_And_Invariant_Text()
    {
        var value = new Uri("https://example.com/");

        var dto = ValueCodec.Encode(value);

        Assert.Equal(ValueKind.Complex, dto.Kind);
        Assert.Equal("Uri", dto.Summary);
        Assert.Equal(value.ToString(), dto.Text);
    }

    // --- Exception-safety: Encode never throws for exotic values (finding fix) ---

    [Fact]
    public void Encode_Value_With_Throwing_ToString_Should_Return_Complex_Kind_With_Placeholder_Text()
    {
        var dto = ValueCodec.Encode(new ThrowingToStringValue());

        Assert.Equal(ValueKind.Complex, dto.Kind);
        Assert.Equal("<InvalidOperationException in ToString()>", dto.Text);
        Assert.Equal(nameof(ThrowingToStringValue), dto.TypeName);
    }

    [Fact]
    public void Encode_Collection_With_Throwing_Enumerator_Should_Return_Collection_Kind_With_Placeholder_Summary()
    {
        var dto = ValueCodec.Encode(new ThrowingEnumerable());

        Assert.Equal(ValueKind.Collection, dto.Kind);
        Assert.Contains("InvalidOperationException", dto.Summary);
        Assert.Contains("while enumerating", dto.Summary);
    }

    [Fact]
    public void Encode_Collection_With_Item_Whose_ToString_Throws_Should_Use_Placeholder_For_That_Item()
    {
        var items = new List<object> { new ThrowingToStringValue() };

        var dto = ValueCodec.Encode(items);

        Assert.Equal(ValueKind.Collection, dto.Kind);
        // Each sample is truncated to 32 chars (CollectionSampleLength) before joining, so only
        // the placeholder's prefix survives - "<InvalidOperationException in ToString()>" is 42.
        Assert.Contains("<InvalidOperationException", dto.Summary);
    }

    private sealed class ThrowingToStringValue
    {
        public override string ToString() => throw new InvalidOperationException("boom");
    }

    private sealed class ThrowingEnumerable : IEnumerable
    {
        public IEnumerator GetEnumerator() => new ThrowingEnumerator();
    }

    private sealed class ThrowingEnumerator : IEnumerator
    {
        public object? Current => null;

        public bool MoveNext() => throw new InvalidOperationException("boom");

        public void Reset()
        {
        }
    }

    // --- Truncation ---

    [Fact]
    public void Encode_Long_String_Should_Truncate_At_256_Chars_And_Set_Truncated_Flag()
    {
        var longString = new string('x', 1000);

        var dto = ValueCodec.Encode(longString);

        Assert.Equal(256, dto.Text!.Length);
        Assert.True(dto.Truncated);
    }

    [Fact]
    public void Encode_Short_String_Should_Not_Set_Truncated_Flag()
    {
        var dto = ValueCodec.Encode("short");

        Assert.False(dto.Truncated);
    }

    // --- ConvertForSet: round-trips ---

    [Fact]
    public void ConvertForSet_Bool_Should_Round_Trip()
    {
        var result = ValueCodec.ConvertForSet(ValueCodec.Encode(true), typeof(bool));

        Assert.Equal(true, result);
    }

    [Fact]
    public void ConvertForSet_Int_Should_Round_Trip()
    {
        var result = ValueCodec.ConvertForSet(ValueCodec.Encode(42), typeof(int));

        Assert.Equal(42, result);
    }

    [Fact]
    public void ConvertForSet_Double_Should_Round_Trip()
    {
        var result = ValueCodec.ConvertForSet(ValueCodec.Encode(3.25d), typeof(double));

        Assert.Equal(3.25d, result);
    }

    [Fact]
    public void ConvertForSet_String_Should_Round_Trip()
    {
        var result = ValueCodec.ConvertForSet(ValueCodec.Encode("hello"), typeof(string));

        Assert.Equal("hello", result);
    }

    [Fact]
    public void ConvertForSet_Enum_Should_Round_Trip()
    {
        var result = ValueCodec.ConvertForSet(
            ValueCodec.Encode(Orientation.Vertical), typeof(Orientation));

        Assert.Equal(Orientation.Vertical, result);
    }

    [Fact]
    public void ConvertForSet_Color_Should_Round_Trip()
    {
        var color = Color.FromArgb(0xFF, 0x11, 0x22, 0x33);

        var result = ValueCodec.ConvertForSet(ValueCodec.Encode(color), typeof(Color));

        Assert.Equal(color, result);
    }

    [Fact]
    public void ConvertForSet_Thickness_Should_Round_Trip()
    {
        var thickness = new global::Avalonia.Thickness(1, 2, 3, 4);

        var result = ValueCodec.ConvertForSet(ValueCodec.Encode(thickness), typeof(global::Avalonia.Thickness));

        Assert.Equal(thickness, result);
    }

    [Fact]
    public void ConvertForSet_Point_Should_Round_Trip()
    {
        var point = new global::Avalonia.Point(1.5, 2.5);

        var result = ValueCodec.ConvertForSet(ValueCodec.Encode(point), typeof(global::Avalonia.Point));

        Assert.Equal(point, result);
    }

    [Fact]
    public void ConvertForSet_Brush_Should_Round_Trip_As_IBrush()
    {
        var dto = new ValueDto(ValueKind.Brush, "#FF112233", "SolidColorBrush", "SolidColorBrush", false);

        var result = ValueCodec.ConvertForSet(dto, typeof(IBrush));

        var solid = Assert.IsAssignableFrom<ISolidColorBrush>(result);
        Assert.Equal(Color.FromArgb(0xFF, 0x11, 0x22, 0x33), solid.Color);
    }

    [Fact]
    public void ConvertForSet_CornerRadius_Should_Round_Trip()
    {
        var cornerRadius = new global::Avalonia.CornerRadius(1, 2, 3, 4);
        // CornerRadius has no dedicated ValueKind (Encode never classifies it) - a wire DTO for
        // a settable CornerRadius property carries a generic kind; String is representative.
        var dto = new ValueDto(
            ValueKind.String, cornerRadius.ToString(), "CornerRadius", null, false);

        var result = ValueCodec.ConvertForSet(dto, typeof(global::Avalonia.CornerRadius));

        Assert.Equal(cornerRadius, result);
    }

    [Fact]
    public void ConvertForSet_NullableDouble_With_Empty_Text_Should_Return_Null()
    {
        var dto = new ValueDto(ValueKind.Null, null, null, null, false);

        var result = ValueCodec.ConvertForSet(dto, typeof(double?));

        Assert.Null(result);
    }

    [Fact]
    public void ConvertForSet_NullableDouble_With_Text_Should_Round_Trip()
    {
        var dto = new ValueDto(ValueKind.Number, "3.25", "Double", null, false);

        var result = ValueCodec.ConvertForSet(dto, typeof(double?));

        Assert.Equal(3.25d, result);
    }

    // --- ConvertForSet: Null-kind handling (finding fix) ---

    [Fact]
    public void ConvertForSet_Null_Onto_String_Property_Should_Return_Null()
    {
        var dto = new ValueDto(ValueKind.Null, null, null, null, false);

        var result = ValueCodec.ConvertForSet(dto, typeof(string));

        Assert.Null(result);
    }

    [Fact]
    public void ConvertForSet_Null_Onto_IBrush_Property_Should_Return_Null()
    {
        var dto = new ValueDto(ValueKind.Null, null, null, null, false);

        var result = ValueCodec.ConvertForSet(dto, typeof(IBrush));

        Assert.Null(result);
    }

    [Fact]
    public void ConvertForSet_Null_Onto_NonNullable_Double_Property_Should_Throw_InvalidQuery()
    {
        var dto = new ValueDto(ValueKind.Null, null, null, null, false);

        var ex = Assert.Throws<InspectorRpcException>(
            () => ValueCodec.ConvertForSet(dto, typeof(double)));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    // --- ConvertForSet/EncodeBrush: solid-brush round-trip (finding fix) ---

    [Fact]
    public async Task ConvertForSet_Encoded_SolidColorBrush_Should_Round_Trip_To_The_Same_Color()
    {
        var dto = await HeadlessFixture.Dispatch(() => ValueCodec.Encode(new SolidColorBrush(Colors.Red)));

        var result = ValueCodec.ConvertForSet(dto, typeof(IBrush));

        var solid = Assert.IsAssignableFrom<ISolidColorBrush>(result);
        Assert.Equal(Colors.Red, solid.Color);
    }

    [Fact]
    public async Task ConvertForSet_Encoded_Gradient_Brush_Should_Throw_InvalidQuery_Not_A_Parse_Crash()
    {
        var dto = await HeadlessFixture.Dispatch(() => ValueCodec.Encode(new LinearGradientBrush()));

        var ex = Assert.Throws<InspectorRpcException>(() => ValueCodec.ConvertForSet(dto, typeof(IBrush)));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    // --- Encode: exotic-value gaps beyond a throwing MoveNext (finding fix) ---

    [Fact]
    public void Encode_Collection_With_Throwing_Enumerator_Dispose_Should_Return_Collection_Kind_With_Placeholder_Summary()
    {
        var dto = ValueCodec.Encode(new ThrowingDisposeEnumerable());

        Assert.Equal(ValueKind.Collection, dto.Kind);
        Assert.Contains("InvalidOperationException", dto.Summary);
        Assert.Contains("while enumerating", dto.Summary);
    }

    [Fact]
    public void Encode_Collection_Whose_Count_Throws_Should_Return_Collection_Kind_With_Placeholder_Summary()
    {
        var dto = ValueCodec.Encode(new ThrowingCountCollection());

        Assert.Equal(ValueKind.Collection, dto.Kind);
        Assert.Contains("InvalidOperationException", dto.Summary);
    }

    private sealed class ThrowingDisposeEnumerable : IEnumerable
    {
        public IEnumerator GetEnumerator() => new ThrowingDisposeEnumerator();
    }

    private sealed class ThrowingDisposeEnumerator : IEnumerator, IDisposable
    {
        private int _index;

        public object? Current => _index;

        public bool MoveNext() => _index++ < 1;

        public void Reset()
        {
        }

        public void Dispose() => throw new InvalidOperationException("dispose boom");
    }

    private sealed class ThrowingCountCollection : ICollection
    {
        public int Count => throw new InvalidOperationException("count boom");

        public bool IsSynchronized => false;

        public object SyncRoot => this;

        public void CopyTo(Array array, int index)
        {
        }

        public IEnumerator GetEnumerator() => new List<int> { 1, 2 }.GetEnumerator();
    }

    // --- Encode: 11.x-only custom IBinding implementor (nit fix) ---

    [Fact]
    public void Encode_Custom_IBinding_Implementor_Should_Return_Binding_Kind()
    {
        var dto = ValueCodec.Encode(new global::Avalonia.Data.FakeIBindingImplementor());

        Assert.Equal(ValueKind.Binding, dto.Kind);
    }

    // --- ConvertForSet: errors ---

    [Fact]
    public void ConvertForSet_Binding_Kind_Should_Throw_NotSettable()
    {
        var dto = new ValueDto(ValueKind.Binding, null, "Binding", "Binding", false);

        var ex = Assert.Throws<InspectorRpcException>(
            () => ValueCodec.ConvertForSet(dto, typeof(Binding)));

        Assert.Equal(InspectorErrorCode.NotSettable, ex.Code);
    }

    [Fact]
    public void ConvertForSet_Collection_Kind_Should_Throw_NotSettable()
    {
        var dto = new ValueDto(ValueKind.Collection, null, "List", "count: 0", false);

        var ex = Assert.Throws<InspectorRpcException>(
            () => ValueCodec.ConvertForSet(dto, typeof(IList)));

        Assert.Equal(InspectorErrorCode.NotSettable, ex.Code);
    }

    [Fact]
    public void ConvertForSet_Invalid_Text_For_Double_Should_Throw_InvalidQuery()
    {
        var dto = new ValueDto(ValueKind.String, "potato", "String", null, false);

        var ex = Assert.Throws<InspectorRpcException>(
            () => ValueCodec.ConvertForSet(dto, typeof(double)));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public void ConvertForSet_Unset_Kind_Should_Throw_InvalidOperationException()
    {
        var dto = new ValueDto(ValueKind.Unset, null, null, null, false);

        Assert.Throws<InvalidOperationException>(() => ValueCodec.ConvertForSet(dto, typeof(double)));
    }
}
