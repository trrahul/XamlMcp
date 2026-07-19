using Microsoft.Maui;

namespace XamlMcp.Maui.Nodes;

/// <summary>Supplies the current MAUI logical window roots.</summary>
public interface IMauiRootsProvider
{
    /// <summary>Returns logical roots for the current application.</summary>
    IReadOnlyList<IVisualTreeElement> GetRoots();
}
