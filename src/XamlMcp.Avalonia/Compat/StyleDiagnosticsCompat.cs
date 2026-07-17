using System.Collections;
using Avalonia;
using Avalonia.Styling;

namespace XamlMcp.Avalonia.Compat;

/// <summary>Normalized view of one applied value frame (local value, theme, style, template).</summary>
public sealed record StyleFrameInfo(
    string FrameType,
    string? SelectorText,
    bool IsActive,
    string Priority,
    IReadOnlyList<StyleSetterInfo> Setters);

/// <summary>One property assignment carried by a frame.</summary>
public sealed record StyleSetterInfo(string Property, string? ValueText);

/// <summary>
/// Resolves the style-diagnostics Tier-S surface (design §5.3). The entire chain -
/// AvaloniaObjectExtensions.GetValueStoreDiagnostic, ValueStoreDiagnostic.AppliedFrames,
/// IValueFrameDiagnostic, ValueEntryDiagnostic - is [PrivateApi]: members are ref-internal
/// but lib-public, and the shape is identical on 11.x and 12.x
/// (_reference/Avalonia*/src/Avalonia.Base/Diagnostics/*.cs), so one reflection path serves
/// both lines. Normalization happens here so nothing reflection-shaped leaks out.
/// </summary>
internal static class StyleDiagnosticsCompat
{
    public static CompatMember<Func<AvaloniaObject, IReadOnlyList<StyleFrameInfo>>> ResolveGetAppliedStyleFrames()
        => CompatMember<Func<AvaloniaObject, IReadOnlyList<StyleFrameInfo>>>.Probe("appliedStyleFrames", () =>
        {
            var getDiagnostic = typeof(global::Avalonia.Diagnostics.AvaloniaObjectExtensions).GetMethod(
                    "GetValueStoreDiagnostic", new[] { typeof(AvaloniaObject) })
                ?? throw new MissingMemberException("AvaloniaObjectExtensions.GetValueStoreDiagnostic not found.");
            var appliedFrames = getDiagnostic.ReturnType.GetProperty("AppliedFrames")
                ?? throw new MissingMemberException($"{getDiagnostic.ReturnType.Name}.AppliedFrames not found.");

            var frameContract = typeof(global::Avalonia.Diagnostics.IValueFrameDiagnostic);
            var frameSource = CompatReflection.RequireProperty(frameContract, "Source");
            var frameType = CompatReflection.RequireProperty(frameContract, "Type");
            var frameIsActive = CompatReflection.RequireProperty(frameContract, "IsActive");
            var framePriority = CompatReflection.RequireProperty(frameContract, "Priority");
            var frameValues = CompatReflection.RequireProperty(frameContract, "Values");

            var entryContract = typeof(global::Avalonia.Diagnostics.ValueEntryDiagnostic);
            var entryProperty = CompatReflection.RequireProperty(entryContract, "Property");
            var entryValue = CompatReflection.RequireProperty(entryContract, "Value");

            return avaloniaObject =>
            {
                var diagnostic = getDiagnostic.Invoke(null, new object[] { avaloniaObject })
                    ?? throw new InvalidOperationException("GetValueStoreDiagnostic returned null.");
                var result = new List<StyleFrameInfo>();

                foreach (var frame in (IEnumerable)appliedFrames.GetValue(diagnostic)!)
                {
                    var setters = new List<StyleSetterInfo>();
                    foreach (var entry in (IEnumerable)frameValues.GetValue(frame)!)
                    {
                        var property = (AvaloniaProperty?)entryProperty.GetValue(entry);
                        setters.Add(new StyleSetterInfo(
                            property?.Name ?? "?", SafeValueText(entryValue.GetValue(entry))));
                    }

                    result.Add(new StyleFrameInfo(
                        frameType.GetValue(frame)?.ToString() ?? "Unknown",
                        SelectorTextFor(frameSource.GetValue(frame)),
                        (bool)frameIsActive.GetValue(frame)!,
                        framePriority.GetValue(frame)?.ToString() ?? "Unknown",
                        setters));
                }

                return result;
            };
        });

    /// <summary>Frame sources downcast to fully-public styling types for display text.</summary>
    private static string? SelectorTextFor(object? source) => source switch
    {
        Style style => style.Selector?.ToString(),
        ControlTheme theme => $"Theme {theme.TargetType?.Name}",
        _ => null,
    };

    /// <summary>Setter values are app-defined objects; a throwing ToString must not abort the read.</summary>
    private static string? SafeValueText(object? value)
    {
        if (value is null)
        {
            return null;
        }

        try
        {
            return value.ToString();
        }
        catch (Exception ex)
        {
            return $"<{ex.GetType().Name} in ToString()>";
        }
    }
}
