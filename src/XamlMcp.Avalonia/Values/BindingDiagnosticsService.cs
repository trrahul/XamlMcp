using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Diagnostics;
using Avalonia.LogicalTree;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Values;

/// <summary>Builds combined binding, data-context, and template diagnostics for Avalonia nodes.</summary>
public sealed class BindingDiagnosticsService(
    NodeRegistry nodes,
    CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>> bindingInfo)
{
    private static readonly DiagnosticGapDto s_modeGap = new(
        "bindings.mode",
        "The loaded Avalonia runtime did not expose a recognized effective mode for this binding expression.");

    /// <summary>Returns all inspectable binding-related facts for one node.</summary>
    public BindingsResult GetBindings(NodeRef nodeRef)
    {
        var node = nodes.Resolve(nodeRef);
        var read = bindingInfo.Require();
        var bindings = new List<BindingDiagnosticDto>();
        var bindingsTruncated = false;
        var projection = new ProjectionContext(read);

        foreach (var property in AvaloniaPropertyCollection.CollectAll(node))
        {
            var expression = BindingOperations.GetBindingExpressionBase(node, property);
            if (expression is null)
            {
                continue;
            }

            if (projection.Remaining == 0)
            {
                bindingsTruncated = true;
                break;
            }
            bindings.Add(Project(expression, property.Name, projection, depth: 1));
        }

        var dataContext = DescribeDataContext(node);
        var gaps = bindings
            .SelectMany(AllGaps)
            .Concat(bindingsTruncated
                ? new[] { new DiagnosticGapDto("bindings", "Binding rows were truncated at the response limit.") }
                : [])
            .Concat(dataContext.Origin == "unknown"
                ? new[] { new DiagnosticGapDto("dataContext", "Avalonia cannot express this DataContext origin in the stable protocol vocabulary.") }
                : [])
            .Distinct()
            .ToArray();
        return new BindingsResult(
            bindings,
            dataContext,
            DescribeTemplates(node),
            Degraded: gaps.Length > 0,
            Gaps: gaps);
    }

    private static BindingDiagnosticDto Project(
        BindingExpressionBase? expression,
        string targetProperty,
        ProjectionContext context,
        int depth,
        int? childIndex = null)
    {
        context.Remaining--;
        if (expression is null)
        {
            return UnavailableChild(targetProperty,
                $"Child binding at index {childIndex} is not instantiated.", "inactive");
        }
        if (!context.Ancestors.Add(expression))
        {
            return UnavailableChild(targetProperty,
                $"Child binding at index {childIndex} contains a cyclic expression reference.", "unknown");
        }

        try
        {
            AvaloniaBindingInfo info;
            try
            {
                info = context.Read(expression);
            }
            catch
            {
                return UnavailableChild(targetProperty,
                    childIndex is { } index
                        ? $"The runtime diagnostics for child binding at index {index} could not be read."
                        : "The runtime diagnostics for this binding expression could not be read.",
                    "unknown", childIndex is null ? "bindings" : "bindings.children");
            }
            return ProjectInfo(info, targetProperty, context, depth);
        }
        finally
        {
            context.Ancestors.Remove(expression);
        }
    }

    private static BindingDiagnosticDto ProjectInfo(
        AvaloniaBindingInfo info,
        string targetProperty,
        ProjectionContext context,
        int depth)
    {
        var kind = NormalizeKind(info.Kind);
        var composite = kind is "multi-binding" or "priority-binding";
        var errors = Classify(info, composite, targetProperty).ToArray();
        var status = BindingDiagnosticRules.Status(info.IsRunning ? "active" : "inactive", errors);
        var gaps = new List<DiagnosticGapDto>();
        if (info.Mode is null)
        {
            gaps.Add(s_modeGap);
        }
        if (errors.Length > 0 && info.RetainedException is { } exception)
        {
            var details = context.Exceptions.Project(exception);
            errors[0] = errors[0] with { Exception = details };
            if (details is null || details.Truncated)
            {
                gaps.Add(new DiagnosticGapDto(
                    "bindings.errors.raw",
                    details is null
                        ? "Exception details were omitted because the response budget was exhausted."
                        : "Exception details were bounded or contained unreadable fields; see the exception's truncated flag."));
            }
        }
        else if (errors.Length > 0 && !info.UnavailableFields.Contains("bindings.errors.raw"))
        {
            gaps.Add(new DiagnosticGapDto(
                "bindings.errors.raw",
                "Avalonia did not retain an exception for this binding error state."));
        }
        gaps.AddRange(info.UnavailableFields
            .Where(field => !composite || field is not ("bindings.path" or "bindings.source" or "bindings.sourceType"))
            .Select(field => new DiagnosticGapDto(
                field,
                $"Avalonia did not expose '{field}' for this runtime binding expression.")));
        var children = composite
            ? ProjectChildren(info.ChildExpressions, targetProperty, context, depth, gaps)
            : Array.Empty<BindingDiagnosticDto>();

        return new BindingDiagnosticDto(
            kind,
            Bound(targetProperty) ?? "?",
            composite ? null : Bound(info.Path),
            Bound(info.FrameworkDescription),
            !composite && info.LeafSourceState == "present" ? EncodeValue(info.Source, depth) : null,
            composite ? null : Bound(info.SourceType),
            Mode: Bound(info.Mode),
            Bound(info.ConverterType),
            EncodeValue(info.CurrentValue, depth),
            status,
            errors,
            gaps,
            children);
    }

    private static ValueDto EncodeValue(object? value, int depth)
    {
        // Sampling a child sequence can consume application data or block the UI thread.
        if (depth > 1 && value is System.Collections.IEnumerable and not string and not Array)
        {
            var type = value.GetType();
            if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(List<>))
            {
                return ProtocolValueRules.Bounded(ValueKind.Collection, null, type.Name, type.Name);
            }
        }
        return ValueCodec.Encode(value);
    }

    private static IReadOnlyList<BindingDiagnosticDto> ProjectChildren(
        IReadOnlyList<BindingExpressionBase?>? expressions,
        string targetProperty,
        ProjectionContext context,
        int depth,
        List<DiagnosticGapDto> gaps)
    {
        if (expressions is null)
        {
            if (!gaps.Any(gap => gap.Field == "bindings.children"))
            {
                gaps.Add(new DiagnosticGapDto("bindings.children",
                    "The loaded Avalonia runtime did not expose the composite child expressions."));
            }
            return Array.Empty<BindingDiagnosticDto>();
        }
        if (expressions.Count == 0)
        {
            return Array.Empty<BindingDiagnosticDto>();
        }
        if (depth >= BindingDiagnosticRules.MaxBindingDepth)
        {
            gaps.Add(new DiagnosticGapDto("bindings.children",
                "Child bindings were truncated at the binding depth limit."));
            return Array.Empty<BindingDiagnosticDto>();
        }

        // Capture only the child references we can inspect. The native array belongs to the
        // running binding; value formatting later in projection can invoke application code.
        var count = expressions.Count;
        var snapshot = new BindingExpressionBase?[Math.Min(count, context.Remaining)];
        for (var index = 0; index < snapshot.Length; index++)
        {
            snapshot[index] = expressions[index];
        }

        var children = new List<BindingDiagnosticDto>(snapshot.Length);
        for (var index = 0; index < snapshot.Length && context.Remaining > 0; index++)
        {
            children.Add(Project(snapshot[index], targetProperty, context, depth + 1, index));
        }
        if (children.Count < count)
        {
            gaps.Add(new DiagnosticGapDto("bindings.children",
                "Child bindings were truncated at the shared binding response limit."));
        }
        return children;
    }

    private static BindingDiagnosticDto UnavailableChild(
        string targetProperty,
        string reason,
        string status,
        string field = "bindings.children")
        => new("unknown", Bound(targetProperty) ?? "?", null, null, null, null, null, null,
            ValueCodec.Encode(AvaloniaProperty.UnsetValue), status, [],
            [new DiagnosticGapDto(field, reason)], []);

    private sealed class ProjectionContext(Func<BindingExpressionBase, AvaloniaBindingInfo> read)
    {
        public Func<BindingExpressionBase, AvaloniaBindingInfo> Read { get; } = read;
        public BindingExceptionProjector Exceptions { get; } = new();
        public HashSet<BindingExpressionBase> Ancestors { get; } = new(ReferenceEqualityComparer.Instance);
        public int Remaining { get; set; } = BindingDiagnosticRules.MaxBindings;
    }

    private static IReadOnlyList<BindingErrorDto> Classify(
        AvaloniaBindingInfo info, bool composite, string targetProperty)
    {
        if (info.ErrorType is "None" && !info.CurrentValueIsUnset)
        {
            return Array.Empty<BindingErrorDto>();
        }

        if (info.LeafSourceState == "null")
        {
            return new[] { Error(
                "missing-source",
                "No binding source is available; set DataContext or Binding.Source.") };
        }

        if (info.LeafSourceState == "present" && info.LeafValueIsUnset)
        {
            return new[] { Error(
                "path-error",
                $"Binding path '{info.Path ?? "?"}' could not be resolved on '{info.SourceType ?? "the source"}'.") };
        }

        // A composite converter may receive an unresolved child or intentionally return
        // UnsetValue. Its presence alone does not establish an aggregate converter failure.
        if (info.ConverterType is not null && info.CurrentValueIsUnset
            && (!composite || info.ErrorType != "None"))
        {
            return new[] { Error(
                "converter-error",
                $"Converter '{info.ConverterType}' failed while producing '{targetProperty}'.") };
        }

        if (info.ErrorType == "DataValidationError")
        {
            return new[] { Error(
                "validation-error",
                $"Binding validation failed for '{targetProperty}'.") };
        }

        return info.ErrorType == "None"
            ? Array.Empty<BindingErrorDto>()
            : new[] { Error(
                "binding-error",
                $"Avalonia reported binding error state '{info.ErrorType}' for '{targetProperty}'.") };
    }

    private DataContextDiagnosticDto DescribeDataContext(AvaloniaObject node)
    {
        if (node is not StyledElement element)
        {
            return new DataContextDiagnosticDto("unknown", null, null);
        }

        var value = element.DataContext;
        var priority = PriorityOf(element, StyledElement.DataContextProperty);
        var origin = priority switch
        {
            BindingPriority.LocalValue => "local",
            BindingPriority.Inherited => "inherited",
            BindingPriority.Unset => "unset",
            _ => "unknown",
        };
        var inheritedFrom = priority == BindingPriority.Inherited
            ? FindDataContextSupplier(element, value)
            : null;
        return new DataContextDiagnosticDto(origin, Bound(value?.GetType().FullName), inheritedFrom);
    }

    private NodeRef? FindDataContextSupplier(StyledElement element, object? value)
    {
        for (var parent = (element as ILogical).LogicalParent as StyledElement;
             parent is not null;
             parent = (parent as ILogical).LogicalParent as StyledElement)
        {
            var priority = PriorityOf(parent, StyledElement.DataContextProperty);
            if (priority is not BindingPriority.Inherited and not BindingPriority.Unset
                && ReferenceEquals(parent.DataContext, value))
            {
                return new NodeRef(nodes.CurrentSnapshotId, nodes.Record(parent));
            }
        }

        return null;
    }

    private TemplateDiagnosticDto DescribeTemplates(AvaloniaObject node)
    {
        var slots = new List<TemplateSlotDto>();
        if (node is TemplatedControl templated)
        {
            AddTemplate(slots, "control", "control-template", templated.Template);
        }
        if (node is ContentControl content)
        {
            AddTemplate(slots, "content", "data-template", content.ContentTemplate);
        }
        if (node is ContentPresenter presenter)
        {
            AddTemplate(slots, "content", "data-template", presenter.ContentTemplate);
        }
        if (node is ItemsControl items)
        {
            AddTemplate(slots, "item", "data-template", items.ItemTemplate);
        }
        if (node is HeaderedContentControl headeredContent)
        {
            AddTemplate(slots, "header", "data-template", headeredContent.HeaderTemplate);
        }
        if (node is HeaderedItemsControl headeredItems)
        {
            AddTemplate(slots, "header", "data-template", headeredItems.HeaderTemplate);
        }

        NodeRef? templatedParent = node is StyledElement { TemplatedParent: { } parent }
            ? new NodeRef(nodes.CurrentSnapshotId, nodes.Record(parent))
            : null;
        return new TemplateDiagnosticDto(templatedParent, slots);
    }

    private static void AddTemplate(
        ICollection<TemplateSlotDto> slots,
        string slot,
        string kind,
        object? template)
    {
        if (template is null)
        {
            return;
        }

        var type = template.GetType();
        slots.Add(new TemplateSlotDto(
            slot,
            new TemplateIdentityDto(kind, Bound(type.FullName ?? type.Name)!, Bound(type.Name))));
    }

    private static BindingPriority PriorityOf(AvaloniaObject node, AvaloniaProperty property)
    {
        try
        {
            return node.GetDiagnostic(property).Priority;
        }
        catch
        {
            return BindingPriority.Unset;
        }
    }

    private static IEnumerable<DiagnosticGapDto> AllGaps(BindingDiagnosticDto binding)
        => binding.Gaps.Concat(binding.Children.SelectMany(AllGaps));

    private static BindingErrorDto Error(string category, string message)
        => new(category, Bound(message)!);

    private static string NormalizeKind(string kind)
    {
        if (kind is "binding" or "multi-binding" or "priority-binding" or "template-binding" or "unknown")
        {
            return kind;
        }
        if (kind.Contains("MultiBinding", StringComparison.Ordinal)) return "multi-binding";
        if (kind.Contains("PriorityBinding", StringComparison.Ordinal)) return "priority-binding";
        if (kind.Contains("TemplateBinding", StringComparison.Ordinal)) return "template-binding";
        if (kind.Contains("Binding", StringComparison.Ordinal)) return "binding";
        return "unknown";
    }

    private static string? Bound(string? value) => BindingDiagnosticRules.BoundText(value);
}
