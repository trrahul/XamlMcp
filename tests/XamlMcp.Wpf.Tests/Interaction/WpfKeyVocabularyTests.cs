using System.Windows.Input;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Interaction;
using Xunit;

namespace XamlMcp.Wpf.Tests.Interaction;

public sealed class WpfKeyVocabularyTests
{
    private static readonly string[] ExpectedUnavailable =
    [
        "FnLeftArrow", "FnRightArrow", "FnUpArrow", "FnDownArrow", "MediaHome",
        "MediaChannelList", "MediaChannelRaise", "MediaChannelLower", "MediaRecord", "MediaRed",
        "MediaGreen", "MediaYellow", "MediaBlue", "MediaMenu", "MediaMore", "MediaOption",
        "MediaInfo", "MediaSearch", "MediaSubtitle", "MediaTvGuide", "MediaPreviousChannel",
    ];

    [Fact]
    public void Vocabulary_Should_Pin_The_223_Names_And_The_Exact_Wpf_Partition()
    {
        Assert.Equal(223, ProtocolKeyVocabulary.Names.Count);
        Assert.Equal(223, ProtocolKeyVocabulary.Names.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(202, WpfKeyVocabulary.Mappings.Count);
        Assert.Equal(ExpectedUnavailable, WpfKeyVocabulary.UnavailableNames);
        Assert.Equal(
            Enum.GetNames<Key>().Order(StringComparer.OrdinalIgnoreCase),
            WpfKeyVocabulary.Mappings.Keys.Order(StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Parse_Should_Distinguish_Mapped_Unavailable_Unknown_And_Numeric_Names()
    {
        Assert.Equal(Key.Enter, WpfKeyVocabulary.Parse("eNtEr"));
        AssertCode(
            InspectorErrorCode.UnsupportedCapability,
            () => WpfKeyVocabulary.Parse("MediaHome"));
        AssertCode(InspectorErrorCode.InvalidQuery, () => WpfKeyVocabulary.Parse("NotAKey"));
        AssertCode(InspectorErrorCode.InvalidQuery, () => WpfKeyVocabulary.Parse("6"));
        AssertCode(InspectorErrorCode.InvalidQuery, () => WpfKeyVocabulary.Parse(null));
    }

    private static void AssertCode(InspectorErrorCode code, Action action)
        => Assert.Equal(code, Assert.Throws<InspectorRpcException>(action).Code);
}
