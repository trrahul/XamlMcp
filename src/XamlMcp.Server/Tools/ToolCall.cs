using System.Text.Json;
using ModelContextProtocol;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Server.Tools;

/// <summary>Translates agent RPC failures into McpException.</summary>
internal static class ToolCall
{
    /// <summary>Sends method/parameters to the attached agent and returns a clone of the result.</summary>
    /// <exception cref="McpException">No app attached, a typed agent error, a timeout, or a disconnect.</exception>
    public static async Task<JsonElement> CallElementAsync(
        AgentSession session, string method, object? parameters, CancellationToken cancellationToken)
    {
        var client = session.Require();
        // A concurrent attach can replace the session. Check the client that will receive the RPC.
        if (method == ProtocolMethods.GetPseudoClasses
            && (!client.Capabilities.Tools.TryGetValue("pseudo-classes", out var enabled) || !enabled))
        {
            throw new McpException("unsupported-capability: pseudo-classes is unavailable for this app");
        }

        try
        {
            return await client.CallAsync(method, parameters, cancellationToken).ConfigureAwait(false);
        }
        catch (InspectorRpcException ex)
        {
            var code = InspectorErrorCodeNames.Name(ex.Code);
            if (ex.Details is null) throw new McpException($"{code}: {ex.Message}");
            throw new McpException(JsonSerializer.Serialize(
                new { code, message = ex.Message, details = ex.Details },
                InspectorJson.Options));
        }
        catch (OperationCanceledException) when (client.IsDead)
        {
            // Cancellation after request I/O starts poisons the framed stream. Keep the caller's
            // cancellation result, but detach immediately so the session never advertises a dead
            // client as attached.
            await session.DetachIfCurrentAsync(client).ConfigureAwait(false);
            throw;
        }
        catch (AgentTimeoutException)
        {
            // The stream is unsynchronized; this client is dead. Detach only if it is still the
            // current one - a concurrent reattach must not lose its replacement.
            await session.DetachIfCurrentAsync(client).ConfigureAwait(false);
            throw new McpException(
                "agent-timeout: the app did not answer in time; the session was detached - list-apps + attach again.");
        }
        catch (AgentDisconnectedException)
        {
            await session.DetachIfCurrentAsync(client).ConfigureAwait(false);
            throw new McpException(
                "agent-disconnected: the app closed or the pipe died; list-apps + attach again.");
        }
    }

    /// <summary><see cref="CallElementAsync"/>, returned as the result's raw JSON text.</summary>
    /// <exception cref="McpException">See <see cref="CallElementAsync"/>.</exception>
    public static async Task<string> CallAsync(
        AgentSession session, string method, object? parameters, CancellationToken cancellationToken)
        => (await CallElementAsync(session, method, parameters, cancellationToken).ConfigureAwait(false)).GetRawText();

    /// <summary>Builds an optional NodeRef from snapshotId/nodeId; both null means no ref, one alone errors.</summary>
    /// <exception cref="McpException">Exactly one of the two was supplied.</exception>
    public static NodeRef? OptionalRef(long? snapshotId, int? nodeId)
    {
        if (snapshotId.HasValue != nodeId.HasValue)
        {
            throw new McpException("invalid-query: snapshotId and nodeId must be supplied together");
        }

        return snapshotId.HasValue ? new NodeRef(snapshotId.Value, nodeId!.Value) : null;
    }

    /// <summary>Validates the structural target union before it crosses the agent boundary.</summary>
    public static TargetDto ValidateTarget(TargetDto target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var hasSnapshot = target.SnapshotId is not null;
        var hasNode = target.NodeId is not null;
        var hasCriterion = target.AutomationId is not null || target.Name is not null
            || target.Type is not null || target.Text is not null || target.StyleClass is not null;
        if (hasSnapshot != hasNode
            || (hasSnapshot && (hasCriterion || target.Within is not null || target.Nth is not null))
            || (!hasSnapshot && (!hasCriterion || target.Nth < 0)))
        {
            throw new McpException(
                "invalid-query: target must be an exact snapshotId/nodeId pair or a locator with non-negative nth");
        }
        if (target.Within is not null) ValidateTarget(target.Within);
        return target;
    }

    /// <summary>Builds the observe quartet into an ObserveOptionsDto, or null when every value is default.</summary>
    public static ObserveOptionsDto? BuildObserve(bool observe, int settleMs, string snapshot, bool pixelHash)
    {
        if (observe && settleMs == ProtocolObserveRules.DefaultSettleMs
            && snapshot == ProtocolObserveRules.DefaultSnapshot && !pixelHash)
        {
            return null;
        }

        return new ObserveOptionsDto
        {
            Enabled = observe,
            SettleMs = settleMs,
            Snapshot = snapshot,
            PixelHash = pixelHash,
        };
    }

    /// <summary>Deserializes a typed result, turning a malformed shape into an actionable McpException.</summary>
    /// <exception cref="McpException">Malformed T, null result, or fails isValid.</exception>
    public static T DeserializeResult<T>(JsonElement element, string typeName, Func<T, bool>? isValid = null)
    {
        try
        {
            var result = element.Deserialize<T>(InspectorJson.Options)
                ?? throw new McpException($"internal error: malformed agent result ({typeName})");

            if (isValid is not null && !isValid(result))
            {
                throw new McpException($"internal error: malformed agent result ({typeName})");
            }

            return result;
        }
        catch (JsonException)
        {
            throw new McpException($"internal error: malformed agent result ({typeName})");
        }
    }
}
