using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using XamlMcp.Protocol;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf.Values;

/// <summary>Builds binding, data-context, and template diagnostics from WPF's public APIs.</summary>
public sealed class WpfBindingDiagnosticsService(WpfNodeRegistry nodes)
{
    /// <summary>Returns all binding-related diagnostics for one dependency object.</summary>
    public BindingsResult GetBindings(NodeRef nodeRef)
    {
        var node = nodes.Resolve(nodeRef);
        var projected = WpfPropertyCatalog.Collect(node)
            .Select(entry => (entry, expression: BindingOperations.GetBindingExpressionBase(node, entry.Property)))
            .Where(item => item.expression is not null)
            .Select(item => Project(node, item.entry, item.expression!))
            .Take(BindingDiagnosticRules.MaxBindings + 1)
            .ToArray();
        var bindings = projected.Take(BindingDiagnosticRules.MaxBindings).ToArray();
        var dataContext = DescribeDataContext(node);

        var gaps = bindings
            .SelectMany(AllGaps)
            .Concat(projected.Length > BindingDiagnosticRules.MaxBindings
                ? new[] { new DiagnosticGapDto("bindings", "Binding rows were truncated at the response limit.") }
                : [])
            .Concat(dataContext.Origin == "unknown"
                ? new[] { new DiagnosticGapDto("dataContext", "WPF cannot express this DataContext origin in the stable protocol vocabulary.") }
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

    /// <summary>Maps WPF's status enum to the stable protocol vocabulary.</summary>
    public static string StatusText(BindingStatus status) => status switch
    {
        BindingStatus.Active => "active",
        BindingStatus.Inactive or BindingStatus.Unattached => "inactive",
        BindingStatus.PathError => "path-error",
        BindingStatus.UpdateTargetError => "update-target-error",
        BindingStatus.UpdateSourceError => "update-source-error",
        BindingStatus.AsyncRequestPending => "pending",
        BindingStatus.Detached => "detached",
        _ => "unknown",
    };

    private static BindingDiagnosticDto Project(
        DependencyObject node,
        WpfPropertyEntry entry,
        BindingExpressionBase expression)
        => expression switch
        {
            BindingExpression simple => ProjectSimple(node, entry, simple),
            MultiBindingExpression multi => ProjectComposite(node, entry, multi, "multi-binding"),
            PriorityBindingExpression priority => ProjectComposite(node, entry, priority, "priority-binding"),
            _ => ProjectUnknown(node, entry, expression),
        };

    private static BindingDiagnosticDto ProjectSimple(
        DependencyObject node,
        WpfPropertyEntry entry,
        BindingExpression expression)
    {
        var binding = expression.ParentBinding;
        var source = NormalizeSource(expression.ResolvedSource) ?? NormalizeSource(expression.DataItem);
        var errors = ErrorsFor(expression, binding, source);
        var status = BindingDiagnosticRules.Status(StatusText(expression.Status), errors);
        return new BindingDiagnosticDto(
            "binding",
            entry.Property.Name,
            Bound(binding.Path?.Path),
            SafeBoundText(binding),
            source is null ? null : WpfValueCodec.Encode(source),
            Bound(source?.GetType().FullName),
            Bound(binding.Mode.ToString()),
            Bound(binding.Converter?.GetType().FullName),
            CurrentValue(node, entry.Property),
            status,
            errors,
            ValidationGaps(expression),
            Array.Empty<BindingDiagnosticDto>());
    }

    private static BindingDiagnosticDto ProjectComposite(
        DependencyObject node,
        WpfPropertyEntry entry,
        BindingExpressionBase expression,
        string kind)
    {
        var children = expression switch
        {
            MultiBindingExpression multi => multi.BindingExpressions
                .OfType<BindingExpression>()
                .Select(child => ProjectChild(entry.Property.Name, child.ParentBinding, child))
                .ToArray(),
            PriorityBindingExpression priority => priority.BindingExpressions
                .OfType<BindingExpression>()
                .Select(child => ProjectChild(entry.Property.Name, child.ParentBinding, child))
                .ToArray(),
            _ => Array.Empty<BindingDiagnosticDto>(),
        };
        var errors = ValidationErrors(expression);
        string? mode = null;
        string? converterType = null;
        var gaps = new List<DiagnosticGapDto>
        {
            new("bindings.path", "A composite binding has no single parent path."),
            new("bindings.source", "A composite binding has no single parent source."),
        };
        if (expression is MultiBindingExpression multiExpression)
        {
            mode = Bound(multiExpression.ParentMultiBinding.Mode.ToString());
            converterType = Bound(multiExpression.ParentMultiBinding.Converter?.GetType().FullName);
            if (errors.Count == 0
                && converterType is not null
                && expression.Status == BindingStatus.UpdateTargetError)
            {
                errors = [Error(
                    "converter-error",
                    $"Converter '{converterType}' failed while updating '{entry.Property.Name}'.")];
            }
        }
        else
        {
            gaps.Add(new DiagnosticGapDto("bindings.mode", "A priority binding has no single parent mode."));
            gaps.Add(new DiagnosticGapDto("bindings.converter", "A priority binding has no single parent converter."));
        }
        gaps.AddRange(ValidationGaps(expression));
        return new BindingDiagnosticDto(
            kind,
            entry.Property.Name,
            null,
            SafeBoundText(expression),
            null,
            null,
            mode,
            converterType,
            CurrentValue(node, entry.Property),
            BindingDiagnosticRules.Status(StatusText(expression.Status), errors),
            errors,
            gaps,
            children);
    }

    private static BindingDiagnosticDto ProjectChild(
        string targetProperty,
        Binding binding,
        BindingExpression expression)
    {
        var source = NormalizeSource(expression.ResolvedSource) ?? NormalizeSource(expression.DataItem);
        var errors = ErrorsFor(expression, binding, source);
        return new BindingDiagnosticDto(
            "binding",
            targetProperty,
            Bound(binding.Path?.Path),
            SafeBoundText(binding),
            source is null ? null : WpfValueCodec.Encode(source),
            Bound(source?.GetType().FullName),
            Bound(binding.Mode.ToString()),
            Bound(binding.Converter?.GetType().FullName),
            expression.Target is { } target
                ? CurrentValue(target, expression.TargetProperty)
                : WpfValueCodec.Encode(null),
            BindingDiagnosticRules.Status(StatusText(expression.Status), errors),
            errors,
            ValidationGaps(expression),
            Array.Empty<BindingDiagnosticDto>());
    }

    private static BindingDiagnosticDto ProjectUnknown(
        DependencyObject node,
        WpfPropertyEntry entry,
        BindingExpressionBase expression)
        => new(
            "unknown",
            entry.Property.Name,
            null,
            SafeBoundText(expression),
            null,
            null,
            null,
            null,
            CurrentValue(node, entry.Property),
            BindingDiagnosticRules.Status(StatusText(expression.Status), ValidationErrors(expression)),
            ValidationErrors(expression),
            new[] { new DiagnosticGapDto("bindings.declaration", "WPF did not expose this binding declaration type.") }
                .Concat(ValidationGaps(expression)).ToArray(),
            Array.Empty<BindingDiagnosticDto>());

    private static IReadOnlyList<BindingErrorDto> ErrorsFor(
        BindingExpression expression,
        Binding binding,
        object? source)
    {
        var validation = ValidationErrors(expression);
        if (validation.Count > 0)
        {
            return validation;
        }
        if (source is null && expression.Status is not BindingStatus.Active and not BindingStatus.Inactive)
        {
            return new[] { Error(
                "missing-source",
                "No binding source is available; set DataContext, Source, RelativeSource, or ElementName.") };
        }
        if (expression.Status == BindingStatus.PathError
            || expression.Status == BindingStatus.UpdateTargetError && binding.Converter is null)
        {
            return new[] { Error(
                "path-error",
                $"Binding path '{binding.Path?.Path ?? "?"}' could not be resolved on '{source?.GetType().FullName ?? "the source"}'.") };
        }
        if (binding.Converter is not null
            && expression.Status == BindingStatus.UpdateTargetError)
        {
            return new[] { Error(
                "converter-error",
                $"Converter '{binding.Converter.GetType().FullName}' failed while updating '{expression.TargetProperty.Name}'.") };
        }
        if (expression.Status is not BindingStatus.Active and not BindingStatus.Inactive and not BindingStatus.Unattached)
        {
            return new[] { Error(
                StatusText(expression.Status),
                $"WPF reported binding status '{expression.Status}' for '{expression.TargetProperty.Name}'.") };
        }
        return Array.Empty<BindingErrorDto>();
    }

    private static IReadOnlyList<BindingErrorDto> ValidationErrors(BindingExpressionBase expression)
        => expression.ValidationErrors is { Count: > 0 } errors
            ? errors.Take(BindingDiagnosticRules.MaxErrors).Select(error => new BindingErrorDto(
                "validation-error",
                Bound(ProtocolValueRules.SafeText(error.ErrorContent))!)).ToArray()
            : Array.Empty<BindingErrorDto>();

    private static IReadOnlyList<DiagnosticGapDto> ValidationGaps(BindingExpressionBase expression)
        => expression.ValidationErrors is { Count: > BindingDiagnosticRules.MaxErrors }
            ? [new DiagnosticGapDto("bindings.errors", "Validation errors were truncated at the response limit.")]
            : [];

    private DataContextDiagnosticDto DescribeDataContext(DependencyObject node)
    {
        if (node is not FrameworkElement and not FrameworkContentElement)
        {
            return new DataContextDiagnosticDto("unknown", null, null);
        }
        var value = node.GetValue(FrameworkElement.DataContextProperty);
        var source = DependencyPropertyHelper.GetValueSource(node, FrameworkElement.DataContextProperty);
        var inherited = source.BaseValueSource == BaseValueSource.Inherited;
        var origin = inherited ? "inherited" : source.BaseValueSource switch
        {
            BaseValueSource.Local => "local",
            BaseValueSource.Default => "default",
            _ => "unknown",
        };
        return new DataContextDiagnosticDto(
            origin,
            Bound(value?.GetType().FullName),
            inherited ? FindDataContextSupplier(node, value) : null);
    }

    private NodeRef? FindDataContextSupplier(DependencyObject node, object? value)
    {
        for (var parent = ParentOf(node); parent is not null; parent = ParentOf(parent))
        {
            var source = DependencyPropertyHelper.GetValueSource(parent, FrameworkElement.DataContextProperty);
            if (source.BaseValueSource is not BaseValueSource.Inherited and not BaseValueSource.Default
                && ReferenceEquals(parent.GetValue(FrameworkElement.DataContextProperty), value))
            {
                return new NodeRef(nodes.CurrentSnapshotId, nodes.Record(parent));
            }
        }
        return null;
    }

    private TemplateDiagnosticDto DescribeTemplates(DependencyObject node)
    {
        var slots = new List<TemplateSlotDto>();
        if (node is Control control) AddTemplate(slots, "control", "control-template", control.Template);
        if (node is ContentControl content) AddTemplate(slots, "content", "data-template", content.ContentTemplate);
        if (node is ContentPresenter presenter) AddTemplate(slots, "content", "data-template", presenter.ContentTemplate);
        if (node is ItemsControl items) AddTemplate(slots, "item", "data-template", items.ItemTemplate);
        if (node is HeaderedContentControl headeredContent) AddTemplate(slots, "header", "data-template", headeredContent.HeaderTemplate);
        if (node is HeaderedItemsControl headeredItems) AddTemplate(slots, "header", "data-template", headeredItems.HeaderTemplate);

        var parent = node switch
        {
            FrameworkElement element => element.TemplatedParent,
            FrameworkContentElement contentElement => contentElement.TemplatedParent,
            _ => null,
        };
        NodeRef? parentRef = parent is null
            ? null
            : new NodeRef(nodes.CurrentSnapshotId, nodes.Record(parent));
        return new TemplateDiagnosticDto(parentRef, slots);
    }

    private static void AddTemplate(
        ICollection<TemplateSlotDto> slots,
        string slot,
        string kind,
        FrameworkTemplate? template)
    {
        if (template is null) return;
        var type = template.GetType();
        slots.Add(new TemplateSlotDto(
            slot,
            new TemplateIdentityDto(kind, Bound(type.FullName ?? type.Name)!, Bound(type.Name))));
    }

    private static DependencyObject? ParentOf(DependencyObject node)
    {
        var logical = LogicalTreeHelper.GetParent(node);
        if (logical is not null) return logical;
        return node is Visual or System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(node)
            : null;
    }

    private static object? NormalizeSource(object? source)
        => ReferenceEquals(source, BindingOperations.DisconnectedSource) ? null : source;

    private static ValueDto CurrentValue(DependencyObject node, DependencyProperty property)
    {
        try
        {
            return WpfValueCodec.Encode(node.GetValue(property));
        }
        catch (Exception ex)
        {
            return WpfValueCodec.Encode($"<{ex.GetType().Name} in getter>");
        }
    }

    private static IEnumerable<DiagnosticGapDto> AllGaps(BindingDiagnosticDto binding)
        => binding.Gaps.Concat(binding.Children.SelectMany(AllGaps));

    private static BindingErrorDto Error(string category, string message)
        => new(category, Bound(message)!);

    private static string? Bound(string? value) => BindingDiagnosticRules.BoundText(value);

    private static string SafeBoundText(object value)
        => Bound(ProtocolValueRules.SafeText(value))!;
}
