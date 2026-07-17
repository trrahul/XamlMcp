using Avalonia.Controls;
using XamlMcp.Avalonia.Nodes;

namespace XamlMcp.Tests.Nodes;

/// <summary>Fixed-list roots provider for headless tests (no desktop lifetime there).</summary>
internal sealed class ListRootsProvider(params TopLevel[] roots) : IRootsProvider
{
    public IReadOnlyList<TopLevel> GetRoots() => roots;
}
