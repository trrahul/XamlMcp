using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Protocol;

public sealed class ProtocolRulesTests
{
    [Fact]
    public void Display_Text_Should_Not_Emit_A_Trailing_High_Surrogate()
    {
        var loneHighAtBoundary = new string('a', ProtocolText.DisplayLength - 1) + '\ud83d' + "tail";
        var pairAtBoundary = new string('a', ProtocolText.DisplayLength - 1) + "🙂tail";

        var lone = ProtocolText.TruncateDisplay(loneHighAtBoundary);
        var pair = ProtocolText.TruncateDisplay(pairAtBoundary);

        Assert.Equal(new string('a', ProtocolText.DisplayLength - 1) + "…", lone);
        Assert.Equal(new string('a', ProtocolText.DisplayLength - 1) + "…", pair);
        Assert.False(char.IsHighSurrogate(lone![^2]));
        Assert.False(char.IsHighSurrogate(pair![^2]));
    }

    [Fact]
    public void Divergent_Display_Text_Should_Reveal_A_Tail_Only_Change()
    {
        var prefix = new string('a', ProtocolText.DisplayLength + 10);

        var (oldText, newText) = ProtocolDigestRules.DivergentDisplayPair(
            prefix + "before",
            prefix + "after");

        Assert.NotEqual(oldText, newText);
        Assert.StartsWith("…", oldText);
        Assert.StartsWith("…", newText);
    }

    [Fact]
    public void Bounded_Value_Should_Be_Surrogate_Safe_And_Preserve_An_Existing_Truncation_Flag()
    {
        var text = new string('a', ProtocolValueRules.MaxTextLength - 1) + "🙂tail";

        var bounded = ProtocolValueRules.Bounded(
            ValueKind.String,
            text,
            nameof(String),
            null);
        var alreadyTruncated = ProtocolValueRules.Bounded(
            ValueKind.String,
            "short",
            nameof(String),
            null,
            truncated: true);

        Assert.True(bounded.Truncated);
        Assert.Equal(ProtocolValueRules.MaxTextLength - 1, bounded.Text!.Length);
        Assert.False(char.IsHighSurrogate(bounded.Text[^1]));
        Assert.True(alreadyTruncated.Truncated);
    }

    [Fact]
    public void Value_Rules_Should_Use_Invariant_Text_And_Recognize_Numeric_Primitives()
    {
        Assert.Equal("1.5", ProtocolValueRules.SafeText(1.5m));
        Assert.True(ProtocolValueRules.IsNumericPrimitive(typeof(decimal)));
        Assert.False(ProtocolValueRules.IsNumericPrimitive(typeof(char)));
        Assert.Equal(
            "<InvalidOperationException in ToString()>",
            ProtocolValueRules.SafeText(new ThrowingValue()));
    }

    private sealed class ThrowingValue
    {
        public override string ToString() => throw new InvalidOperationException();
    }
}
