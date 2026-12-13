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
        var exceptionProjector = new BindingExceptionProjector();

        foreach (var property in AvaloniaPropertyCollection.CollectAll(node))
        {
            var expression = BindingOperations.GetBindingExpressionBase(node, property);
            if (expression is null)
            {
                continue;
            }

            if (bindings.Count == BindingDiagnosticRules.MaxBindings)
            {
                bindingsTruncated = true;
                break;
            }
            bindings.Add(Project(read(expression), exceptionProjector));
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

    private static BindingDiagnosticDto Project(AvaloniaBindingInfo info, BindingExceptionProjector exceptionProjector)
    {
        var kind = NormalizeKind(info.Kind);
        var errors = Classify(info).ToArray();
        var status = BindingDiagnosticRules.Status(info.IsRunning ? "active" : "inactive", errors);
        var gaps = new List<DiagnosticGapDto>();
        if (info.Mode is null)
        {
            gaps.Add(s_modeGap);
        }
        if (errors.Length > 0 && info.RetainedException is { } exception)
        {
            var details = exceptionProjector.Project(exception);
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
        gaps.AddRange(info.UnavailableFields.Select(field => new DiagnosticGapDto(
            field,
            $"Avalonia did not expose '{field}' for this runtime binding expression.")));
        if (kind is "multi-binding" or "priority-binding")
        {
            gaps.Add(new DiagnosticGapDto(
                "bindings.path",
                "A composite binding has no single parent path."));
            gaps.Add(new DiagnosticGapDto(
                "bindings.source",
                "A composite binding has no single parent source."));
            gaps.Add(new DiagnosticGapDto(
                "bindings.children",
                "Avalonia does not expose composite child expressions through its public diagnostics API."));
        }

        return new BindingDiagnosticDto(
            kind,
            Bound(info.TargetProperty) ?? "?",
            kind is "multi-binding" or "priority-binding" ? null : Bound(info.Path),
            Bound(info.FrameworkDescription),
            info.LeafSourceState == "present" ? ValueCodec.Encode(info.Source) : null,
            Bound(info.SourceType),
            Mode: Bound(info.Mode),
            Bound(info.ConverterType),
            ValueCodec.Encode(info.CurrentValue),
            status,
            errors,
            gaps,
            Array.Empty<BindingDiagnosticDto>());
    }

    private static IReadOnlyList<BindingErrorDto> Classify(AvaloniaBindingInfo info)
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

        if (info.ConverterType is not null && info.CurrentValueIsUnset)
        {
            return new[] { Error(
                "converter-error",
                $"Converter '{info.ConverterType}' failed while producing '{info.TargetProperty}'.") };
        }

        if (info.ErrorType == "DataValidationError")
        {
            return new[] { Error(
                "validation-error",
                $"Binding validation failed for '{info.TargetProperty}'.") };
        }

        return info.ErrorType == "None"
            ? Array.Empty<BindingErrorDto>()
            : new[] { Error(
                "binding-error",
                $"Avalonia reported binding error state '{info.ErrorType}' for '{info.TargetProperty}'.") };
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
