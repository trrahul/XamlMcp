namespace XamlMcp.Protocol;

/// <summary>Application-level JSON-RPC error codes; values are wire contract, never renumber.</summary>
public enum InspectorErrorCode
{
    /// <summary>Request's snapshotId is outside the retained snapshot window - re-query.</summary>
    StaleSnapshot = 1001,
    /// <summary>Node was collected or detached - re-query.</summary>
    StaleNode = 1002,
    /// <summary>UI thread did not accept the operation in time; nothing mutated.</summary>
    AppUnresponsive = 1003,
    /// <summary>Operation timed out after it started; the mutation may still apply.</summary>
    OutcomeIndeterminate = 1004,
    /// <summary>Response would exceed the transport cap.</summary>
    TooLarge = 1005,
    /// <summary>Value kind has no mutation codec.</summary>
    NotSettable = 1006,
    /// <summary>Command's CanExecute returned false.</summary>
    CannotExecute = 1007,
    /// <summary>Node has several command slots; the request must select one.</summary>
    AmbiguousCommand = 1008,
    /// <summary>Connection has not authenticated; it will be closed.</summary>
    Unauthenticated = 1009,
    /// <summary>Search query is outside the supported subset.</summary>
    InvalidQuery = 1010,
    /// <summary>Request names a method the agent does not implement.</summary>
    MethodNotFound = 1011,
    /// <summary>Request uses a predicate or feature this agent's framework does not support.</summary>
    UnsupportedCapability = 1012,
    /// <summary>A locator matched more than one node and did not specify nth.</summary>
    AmbiguousTarget = 1013,
    /// <summary>A failure cursor belongs to a previous attachment or impossible version.</summary>
    StaleFailureCursor = 1014,
}

/// <summary>Canonical kebab-case names for <see cref="InspectorErrorCode"/> values.</summary>
public static class InspectorErrorCodeNames
{
    // The enum is small and fixed ("never renumber"), so compute each name once.
    private static readonly Dictionary<InspectorErrorCode, string> s_names =
        Enum.GetValues<InspectorErrorCode>().ToDictionary(
            code => code,
            code => System.Text.Json.JsonNamingPolicy.KebabCaseLower.ConvertName(code.ToString()));

    /// <summary>Returns the kebab-case wire name for <paramref name="code"/> (e.g. "stale-node").</summary>
    public static string Name(InspectorErrorCode code)
        => s_names.TryGetValue(code, out var name)
            ? name
            : System.Text.Json.JsonNamingPolicy.KebabCaseLower.ConvertName(code.ToString());
}
