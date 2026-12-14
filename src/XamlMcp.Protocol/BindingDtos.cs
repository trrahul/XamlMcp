namespace XamlMcp.Protocol;

/// <summary>Combined binding, data-context, and template diagnostics for one node.</summary>
public sealed record BindingsResult(
    IReadOnlyList<BindingDiagnosticDto> Bindings,
    DataContextDiagnosticDto DataContext,
    TemplateDiagnosticDto Template,
    bool Degraded,
    IReadOnlyList<DiagnosticGapDto> Gaps);

/// <summary>
/// One binding expression or one child of a composite expression. Child rows keep the enclosing
/// target property as context; their values and diagnostics describe the child expression itself.
/// </summary>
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
public sealed record BindingErrorDto(string Category, string Message)
{
    /// <summary>Bounded details of the exception retained by the binding, when available.</summary>
    public BindingExceptionDto? Exception { get; init; }
}

/// <summary>
/// Serializable exception evidence. Truncated is true when text, descendants, or unreadable
/// fields were omitted; it includes omissions in Data and any descendant.
/// </summary>
public sealed record BindingExceptionDto(
    string Type,
    string? Message,
    string? StackTrace,
    IReadOnlyList<BindingExceptionDto> InnerExceptions,
    bool Truncated)
{
    /// <summary>Shallow, bounded exception data, or null when an older agent did not inspect it.</summary>
    public BindingExceptionDataDto? Data { get; init; }
}

/// <summary>
/// Exception data entries. Unavailable indicates a failed read, possibly after some entries were
/// captured; Truncated indicates omitted entries or incomplete values. An empty successful read
/// has no entries and both flags false.
/// </summary>
public sealed record BindingExceptionDataDto(
    IReadOnlyList<BindingExceptionDataEntryDto> Entries,
    bool Unavailable,
    bool Truncated);

/// <summary>A typed dictionary entry; keys are not restricted to strings.</summary>
public sealed record BindingExceptionDataEntryDto(
    BindingExceptionDataValueDto Key,
    BindingExceptionDataValueDto Value);

/// <summary>
/// A CLR type name and invariant scalar text. Null source values have null Type and Value;
/// Omitted marks bounded text or complex values represented only by their type.
/// </summary>
public sealed record BindingExceptionDataValueDto(string? Type, string? Value, bool Omitted);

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

/// <summary>Shared response bounds for binding diagnostics.</summary>
public static class BindingDiagnosticRules
{
    /// <summary>Maximum retained UTF-16 units in free-form diagnostic text.</summary>
    public const int MaxTextLength = 256;

    /// <summary>Maximum binding rows, including composite descendants, returned for one target.</summary>
    public const int MaxBindings = 256;

    /// <summary>Maximum binding levels, including the root expression.</summary>
    public const int MaxBindingDepth = 8;

    /// <summary>Maximum errors returned for one binding expression.</summary>
    public const int MaxErrors = 32;

    /// <summary>Maximum retained exception levels, including the root exception.</summary>
    public const int MaxExceptionDepth = 8;

    /// <summary>Maximum exception nodes shared by all bindings in one response.</summary>
    public const int MaxExceptionNodes = 64;

    /// <summary>Maximum retained UTF-16 units in one exception message.</summary>
    public const int MaxExceptionMessageLength = 1024;

    /// <summary>Maximum retained UTF-16 units in one exception stack trace.</summary>
    public const int MaxExceptionStackTraceLength = 4096;

    /// <summary>Maximum exception text units shared by all bindings in one response.</summary>
    public const int MaxExceptionTotalTextLength = 16 * 1024;

    /// <summary>Maximum data entries captured from one exception.</summary>
    public const int MaxExceptionDataEntries = 32;

    /// <summary>Maximum data entries shared by all exception nodes in one response.</summary>
    public const int MaxExceptionTotalDataEntries = 128;

    /// <summary>Maximum retained UTF-16 units in one exception data scalar.</summary>
    public const int MaxExceptionDataValueLength = 1024;

    /// <summary>Bounds optional diagnostic text without splitting a UTF-16 surrogate pair.</summary>
    public static string? BoundText(string? value)
    {
        if (value is null || value.Length <= MaxTextLength)
        {
            return value;
        }

        var contentLimit = MaxTextLength - 1;
        return value[..ProtocolText.SafePrefixLength(value, contentLimit)] + "…";
    }

    /// <summary>Combines framework activity with the stable status vocabulary.</summary>
    public static string Status(string frameworkStatus, IReadOnlyList<BindingErrorDto> errors)
    {
        if (errors.Count == 0)
        {
            return frameworkStatus;
        }

        return errors[0].Category switch
        {
            "path-error" => "path-error",
            "validation-error" => "validation-error",
            "update-target-error" => "update-target-error",
            "update-source-error" => "update-source-error",
            _ => "error",
        };
    }
}
