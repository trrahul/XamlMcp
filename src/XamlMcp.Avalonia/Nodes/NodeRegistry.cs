using Avalonia;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>Stable per-object ids with per-snapshot weak resolution; not thread-safe (UI-dispatch only).</summary>
public sealed class NodeRegistry : NodeRegistry<AvaloniaObject>;
