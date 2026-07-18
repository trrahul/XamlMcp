namespace XamlMcp.Avalonia.Nodes;

/// <summary>One §8.5 top-level lifecycle event: <c>popup-opened</c> | <c>popup-closed</c> |
/// <c>window-shown</c> | <c>window-hidden</c>. <see cref="TypeName"/>/<see cref="Name"/>
/// describe the popup's child (or the window itself) — never a node id, which would be stale
/// by the time a digest is read.</summary>
public readonly record struct TopLevelJournalEntry(string Kind, string TypeName, string? Name);
