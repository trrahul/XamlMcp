using Microsoft.Maui;
using Microsoft.Maui.Controls;
using XamlMcp.Maui.Observation;
using Xunit;

namespace XamlMcp.Maui.Tests.Observation;

public sealed class MauiTreeFingerprintTests
{
    [Fact]
    public void Capture_Should_Record_Stable_Paths_Selected_Properties_And_Cycles_Once()
    {
        var label = new Label { AutomationId = "status", Text = "before", IsEnabled = false };
        var root = new Grid { AutomationId = "root" };
        root.Children.Add(label);

        var fingerprint = MauiTreeFingerprint.Capture([root]);

        var facts = fingerprint.Nodes[label];
        Assert.Equal("/Grid#root/Label#status", facts.Path);
        Assert.Equal("before", facts.Properties["text"]);
        Assert.Equal("false", facts.Properties["isEnabled"]);
        Assert.Contains("0,0", facts.Properties["bounds"], StringComparison.Ordinal);

        var cycle = new CycleNode();
        cycle.Child = cycle;
        Assert.Single(MauiTreeFingerprint.Capture([cycle]).Nodes);
    }

    [Fact]
    public void Capture_Should_Mark_An_Over_Cap_Tree_Truncated()
    {
        var root = new ManyChildrenNode(MauiTreeFingerprint.MaximumNodes + 5);

        var fingerprint = MauiTreeFingerprint.Capture([root]);

        Assert.True(fingerprint.Truncated);
        Assert.Equal(MauiTreeFingerprint.MaximumNodes, fingerprint.Nodes.Count);
    }

    private sealed class CycleNode : IVisualTreeElement
    {
        public IVisualTreeElement? Child { get; set; }
        public IReadOnlyList<IVisualTreeElement> GetVisualChildren() => Child is null ? [] : [Child];
        public IVisualTreeElement? GetVisualParent() => null;
    }

    private sealed class ManyChildrenNode : IVisualTreeElement
    {
        private readonly IVisualTreeElement[] _children;
        public ManyChildrenNode(int count) => _children = Enumerable.Range(0, count)
            .Select(_ => (IVisualTreeElement)new LeafNode()).ToArray();
        public IReadOnlyList<IVisualTreeElement> GetVisualChildren() => _children;
        public IVisualTreeElement? GetVisualParent() => null;
    }

    private sealed class LeafNode : IVisualTreeElement
    {
        public IReadOnlyList<IVisualTreeElement> GetVisualChildren() => [];
        public IVisualTreeElement? GetVisualParent() => null;
    }
}
