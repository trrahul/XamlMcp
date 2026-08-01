using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Values;

namespace XamlMcp.Wpf.Observation;

/// <summary>Reads one coherent WPF target state on the owning dispatcher.</summary>
public sealed class WpfWaitForService
{
    private readonly WpfNodeRegistry _nodes;
    private readonly WpfPropertyService _properties;
    private readonly TargetResolver<DependencyObject> _resolver;

    /// <summary>Creates a wait probe over the live WPF visual tree.</summary>
    public WpfWaitForService(
        WpfNodeRegistry nodes,
        IWpfRootsProvider roots,
        WpfPropertyService properties)
    {
        _nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
        ArgumentNullException.ThrowIfNull(roots);
        _properties = properties ?? throw new ArgumentNullException(nameof(properties));
        _resolver = new TargetResolver<DependencyObject>(
            nodes,
            roots.GetRoots,
            Children,
            Describe);
    }

    /// <summary>Probes the requested target and condition state. Dispatcher thread only.</summary>
    public WaitObservedStateDto Probe(WaitForRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        RejectStyleClass(request.Target);
        var match = ResolveTarget(request.Target);
        var node = match.Node;
        var propertyValue = node is not null && request.Property is { } predicate
            ? ReadProperty(match.Reference!.Value, predicate)
            : null;

        return new WaitObservedStateDto(
            Exists: node is not null,
            Reference: match.Reference,
            Visible: node is UIElement visible ? visible.IsVisible : null,
            Enabled: node switch
            {
                UIElement input => input.IsEnabled,
                ContentElement input => input.IsEnabled,
                _ => null,
            },
            Focused: node switch
            {
                UIElement focus => focus.IsFocused,
                ContentElement focus => focus.IsFocused,
                _ => null,
            },
            PropertyValue: propertyValue,
            TotalMatches: match.TotalMatches,
            Candidates: match.Candidates);
    }

    private TargetProbeResult<DependencyObject> ResolveTarget(TargetDto target)
    {
        if (target.SnapshotId is null && target.NodeId is null)
        {
            return _resolver.ProbeLocator(target);
        }

        var reference = _resolver.Resolve(target);
        return new TargetProbeResult<DependencyObject>(
            _nodes.Resolve(reference), reference, 1, []);
    }

    private ValueDto ReadProperty(NodeRef reference, WaitPropertyPredicateDto predicate)
    {
        var matches = _properties.GetProps(new PropsRequest
            {
                Ref = reference,
                Filter = predicate.Name,
            })
            .Properties
            .Where(property => string.Equals(property.Name, predicate.Name, StringComparison.Ordinal))
            .Where(property => predicate.Owner is null
                || string.Equals(property.OwnerType, predicate.Owner, StringComparison.Ordinal))
            .ToArray();

        if (matches.Length == 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                $"WPF property '{predicate.Name}' is unavailable on the target.");
        }
        if (matches.Length > 1)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"property '{predicate.Name}' is ambiguous - specify owner");
        }
        return matches[0].Value;
    }

    private static IReadOnlyList<DependencyObject> Children(DependencyObject node)
    {
        var result = new List<DependencyObject>();
        var seen = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        if (node is Visual or Visual3D)
        {
            var count = VisualTreeHelper.GetChildrenCount(node);
            for (var index = 0; index < count; index++)
            {
                var child = VisualTreeHelper.GetChild(node, index);
                if (seen.Add(child)) result.Add(child);
            }
        }
        if (node is TextBlock textBlock)
        {
            foreach (Inline inline in textBlock.Inlines)
            {
                if (seen.Add(inline)) result.Add(inline);
            }
        }
        return result;
    }

    private static TargetNodeInfo Describe(DependencyObject node)
        => new(
            node.GetType().Name,
            WpfNodeText.Name(node),
            AutomationProperties.GetAutomationId(node),
            WpfNodeText.Extract(node),
            []);

    private static void RejectStyleClass(TargetDto target)
    {
        if (target.StyleClass is not null)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                "WPF does not support 'target.styleClass' (capability is false).");
        }
        if (target.Within is { } within) RejectStyleClass(within);
    }
}
