namespace XamlMcp.Protocol;

/// <summary>Combined binding, data-context, and template diagnostics for one node.</summary>
public sealed record BindingsResult(
    IReadOnlyList<BindingDiagnosticDto> Bindings,
    DataContextDiagnosticDto DataContext,
    TemplateDiagnosticDto Template,
    bool Degraded,
    IReadOnlyList<DiagnosticGapDto> Gaps);

/// <summary>One active binding expression or one child of a composite expression.</summary>
public sealed record BindingDiagnosticDto(
    string Kind,
    string TargetProperty,
    string? Path,
    string? FrameworkDescription,
    ValueDto? Source,
    string? SourceType,
    string? Mode,
    string? ConverterType,
    ValueDto CurrentValue,
    string Status,
    IReadOnlyList<BindingErrorDto> Errors,
    IReadOnlyList<DiagnosticGapDto> Gaps,
    IReadOnlyList<BindingDiagnosticDto> Children);

/// <summary>Stable binding failure classification with an actionable explanation.</summary>
public sealed record BindingErrorDto(string Category, string Message);

/// <summary>Effective data-context type and the node that supplied it.</summary>
public sealed record DataContextDiagnosticDto(string Origin, string? Type, NodeRef? InheritedFrom);

/// <summary>Templated parent and every active named template slot.</summary>
public sealed record TemplateDiagnosticDto(
    NodeRef? TemplatedParent,
    IReadOnlyList<TemplateSlotDto> Slots);

/// <summary>A stable slot name paired with its framework template identity.</summary>
public sealed record TemplateSlotDto(string Slot, TemplateIdentityDto Template);

/// <summary>Framework template kind, runtime type, and bounded description.</summary>
public sealed record TemplateIdentityDto(string Kind, string Type, string? Summary);

/// <summary>A requested diagnostic field that the framework cannot determine.</summary>
public sealed record DiagnosticGapDto(string Field, string Reason);
