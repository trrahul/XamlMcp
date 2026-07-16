using Avalonia.Controls;
using AvaloniaAiInspector.Agent.Nodes;

namespace AvaloniaAiInspector.Tests.Nodes;

/// <summary>Fixed-list roots provider for headless tests (no desktop lifetime there).</summary>
internal sealed class ListRootsProvider(params TopLevel[] roots) : IRootsProvider
{
    public IReadOnlyList<TopLevel> GetRoots() => roots;
}
