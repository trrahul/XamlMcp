using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Tests.Shared;

public enum ValueMutationFramework
{
    Avalonia,
    Wpf,
    WinUi,
    Maui,
}

public static class ValueMutationConformanceCases
{
    private enum TargetShape
    {
        Reference,
        NullableValue,
        NonNullableValue,
        String,
        Object,
        Unsupported,
    }

    private enum ExpectedOutcome
    {
        Value,
        Null,
        NotSettable,
        InvalidQuery,
        InvalidOperation,
    }

    private enum SampleMember
    {
        First,
        Second,
    }

    public static void AssertAll(
        Func<ValueDto, Type, object?> convert,
        ValueMutationFramework framework)
    {
        ArgumentNullException.ThrowIfNull(convert);

        var executed = 0;
        foreach (var kind in Enum.GetValues<ValueKind>())
        {
            foreach (var target in Enum.GetValues<TargetShape>())
            {
                AssertCase(convert, framework, kind, target);
                executed++;
            }
        }

        Assert.Equal(Enum.GetValues<ValueKind>().Length * Enum.GetValues<TargetShape>().Length, executed);
        AssertCommonConversions(convert);
    }

    private static void AssertCase(
        Func<ValueDto, Type, object?> convert,
        ValueMutationFramework framework,
        ValueKind kind,
        TargetShape target)
    {
        var targetType = TargetType(target);
        var text = target == TargetShape.Reference ? "relative/path" : "42";
        var value = new ValueDto(kind, kind == ValueKind.Null ? null : text, null, null, false);
        var expected = Expected(framework, kind, target);
        var label = $"{framework}: {kind} -> {target}";

        switch (expected)
        {
            case ExpectedOutcome.Value:
                var actual = convert(value, targetType);
                Assert.True(
                    Equals(ExpectedValue(target, text), actual),
                    $"{label}: expected '{ExpectedValue(target, text)}', got '{actual}'");
                break;
            case ExpectedOutcome.Null:
                var nullResult = convert(value, targetType);
                Assert.True(nullResult is null, $"{label}: expected null, got '{nullResult}'");
                break;
            case ExpectedOutcome.NotSettable:
                AssertCode(convert, value, targetType, InspectorErrorCode.NotSettable, label);
                break;
            case ExpectedOutcome.InvalidQuery:
                AssertCode(convert, value, targetType, InspectorErrorCode.InvalidQuery, label);
                break;
            case ExpectedOutcome.InvalidOperation:
                AssertThrows<InvalidOperationException>(
                    () => convert(value, targetType),
                    label);
                break;
            default:
                throw new InvalidOperationException($"Unknown expectation for {label}.");
        }
    }

    private static void AssertCommonConversions(Func<ValueDto, Type, object?> convert)
    {
        AssertValue(
            true,
            convert(new ValueDto(ValueKind.Boolean, "true", null, null, false), typeof(bool)),
            "common Boolean -> bool");
        AssertValue(
            42.5,
            convert(new ValueDto(ValueKind.Number, "42.5", null, null, false), typeof(double)),
            "common Number -> double");
        AssertValue(
            SampleMember.Second,
            convert(new ValueDto(ValueKind.Enum, "Second", null, null, false), typeof(SampleMember)),
            "common Enum -> enum");
        AssertValue(
            string.Empty,
            convert(new ValueDto(ValueKind.String, string.Empty, null, null, false), typeof(string)),
            "common empty String -> string");
        AssertValue(
            string.Empty,
            convert(new ValueDto(ValueKind.String, string.Empty, null, null, false), typeof(object)),
            "common empty String -> object");
        var nullableEmpty = convert(
            new ValueDto(ValueKind.Number, string.Empty, null, null, false),
            typeof(double?));
        Assert.True(
            nullableEmpty is null,
            $"common empty Number -> nullable double: expected null, got '{nullableEmpty}'");
        AssertCode(
            convert,
            new ValueDto(ValueKind.String, "not-a-number", null, null, false),
            typeof(double),
            InspectorErrorCode.InvalidQuery,
            "invalid numeric text");
    }

    private static ExpectedOutcome Expected(
        ValueMutationFramework framework,
        ValueKind kind,
        TargetShape target)
    {
        if (kind is ValueKind.Binding or ValueKind.Template or ValueKind.ControlRef
            or ValueKind.Collection or ValueKind.Complex
            || framework == ValueMutationFramework.Maui && kind == ValueKind.Brush)
        {
            return ExpectedOutcome.NotSettable;
        }

        if (kind == ValueKind.Unset)
        {
            return ExpectedOutcome.InvalidOperation;
        }

        if (kind == ValueKind.Null)
        {
            return target == TargetShape.NonNullableValue
                ? ExpectedOutcome.InvalidQuery
                : ExpectedOutcome.Null;
        }

        if (target == TargetShape.Unsupported)
        {
            return ExpectedOutcome.NotSettable;
        }

        return ExpectedOutcome.Value;
    }

    private static Type TargetType(TargetShape target)
        => target switch
        {
            TargetShape.Reference => typeof(Uri),
            TargetShape.NullableValue => typeof(int?),
            TargetShape.NonNullableValue => typeof(int),
            TargetShape.String => typeof(string),
            TargetShape.Object => typeof(object),
            TargetShape.Unsupported => typeof(UnsupportedTarget),
            _ => throw new ArgumentOutOfRangeException(nameof(target)),
        };

    private static object ExpectedValue(TargetShape target, string text)
        => target switch
        {
            TargetShape.Reference => new Uri(text, UriKind.RelativeOrAbsolute),
            TargetShape.NullableValue or TargetShape.NonNullableValue => 42,
            TargetShape.String or TargetShape.Object => text,
            _ => throw new ArgumentOutOfRangeException(nameof(target)),
        };

    private static void AssertCode(
        Func<ValueDto, Type, object?> convert,
        ValueDto value,
        Type targetType,
        InspectorErrorCode expected,
        string label)
    {
        var exception = Assert.Throws<InspectorRpcException>(() => convert(value, targetType));
        Assert.True(exception.Code == expected, $"{label}: expected {expected}, got {exception.Code}");
    }

    private static TException AssertThrows<TException>(Action action, string label)
        where TException : Exception
    {
        var exception = Record.Exception(action);
        Assert.True(
            exception is TException,
            $"{label}: expected {typeof(TException).Name}, got {exception?.GetType().Name ?? "no exception"}");
        return (TException)exception!;
    }

    private static void AssertValue(object? expected, object? actual, string label)
        => Assert.True(
            Equals(expected, actual),
            $"{label}: expected '{expected}', got '{actual}'");

    private sealed class UnsupportedTarget;
}
