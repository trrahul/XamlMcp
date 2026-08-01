namespace XamlMcp.Protocol.JsonRpc;

/// <summary>Thrown by RPC handlers to produce a typed JSON-RPC error with a kebab-case wire code.</summary>
public sealed class InspectorRpcException : Exception
{
    /// <summary>Creates the exception with its wire code and human-readable message.</summary>
    public InspectorRpcException(InspectorErrorCode code, string message, object? details = null)
        : base(message)
    {
        Code = code;
        Details = details;
    }

    /// <summary>The typed error code sent on the wire.</summary>
    public InspectorErrorCode Code { get; }

    /// <summary>Optional structured application data included in the JSON-RPC error.</summary>
    public object? Details { get; }
}
