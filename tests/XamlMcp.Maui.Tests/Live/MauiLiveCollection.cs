using Xunit;

namespace XamlMcp.Maui.Tests.Live;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MauiLiveCollection
{
    public const string Name = "MAUI live desktop";
}
