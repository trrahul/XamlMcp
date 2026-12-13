using Avalonia.Data;

namespace XamlMcp.Avalonia.Compat;

/// <summary>Reads retained binding errors without starting or evaluating a binding.</summary>
internal static class BindingExceptionCompat
{
    internal static CompatMember<Func<BindingExpressionBase, Exception?>> ResolveGetException()
        => CompatMember<Func<BindingExpressionBase, Exception?>>.Probe("bindingExceptions", () =>
        {
            // 11.3.x/12.x: the internal IValueEntry contract has a public runtime method whose
            // out error is the retained binding/validation exception. Probe it independently
            // so an absent or changed contract does not disable the other binding diagnostics.
            var contract = typeof(BindingExpressionBase).Assembly.GetType("Avalonia.PropertyStore.IValueEntry")
                ?? throw new MissingMemberException("IValueEntry runtime contract not found.");
            var method = contract.GetMethod("GetDataValidationState",
                [typeof(BindingValueType).MakeByRefType(), typeof(Exception).MakeByRefType()]);
            if (method is null || method.ReturnType != typeof(bool)
                || method.GetParameters().Any(parameter => !parameter.IsOut))
            {
                throw new MissingMemberException("IValueEntry.GetDataValidationState runtime contract changed.");
            }

            return expression =>
            {
                var args = new object?[] { null, null };
                // The bool reports whether data validation is enabled, not whether an exception
                // was captured. Non-validating targets can still retain converter/path failures.
                method.Invoke(expression, args);
                return args[1] as Exception;
            };
        });
}
