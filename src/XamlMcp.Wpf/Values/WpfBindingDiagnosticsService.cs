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
        var bindings = WpfPropertyCatalog.Collect(node)
            .Select(entry => (entry, expression: BindingOperations.GetBindingExpressionBase(node, entry.Property)))
            .Where(item => item.expression is not null)
            .Select(item => Project(node, item.entry, item.expression!))
            .ToArray();

        var gaps = bindings
            .SelectMany(binding => binding.Gaps)
            .Distinct()
            .ToArray();
        return new BindingsResult(
            bindings,
            DescribeDataContext(node),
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
        _ => status.ToString().ToLowerInvariant(),
    };

    private static BindingDiagnosticDto Project(
        DependencyObject node,
        WpfPropertyEntry entry,
        BindingExpressionBase expression)
        => expression switch
        {
            BindingExpression simple => ProjectSimple(node, entry, simple),
            MultiBindingExpression multi => ProjectComposite(node, entry, multi, "MultiBinding"),
            PriorityBindingExpression priority => ProjectComposite(node, entry, priority, "PriorityBinding"),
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
        var status = errors.Count == 0 ? StatusText(expression.Status) : errors[0].Category;
        return new BindingDiagnosticDto(
            "Binding",
            entry.Property.Name,
            binding.Path?.Path,
            SafeText(binding),
            source is null ? null : WpfValueCodec.Encode(source),
            source?.GetType().FullName,
            binding.Mode.ToString(),
            binding.Converter?.GetType().FullName,
            CurrentValue(node, entry.Property),
            status,
            errors,
            Array.Empty<DiagnosticGapDto>(),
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
                .Select((child, index) => ProjectChild(entry.Property.Name, child.ParentBinding, child, index))
                .ToArray(),
            PriorityBindingExpression priority => priority.BindingExpressions
                .OfType<BindingExpression>()
                .Select((child, index) => ProjectChild(entry.Property.Name, child.ParentBinding, child, index))
                .ToArray(),
            _ => Array.Empty<BindingDiagnosticDto>(),
        };
        var errors = ValidationErrors(expression);
        return new BindingDiagnosticDto(
            kind,
            entry.Property.Name,
            null,
            expression.ToString(),
            null,
            null,
            null,
            null,
            CurrentValue(node, entry.Property),
            errors.Count == 0 ? StatusText(expression.Status) : "validation-error",
            errors,
            Array.Empty<DiagnosticGapDto>(),
            children);
    }

    private static BindingDiagnosticDto ProjectChild(
        string targetProperty,
        Binding binding,
        BindingExpression expression,
        int index)
    {
        var source = NormalizeSource(expression.ResolvedSource) ?? NormalizeSource(expression.DataItem);
        var errors = ErrorsFor(expression, binding, source);
        return new BindingDiagnosticDto(
            $"Binding[{index}]",
            targetProperty,
            binding.Path?.Path,
            SafeText(binding),
            source is null ? null : WpfValueCodec.Encode(source),
            source?.GetType().FullName,
            binding.Mode.ToString(),
            binding.Converter?.GetType().FullName,
            WpfValueCodec.Encode(expression.Target?.GetValue(expression.TargetProperty)),
            errors.Count == 0 ? StatusText(expression.Status) : errors[0].Category,
            errors,
            Array.Empty<DiagnosticGapDto>(),
            Array.Empty<BindingDiagnosticDto>());
    }

    private static BindingDiagnosticDto ProjectUnknown(
        DependencyObject node,
        WpfPropertyEntry entry,
        BindingExpressionBase expression)
        => new(
            expression.GetType().Name,
            entry.Property.Name,
            null,
            expression.ToString(),
            null,
            null,
            null,
            null,
            CurrentValue(node, entry.Property),
            StatusText(expression.Status),
            ValidationErrors(expression),
            new[] { new DiagnosticGapDto("bindings.declaration", "WPF did not expose this binding declaration type.") },
            Array.Empty<BindingDiagnosticDto>());

    private static IReadOnlyList<BindingErrorDto> ErrorsFor(
        BindingExpression expression,
        Binding binding,
        object? source)
    {
        var validation = ValidationErrors(expression);
        if (source is null && expression.Status is not BindingStatus.Active and not BindingStatus.Inactive)
        {
            return new[] { new BindingErrorDto(
                "missing-source",
                "No binding source is available; set DataContext, Source, RelativeSource, or ElementName.") };
        }
        if (expression.Status == BindingStatus.PathError
            || expression.Status == BindingStatus.UpdateTargetError && binding.Converter is null)
        {
            return new[] { new BindingErrorDto(
                "path-error",
                $"Binding path '{binding.Path?.Path ?? "?"}' could not be resolved on '{source?.GetType().FullName ?? "the source"}'.") };
        }
        if (binding.Converter is not null
            && expression.Status == BindingStatus.UpdateTargetError)
        {
            return new[] { new BindingErrorDto(
                "converter-error",
                $"Converter '{binding.Converter.GetType().FullName}' failed while updating '{expression.TargetProperty.Name}'.") };
        }
        if (validation.Count > 0)
        {
            return validation;
        }
        if (expression.Status is not BindingStatus.Active and not BindingStatus.Inactive and not BindingStatus.Unattached)
        {
            return new[] { new BindingErrorDto(
                StatusText(expression.Status),
                $"WPF reported binding status '{expression.Status}' for '{expression.TargetProperty.Name}'.") };
        }
        return Array.Empty<BindingErrorDto>();
    }

    private static IReadOnlyList<BindingErrorDto> ValidationErrors(BindingExpressionBase expression)
        => expression.ValidationErrors is { Count: > 0 } errors
            ? errors.Select(error => new BindingErrorDto(
                "validation-error",
                ProtocolValueRules.SafeText(error.ErrorContent))).ToArray()
            : Array.Empty<BindingErrorDto>();

    private DataContextDiagnosticDto DescribeDataContext(DependencyObject node)
    {
        if (node is not FrameworkElement and not FrameworkContentElement)
        {
            return new DataContextDiagnosticDto("unsupported", null, null);
        }
        var value = node.GetValue(FrameworkElement.DataContextProperty);
        var source = DependencyPropertyHelper.GetValueSource(node, FrameworkElement.DataContextProperty);
        var inherited = source.BaseValueSource == BaseValueSource.Inherited;
        var origin = inherited ? "inherited" : source.BaseValueSource switch
        {
            BaseValueSource.Local => "local",
            BaseValueSource.Default => "unset",
            _ => source.BaseValueSource.ToString().ToLowerInvariant(),
        };
        return new DataContextDiagnosticDto(
            origin,
            value?.GetType().FullName,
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
            new TemplateIdentityDto(kind, type.FullName ?? type.Name, type.Name)));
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

    private static string SafeText(object value) => ProtocolValueRules.SafeText(value);
}
