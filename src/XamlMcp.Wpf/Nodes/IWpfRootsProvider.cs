using System.Windows;

namespace XamlMcp.Wpf.Nodes;

/// <summary>Provides inspectable top-level WPF roots owned by the attachment dispatcher.</summary>
public interface IWpfRootsProvider
{
    /// <summary>Returns visible application windows and separately hosted presentation roots.</summary>
    IReadOnlyList<DependencyObject> GetRoots();
}
