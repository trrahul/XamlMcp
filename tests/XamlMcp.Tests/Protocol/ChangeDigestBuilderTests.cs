using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Protocol;

/// <summary>Pins the one canonical bounded change-digest contract shared by every agent (finding 1),
/// including the ratified decisions: no path-shift reporting (D1) and ordinal property-key order (D2).</summary>
public sealed class ChangeDigestBuilderTests
{
    /// <summary>A bare reference-identity node; the digest keys by reference, never by value.</summary>
    private sealed class Node;

    private static DigestNodeFacts Facts(
        string path, string type, string? name, params (string Key, string? Value)[] properties)
    {
        var dictionary = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, value) in properties)
        {
            dictionary[key] = value;
        }
        return new DigestNodeFacts(path, type, name, dictionary);
    }

    private static ChangeDigestDto Diff(
        IReadOnlyDictionary<Node, DigestNodeFacts> before,
        IReadOnlyDictionary<Node, DigestNodeFacts> after,
        IReadOnlyList<DigestTopLevelChangeDto>? journal = null,
        int journalTotal = 0,
        IReadOnlyList<string>? renderChanged = null,
        int settleMs = 0,
        bool truncated = false)
        => ChangeDigestBuilder.Diff(
            before, after, journal ?? [], journalTotal, renderChanged, settleMs, truncated);

    [Fact]
    public void Calling_Diff_Should_Report_Added_And_Removed_Nodes_By_Structural_Identity()
    {
        var kept = new Node();
        var gone = new Node();
        var fresh = new Node();
        var before = new Dictionary<Node, DigestNodeFacts>
        {
            [kept] = Facts("/Root", "Root", null),
            [gone] = Facts("/Root/Old", "Old", "old"),
        };
        var after = new Dictionary<Node, DigestNodeFacts>
        {
            [kept] = Facts("/Root", "Root", null),
            [fresh] = Facts("/Root/New", "New", "new"),
        };

        var digest = Diff(before, after);

        var added = Assert.Single(digest.NodesAdded);
        Assert.Equal("New", added.Type);
        Assert.Equal(1, digest.NodesAddedTotal);
        var removed = Assert.Single(digest.NodesRemoved);
        Assert.Equal("Old", removed.Type);
        Assert.Equal(1, digest.NodesRemovedTotal);
        Assert.Empty(digest.PropertyChanges);
    }

    [Fact]
    public void Calling_Diff_Should_Report_A_Changed_Property_With_Old_And_New_Values()
    {
        var node = new Node();
        var before = new Dictionary<Node, DigestNodeFacts>
        {
            [node] = Facts("/A", "Widget", "w", ("isEnabled", "true")),
        };
        var after = new Dictionary<Node, DigestNodeFacts>
        {
            [node] = Facts("/A", "Widget", "w", ("isEnabled", "false")),
        };

        var change = Assert.Single(Diff(before, after).PropertyChanges);

        Assert.Equal("isEnabled", change.Property);
        Assert.Equal("true", change.OldValue);
        Assert.Equal("false", change.NewValue);
        Assert.Equal("/A", change.Node.Path);
    }

    [Fact]
    public void Calling_Diff_Should_Keep_Tail_Only_Text_Changes_Distinguishable_And_Bounded()
    {
        var node = new Node();
        var prefix = new string('a', 300);
        var before = new Dictionary<Node, DigestNodeFacts>
        {
            [node] = Facts("/T", "Text", null, ("text", prefix + "old")),
        };
        var after = new Dictionary<Node, DigestNodeFacts>
        {
            [node] = Facts("/T", "Text", null, ("text", prefix + "new")),
        };

        var change = Assert.Single(Diff(before, after).PropertyChanges, c => c.Property == "text");

        Assert.NotEqual(change.OldValue, change.NewValue);
        Assert.Contains("old", change.OldValue);
        Assert.Contains("new", change.NewValue);
        Assert.True(change.OldValue!.Length <= ProtocolText.DisplayLength + 2);
        Assert.True(change.NewValue!.Length <= ProtocolText.DisplayLength + 2);
    }

    [Fact]
    public void Calling_Diff_Should_Cap_Each_Category_And_Preserve_Totals_And_Truncated_Flag()
    {
        var before = new Dictionary<Node, DigestNodeFacts>();
        var after = new Dictionary<Node, DigestNodeFacts>();
        for (var index = 0; index < 30; index++)
        {
            after[new Node()] = Facts($"/n{index}", "N", null);
        }

        var digest = Diff(before, after, truncated: true);

        Assert.Equal(ProtocolDigestRules.MaxEntriesPerCategory, digest.NodesAdded.Count);
        Assert.Equal(30, digest.NodesAddedTotal);
        Assert.True(digest.Truncated);
    }

    [Fact]
    public void Calling_Diff_Should_Pass_Through_The_Journal_Slice_Capped_With_The_Real_Total()
    {
        var same = new Node();
        var facts = Facts("/R", "R", null);
        var before = new Dictionary<Node, DigestNodeFacts> { [same] = facts };
        var after = new Dictionary<Node, DigestNodeFacts> { [same] = facts };
        var journal = Enumerable.Range(0, 30)
            .Select(_ => new DigestTopLevelChangeDto("popup-opened", "Flyout", null))
            .ToArray();

        var digest = Diff(before, after, journal, journalTotal: 600, settleMs: 42);

        Assert.Equal(ProtocolDigestRules.MaxEntriesPerCategory, digest.TopLevelChanges.Count);
        Assert.Equal(600, digest.TopLevelChangesTotal);
        Assert.Equal("popup-opened", digest.TopLevelChanges[0].Kind);
        Assert.Equal(42, digest.SettleMs);
        Assert.Equal(ProtocolDigestRules.AttributionNote, digest.Attribution);
    }

    [Fact]
    public void Calling_Diff_Should_Not_Report_A_Property_Change_When_Only_The_Path_Shifted()
    {
        // D1: path-shift reporting is dropped. A node whose path changed but whose tracked
        // properties did not must produce NO digest entry.
        var node = new Node();
        var before = new Dictionary<Node, DigestNodeFacts>
        {
            [node] = Facts("/Left/Label", "Label", "l", ("text", "hi")),
        };
        var after = new Dictionary<Node, DigestNodeFacts>
        {
            [node] = Facts("/Right/Label", "Label", "l", ("text", "hi")),
        };

        var digest = Diff(before, after);

        Assert.Empty(digest.PropertyChanges);
        Assert.Empty(digest.NodesAdded);
        Assert.Empty(digest.NodesRemoved);
    }

    [Fact]
    public void Calling_Diff_Should_Emit_Property_Changes_In_Ordinal_Key_Order()
    {
        // D2: ordinal property-key order is canonical.
        var node = new Node();
        var before = new Dictionary<Node, DigestNodeFacts>
        {
            [node] = Facts("/N", "N", null, ("charlie", "0"), ("alpha", "0"), ("bravo", "0")),
        };
        var after = new Dictionary<Node, DigestNodeFacts>
        {
            [node] = Facts("/N", "N", null, ("charlie", "1"), ("alpha", "1"), ("bravo", "1")),
        };

        var properties = Diff(before, after).PropertyChanges.Select(c => c.Property).ToArray();

        Assert.Equal(["alpha", "bravo", "charlie"], properties);
    }

    [Fact]
    public void Calling_Diff_Should_Keep_The_Ordinal_First_Property_Changes_When_Over_The_Cap()
    {
        // D2: which entries survive the per-category cap is decided by ordinal key order.
        var node = new Node();
        var beforeProps = Enumerable.Range(0, 25)
            .Select(i => ($"p{i:00}", (string?)"0")).ToArray();
        var afterProps = Enumerable.Range(0, 25)
            .Select(i => ($"p{i:00}", (string?)"1")).ToArray();
        var before = new Dictionary<Node, DigestNodeFacts>
        {
            [node] = Facts("/N", "N", null, beforeProps),
        };
        var after = new Dictionary<Node, DigestNodeFacts>
        {
            [node] = Facts("/N", "N", null, afterProps),
        };

        var digest = Diff(before, after);

        Assert.Equal(ProtocolDigestRules.MaxEntriesPerCategory, digest.PropertyChanges.Count);
        Assert.Equal(25, digest.PropertyChangesTotal);
        Assert.Equal("p00", digest.PropertyChanges[0].Property);
        Assert.Equal("p19", digest.PropertyChanges[^1].Property);
    }
}
