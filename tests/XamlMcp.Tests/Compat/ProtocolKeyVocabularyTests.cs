using Avalonia.Input;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Compat;

public sealed class ProtocolKeyVocabularyTests
{
    [Fact]
    public void Loaded_Avalonia_Line_Should_Still_Define_Every_Version_1_Key_Name()
    {
        Assert.Equal(
            ProtocolKeyVocabulary.Names.Order(StringComparer.Ordinal),
            Enum.GetNames<Key>().Order(StringComparer.Ordinal));
    }
}
