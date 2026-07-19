using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace XamlMcp.Maui.Nodes;

/// <summary>Returns the current MAUI application's logical windows.</summary>
public sealed class MauiRootsProvider(Application application) : IMauiRootsProvider
{
    private readonly Application _application = application
        ?? throw new ArgumentNullException(nameof(application));

    /// <inheritdoc />
    public IReadOnlyList<IVisualTreeElement> GetRoots()
        => _application.Windows.Cast<IVisualTreeElement>().ToArray();
}
