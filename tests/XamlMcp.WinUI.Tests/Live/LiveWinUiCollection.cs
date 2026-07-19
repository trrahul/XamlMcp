using Xunit;

namespace XamlMcp.WinUI.Tests.Live;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LiveWinUiCollection
{
    public const string Name = "WinUI live process";
}
