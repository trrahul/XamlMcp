using System.Reflection;

namespace AvaloniaAiInspector.Agent.Compat;

/// <summary>Reflection helpers shared by the Compat resolvers.</summary>
internal static class CompatReflection
{
    public static PropertyInfo RequireProperty(Type type, string name)
        => type.GetProperty(name)
           ?? throw new MissingMemberException($"{type.Name}.{name} not found.");
}

/// <summary>
/// A constructor invocation resolved once at probe time: which constructor to call and which
/// parameter slot each canonical argument feeds, with remaining slots taking parameter
/// defaults. By-type matching absorbs 11&lt;-&gt;12 signature drift (added optional params,
/// reordering) and surfaces incompatibilities at resolution time, per the shim contract.
/// </summary>
internal sealed class ConstructorPlan
{
    private readonly ConstructorInfo _constructor;
    private readonly int[] _slotOfArg;
    private readonly object?[] _defaults;

    private ConstructorPlan(ConstructorInfo constructor, int[] slotOfArg, object?[] defaults)
    {
        _constructor = constructor;
        _slotOfArg = slotOfArg;
        _defaults = defaults;
    }

    /// <summary>Invokes the planned constructor; args match Resolve's canonical types by index.</summary>
    public object Invoke(params object?[] canonicalArgs)
    {
        var slots = (object?[])_defaults.Clone();
        for (var a = 0; a < canonicalArgs.Length; a++)
        {
            slots[_slotOfArg[a]] = canonicalArgs[a];
        }

        return _constructor.Invoke(slots);
    }

    /// <summary>
    /// Picks the smallest public constructor of <paramref name="type"/> that consumes every
    /// canonical argument type; throws (probe-time) when none matches.
    /// </summary>
    public static ConstructorPlan Resolve(Type type, params Type[] canonicalArgTypes)
    {
        var rejected = new List<string>();
        foreach (var constructor in type.GetConstructors().OrderBy(c => c.GetParameters().Length))
        {
            if (TryMap(constructor, canonicalArgTypes, out var slotOfArg, out var defaults))
            {
                return new ConstructorPlan(constructor, slotOfArg, defaults);
            }

            rejected.Add(constructor.ToString() ?? type.Name);
        }

        throw new MissingMethodException(
            $"No constructor of {type.Name} accepts ({string.Join(", ", canonicalArgTypes.Select(t => t.Name))}). " +
            $"Tried: {string.Join(" | ", rejected)}");
    }

    private static bool TryMap(
        ConstructorInfo constructor, Type[] canonicalArgTypes, out int[] slotOfArg, out object?[] defaults)
    {
        var parameters = constructor.GetParameters();
        slotOfArg = new int[canonicalArgTypes.Length];
        defaults = new object?[parameters.Length];
        Array.Fill(slotOfArg, -1);
        var taken = new bool[parameters.Length];

        // Two passes - exact type first, then assignable - so an interface-typed argument
        // cannot steal the slot of a later, exactly-typed one.
        for (var pass = 0; pass < 2; pass++)
        {
            for (var a = 0; a < canonicalArgTypes.Length; a++)
            {
                if (slotOfArg[a] >= 0)
                {
                    continue;
                }

                for (var p = 0; p < parameters.Length; p++)
                {
                    var fits = pass == 0
                        ? parameters[p].ParameterType == canonicalArgTypes[a]
                        : parameters[p].ParameterType.IsAssignableFrom(canonicalArgTypes[a]);
                    if (!taken[p] && fits)
                    {
                        slotOfArg[a] = p;
                        taken[p] = true;
                        break;
                    }
                }
            }
        }

        if (Array.IndexOf(slotOfArg, -1) >= 0)
        {
            return false;
        }

        for (var p = 0; p < parameters.Length; p++)
        {
            if (taken[p])
            {
                continue;
            }

            if (!parameters[p].HasDefaultValue)
            {
                return false;
            }

            defaults[p] = parameters[p].DefaultValue;
        }

        return true;
    }
}
