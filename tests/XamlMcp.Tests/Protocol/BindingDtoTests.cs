using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Protocol;

public sealed class BindingDtoTests
{
    [Fact]
    public void Exception_Data_Should_Round_Trip_Typed_Entries_And_Preserve_Legacy_Json()
    {
        var exception = new BindingExceptionDto("System.Exception", "details", null, [], false)
        {
            Data = new BindingExceptionDataDto(
                [new BindingExceptionDataEntryDto(
                    new BindingExceptionDataValueDto("System.Int32", "42", false),
                    new BindingExceptionDataValueDto(null, null, false))], false, false),
        };

        var json = JsonSerializer.Serialize(exception, InspectorJson.Options);
        var actual = JsonSerializer.Deserialize<BindingExceptionDto>(json, InspectorJson.Options)!;
        var entry = Assert.Single(actual.Data!.Entries);
        Assert.Equal("System.Int32", entry.Key.Type);
        Assert.Equal("42", entry.Key.Value);
        Assert.Null(entry.Value.Type);
        Assert.Null(entry.Value.Value);
        Assert.False(entry.Value.Omitted);

        const string legacyJson = "{\"type\":\"System.Exception\",\"message\":\"legacy\",\"innerExceptions\":[],\"truncated\":false}";
        var legacy = JsonSerializer.Deserialize<BindingExceptionDto>(legacyJson, InspectorJson.Options)!;
        var (type, message, stackTrace, innerExceptions, truncated) = legacy;
        Assert.Equal("System.Exception", type);
        Assert.Equal("legacy", message);
        Assert.Null(stackTrace);
        Assert.Empty(innerExceptions);
        Assert.False(truncated);
        Assert.Null(legacy.Data);
        Assert.Equal(legacyJson, JsonSerializer.Serialize(legacy, InspectorJson.Options));
    }

    [Fact]
    public void Binding_Error_Should_Round_Trip_Details_And_Accept_Legacy_Json()
    {
        var exception = new BindingExceptionDto("System.InvalidOperationException", "outer", "at Converter.Convert()",
            [new BindingExceptionDto("System.ArgumentException", "inner", null, [], false)], false);
        var original = new BindingErrorDto("converter-error", "Converter failed.") { Exception = exception };

        var json = JsonSerializer.Serialize(original, InspectorJson.Options);
        var actual = JsonSerializer.Deserialize<BindingErrorDto>(json, InspectorJson.Options)!;
        var legacy = JsonSerializer.Deserialize<BindingErrorDto>(
            "{\"category\":\"converter-error\",\"message\":\"Converter failed.\"}", InspectorJson.Options)!;
        var (category, message) = original;

        Assert.Equal("converter-error", category);
        Assert.Equal("Converter failed.", message);
        Assert.Equal("System.InvalidOperationException", actual.Exception!.Type);
        Assert.Equal("at Converter.Convert()", actual.Exception.StackTrace);
        Assert.Equal("inner", Assert.Single(actual.Exception.InnerExceptions).Message);
        Assert.False(actual.Exception.Truncated);
        Assert.Null(legacy.Exception);
        Assert.DoesNotContain("\"exception\"", JsonSerializer.Serialize(legacy, InspectorJson.Options));
    }

    [Fact]
    public void Binding_Diagnostic_Rules_Should_Bound_Text_Without_Splitting_Surrogates()
    {
        var text = new string('a', 255) + "🙂tail";

        var bounded = BindingDiagnosticRules.BoundText(text);

        Assert.Equal(BindingDiagnosticRules.MaxTextLength, bounded!.Length);
        Assert.Equal(new string('a', 255) + "…", bounded);
        Assert.Null(BindingDiagnosticRules.BoundText(null));
        Assert.Equal(256, BindingDiagnosticRules.MaxTextLength);
        Assert.Equal(256, BindingDiagnosticRules.MaxBindings);
        Assert.Equal(32, BindingDiagnosticRules.MaxErrors);
    }

    [Fact]
    public void Bindings_Result_Should_Distinguish_A_Known_Absence_From_A_Diagnostic_Gap()
    {
        var original = new BindingsResult(
            [],
            new DataContextDiagnosticDto("unset", null, null),
            new TemplateDiagnosticDto(null, []),
            Degraded: true,
            [new DiagnosticGapDto("bindings.mode", "Avalonia does not expose binding mode.")]);

        var json = JsonSerializer.Serialize(original, InspectorJson.Options);
        var actual = JsonSerializer.Deserialize<BindingsResult>(json, InspectorJson.Options);

        Assert.NotNull(actual);
        Assert.Empty(actual.Template.Slots);
        Assert.Equal("bindings.mode", Assert.Single(actual.Gaps).Field);
    }

    [Fact]
    public void Composite_Binding_Should_Round_Trip_Its_Framework_Evidence_And_Children()
    {
        var child = new BindingDiagnosticDto(
            "binding", "Text", "FirstName", "FirstName", null,
            "Person", "OneWay", null,
            new ValueDto(ValueKind.String, "Ada", null, null, false),
            "active", [], [], []);
        var original = new BindingDiagnosticDto(
            "multi-binding", "Text", null, "MultiBindingExpression", null,
            null, null, null,
            new ValueDto(ValueKind.String, "Ada Lovelace", null, null, false),
            "active", [], [], [child]);

        var json = JsonSerializer.Serialize(original, InspectorJson.Options);
        var actual = JsonSerializer.Deserialize<BindingDiagnosticDto>(json, InspectorJson.Options);

        Assert.NotNull(actual);
        Assert.Equal("MultiBindingExpression", actual.FrameworkDescription);
        Assert.Equal("FirstName", Assert.Single(actual.Children).Path);
    }
}
