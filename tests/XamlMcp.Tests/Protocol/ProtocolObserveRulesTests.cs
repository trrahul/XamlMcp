using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Protocol;

public sealed class ProtocolObserveRulesTests
{
    [Fact]
    public void Effective_Settle_Should_Return_Zero_When_Disabled()
        => Assert.Equal(0, ProtocolObserveRules.EffectiveSettleMs(
            new ObserveOptionsDto { Enabled = false, SettleMs = 4000 }));

    [Fact]
    public void Effective_Settle_Should_Use_The_Default_When_Options_Are_Null()
        => Assert.Equal(ProtocolObserveRules.DefaultSettleMs, ProtocolObserveRules.EffectiveSettleMs(null));

    [Fact]
    public void Effective_Settle_Should_Clamp_A_Negative_Value_To_Zero()
        => Assert.Equal(0, ProtocolObserveRules.EffectiveSettleMs(
            new ObserveOptionsDto { SettleMs = -10 }));

    [Fact]
    public void Effective_Settle_Should_Clamp_An_Oversized_Value_To_The_Maximum()
        => Assert.Equal(ProtocolObserveRules.MaxSettleMs, ProtocolObserveRules.EffectiveSettleMs(
            new ObserveOptionsDto { SettleMs = 9999 }));

    [Fact]
    public void Effective_Settle_Should_Pass_Through_An_In_Range_Value()
        => Assert.Equal(1234, ProtocolObserveRules.EffectiveSettleMs(
            new ObserveOptionsDto { SettleMs = 1234 }));
}
