using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using XamlMcp.Agent.Hosting;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Observation;

/// <summary>Reads one coherent Avalonia target state on the UI thread.</summary>
public sealed class WaitForService
{
    private readonly NodeRegistry _nodes;
    private readonly PropertyService _properties;
    private readonly TargetResolver<AvaloniaObject> _resolver;

    /// <summary>Creates a wait probe over the live Avalonia visual tree.</summary>
    public WaitForService(NodeRegistry nodes, IRootsProvider roots, PropertyService properties)
    {
        _nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
        ArgumentNullException.ThrowIfNull(roots);
        _properties = properties ?? throw new ArgumentNullException(nameof(properties));
        _resolver = new TargetResolver<AvaloniaObject>(
            nodes,
            roots.GetRoots,
            Children,
            Describe);
    }

    /// <summary>Probes the requested target and condition state. UI thread only.</summary>
    public WaitObservedStateDto Probe(WaitForRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var match = ResolveTarget(request.Target);
        var node = match.Node;
        var propertyValue = node is not null && request.Property is { } predicate
            ? ReadProperty(match.Reference!.Value, predicate)
            : null;

        return new WaitObservedStateDto(
            Exists: node is not null,
            Reference: match.Reference,
            Visible: node is Visual visual ? visual.IsVisible : null,
            Enabled: node is InputElement input ? input.IsEnabled : null,
            Focused: node is InputElement focus ? focus.IsFocused : null,
            PropertyValue: propertyValue,
            TotalMatches: match.TotalMatches,
            Candidates: match.Candidates);
    }

    private TargetProbeResult<AvaloniaObject> ResolveTarget(TargetDto target)
    {
        if (target.SnapshotId is null && target.NodeId is null)
        {
            return _resolver.ProbeLocator(target);
        }

        var reference = _resolver.Resolve(target);
        return new TargetProbeResult<AvaloniaObject>(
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
                $"Avalonia property '{predicate.Name}' is unavailable on the target.");
        }
        if (matches.Length > 1)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"property '{predicate.Name}' is ambiguous - specify owner");
        }
        return matches[0].Value;
    }

    private static IReadOnlyList<AvaloniaObject> Children(AvaloniaObject node)
        => node is Visual visual
            ? visual.GetVisualChildren().Cast<AvaloniaObject>().ToArray()
            : [];

    private static TargetNodeInfo Describe(AvaloniaObject node)
        => new(
            node.GetType().Name,
            (node as StyledElement)?.Name,
            node is StyledElement automationElement
                ? AutomationProperties.GetAutomationId(automationElement)
                : null,
            NodeText.Extract(node),
            node is StyledElement styled
                ? styled.Classes.Where(value => !value.StartsWith(':')).ToArray()
                : []);
}
