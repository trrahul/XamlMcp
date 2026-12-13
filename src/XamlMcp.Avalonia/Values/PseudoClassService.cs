using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Values;

/// <summary>Discovers or toggles pseudo-classes on one node.</summary>
public sealed class PseudoClassService(NodeRegistry nodes)
{
    /// <summary>Reads declared and active pseudo-classes without changing the node. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">Stale reference or a non-StyledElement node.</exception>
    public PseudoClassesResult GetPseudoClasses(NodeRef reference)
    {
        var element = ResolveElement(reference);
        var classes = new Dictionary<string, PseudoClassDto>(StringComparer.Ordinal);
        var truncated = false;

        // PseudoClassesAttribute is public on both supported Avalonia lines. Walking declarations
        // explicitly includes inherited names even when a derived control supplies its own attributes.
        for (var type = element.GetType(); type is not null; type = type.BaseType)
        {
            foreach (var attribute in type.GetCustomAttributes<PseudoClassesAttribute>(inherit: false))
            {
                if (attribute.PseudoClasses is not { } names) continue;
                foreach (var name in names) Add(name, isActive: false, isDeclared: true);
            }
        }

        foreach (var name in element.Classes) Add(name, isActive: true, isDeclared: false);

        return new PseudoClassesResult(
            classes.Values.OrderBy(item => item.Name, StringComparer.Ordinal).ToArray(), truncated);

        void Add(string? name, bool isActive, bool isDeclared)
        {
            // Ordinary style classes are not pseudo-classes. Do not invent names from malformed metadata.
            if (string.IsNullOrEmpty(name) || name[0] != ':' || name.Length == 1) return;
            if (name.Length > PseudoClassRules.MaxNameLength)
            {
                truncated = true;
                return;
            }

            if (classes.TryGetValue(name, out var existing))
            {
                classes[name] = existing with
                {
                    IsActive = existing.IsActive || isActive,
                    IsDeclared = existing.IsDeclared || isDeclared,
                };
            }
            else if (classes.Count < PseudoClassRules.MaxClasses)
            {
                classes.Add(name, new PseudoClassDto(name, isActive, isDeclared));
            }
            else
            {
                truncated = true;
            }
        }
    }

    /// <summary>Executes one pseudoClass toggle. UI thread only; not sticky against later input.</summary>
    /// <exception cref="InspectorRpcException">Stale Ref, non-StyledElement node, or empty Name.</exception>
    public PseudoClassResult Set(PseudoClassRequest request)
    {
        var element = ResolveElement(request.Ref);

        if (string.IsNullOrEmpty(request.Name))
        {
            throw new InspectorRpcException(InspectorErrorCode.InvalidQuery, "pseudo-class name must not be empty");
        }

        var name = request.Name[0] == ':' ? request.Name : $":{request.Name}";

        // Not PseudoClassesExtensions.Set: its holder class is "PseudolassesExtensions" (typo) on 11.x
        // but "PseudoClassesExtensions" on 12.x, so a compile-time-bound call would throw on the other line.
        var pseudoClasses = (IPseudoClasses)element.Classes;
        if (request.On)
        {
            pseudoClasses.Add(name);
        }
        else
        {
            pseudoClasses.Remove(name);
        }

        return new PseudoClassResult(element.Classes.ToList());
    }

    private StyledElement ResolveElement(NodeRef reference)
    {
        var node = nodes.Resolve(reference);
        return node as StyledElement
            ?? throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"node {node.GetType().Name} is not a StyledElement");
    }
}
