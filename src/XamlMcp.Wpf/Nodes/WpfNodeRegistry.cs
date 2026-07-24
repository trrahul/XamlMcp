using System.Windows;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Wpf.Nodes;

/// <summary>Stable weak WPF object ids with snapshot-scoped reverse resolution.</summary>
public sealed class WpfNodeRegistry : NodeRegistry<DependencyObject>;
