namespace XamlMcp.Avalonia.Nodes;

/// <summary>
/// Which framework-extension search predicates this agent supports (amendment A1). Avalonia
/// supports both; the record exists so the gate is testable and so XamlMcp.Wpf can say no.
/// </summary>
public sealed record SearchCapabilities(bool StyleClass = true, bool PseudoClass = true);
