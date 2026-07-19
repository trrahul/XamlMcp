using System.Collections.ObjectModel;
using System.Windows.Input;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Wpf.Interaction;

/// <summary>Maps the immutable protocol key vocabulary onto the WPF key enum.</summary>
public static class WpfKeyVocabulary
{
    private static readonly IReadOnlyDictionary<string, Key> s_mappings = BuildMappings();
    private static readonly HashSet<string> s_defined =
        new(ProtocolKeyVocabulary.Names, StringComparer.OrdinalIgnoreCase);

    /// <summary>The 202 version-1 names representable by WPF.</summary>
    public static IReadOnlyDictionary<string, Key> Mappings => s_mappings;

    /// <summary>The 21 version-1 names defined by the protocol but unavailable in WPF.</summary>
    public static IReadOnlyList<string> UnavailableNames { get; } = Array.AsReadOnly(
        ProtocolKeyVocabulary.Names.Where(name => !s_mappings.ContainsKey(name)).ToArray());

    /// <summary>Parses a mapped name and returns a typed distinction for unavailable or unknown names.</summary>
    public static Key Parse(string? name)
    {
        if (name is not null && s_mappings.TryGetValue(name, out var key))
        {
            return key;
        }
        if (name is not null && s_defined.Contains(name))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                $"Protocol key '{name}' is unavailable on WPF.");
        }
        throw new InspectorRpcException(
            InspectorErrorCode.InvalidQuery,
            $"Unknown protocol key '{name}'.");
    }

    private static IReadOnlyDictionary<string, Key> BuildMappings()
    {
        var mappings = new Dictionary<string, Key>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in ProtocolKeyVocabulary.Names)
        {
            if (Enum.TryParse<Key>(name, ignoreCase: true, out var key)
                && Enum.IsDefined(key))
            {
                mappings.Add(name, key);
            }
        }
        return new ReadOnlyDictionary<string, Key>(mappings);
    }
}
