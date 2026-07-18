namespace XamlMcp.Avalonia.Nodes;

/// <summary>One top-level lifecycle event (popup open/close, window show/hide); never carries a node id.</summary>
public readonly record struct TopLevelJournalEntry(string Kind, string TypeName, string? Name);
