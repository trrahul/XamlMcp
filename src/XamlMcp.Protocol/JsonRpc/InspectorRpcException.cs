namespace XamlMcp.Protocol.JsonRpc;

/// <summary>Thrown by RPC handlers to produce a typed JSON-RPC error with a kebab-case wire code.</summary>
public sealed class InspectorRpcException : Exception
{
    /// <summary>Creates the exception with its wire code and human-readable message.</summary>
    public InspectorRpcException(InspectorErrorCode code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>The typed error code sent on the wire.</summary>
    public InspectorErrorCode Code { get; }
}
