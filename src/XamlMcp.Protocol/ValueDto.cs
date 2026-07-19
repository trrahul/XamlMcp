namespace XamlMcp.Protocol;

/// <summary>Kind discriminator for <see cref="ValueDto"/>.</summary>
public enum ValueKind
{
    /// <summary>The value is null.</summary>
    Null,
    /// <summary>A boolean.</summary>
    Boolean,
    /// <summary>Any numeric type.</summary>
    Number,
    /// <summary>A string.</summary>
    String,
    /// <summary>An enum value; <see cref="ValueDto.Text"/> is the member name.</summary>
    Enum,
    /// <summary>A color; text is the hex form.</summary>
    Color,
    /// <summary>A brush; summary describes color/opacity.</summary>
    Brush,
    /// <summary>A framework thickness value.</summary>
    Thickness,
    /// <summary>A framework rectangle value.</summary>
    Rect,
    /// <summary>A framework point value.</summary>
    Point,
    /// <summary>A binding expression (read-only on the wire).</summary>
    Binding,
    /// <summary>A template (read-only on the wire).</summary>
    Template,
    /// <summary>A reference to another control; resolve via search.</summary>
    ControlRef,
    /// <summary>A collection; summary carries count and first items.</summary>
    Collection,
    /// <summary>Any other object; summary only.</summary>
    Complex,
    /// <summary>Marker for set-prop: clear the local value (ClearValue).</summary>
    Unset,
}

/// <summary>Bounded, depth-1 wire view of a framework value; nested objects become summaries, never graphs.</summary>
public sealed record ValueDto(
    ValueKind Kind,
    string? Text,
    string? TypeName,
    string? Summary,
    bool Truncated);
