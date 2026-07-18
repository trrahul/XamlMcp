namespace XamlMcp.Avalonia.Nodes;

/// <summary>Which framework-extension search predicates this agent supports.</summary>
public sealed record SearchCapabilities(bool StyleClass = true, bool PseudoClass = true);
