using System.Text.Json;
using ModelContextProtocol;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Server.Tools;

/// <summary>
/// The one place agent errors become <see cref="McpException"/> for the tool surface (design
/// §6): every read-only/mutating tool routes its RPC through <see cref="CallAsync"/> or <see
/// cref="CallElementAsync"/> instead of talking to <see cref="AgentSession"/>/<see
/// cref="AgentClient"/> directly, so the translation is written exactly once.
/// </summary>
internal static class ToolCall
{
    /// <summary>
    /// Sends <paramref name="method"/>/<paramref name="parameters"/> through the session's
    /// current client and returns a clone of the result element. The element-returning core:
    /// binary tools (screenshot/open-asset, M8 Task 4) need the <see cref="JsonElement"/> itself,
    /// not a string, but must get identical typed-error/detach behavior, so <see cref="CallAsync"/>
    /// below is just a thin wrapper over this.
    /// </summary>
    /// <exception cref="McpException">
    /// No app is attached, the agent answered with a typed error, the call timed out, or the
    /// agent disconnected. The message is prefixed with the kebab-case error code where one
    /// applies (e.g. <c>stale-snapshot: ...</c>), so a model can recognize the failure kind.
    /// </exception>
    public static async Task<JsonElement> CallElementAsync(
        AgentSession session, string method, object? parameters, CancellationToken cancellationToken)
    {
        var client = session.Require();
        try
        {
            return await client.CallAsync(method, parameters, cancellationToken).ConfigureAwait(false);
        }
        catch (InspectorRpcException ex)
        {
            throw new McpException($"{InspectorErrorCodeNames.Name(ex.Code)}: {ex.Message}");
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

    /// <summary>
    /// <see cref="CallElementAsync"/>, returned as the result's raw JSON text - what every
    /// text-shaped read-only tool (tree/search/props/...) hands back to the model verbatim.
    /// </summary>
    /// <exception cref="McpException">See <see cref="CallElementAsync"/>.</exception>
    public static async Task<string> CallAsync(
        AgentSession session, string method, object? parameters, CancellationToken cancellationToken)
        => (await CallElementAsync(session, method, parameters, cancellationToken).ConfigureAwait(false)).GetRawText();

    /// <summary>
    /// Builds an optional <see cref="NodeRef"/> from a tool's <c>snapshotId</c>/<c>nodeId</c>
    /// parameter pair (design: node refs are opaque pairs, never accepted piecemeal). Both null
    /// means "no ref supplied"; supplying exactly one is a caller error, not a valid partial ref.
    /// </summary>
    /// <exception cref="McpException">Exactly one of the two was supplied.</exception>
    public static NodeRef? OptionalRef(long? snapshotId, int? nodeId)
    {
        if (snapshotId.HasValue != nodeId.HasValue)
        {
            throw new McpException("invalid-query: snapshotId and nodeId must be supplied together");
        }

        return snapshotId.HasValue ? new NodeRef(snapshotId.Value, nodeId!.Value) : null;
    }

    /// <summary>
    /// Builds the §8.5 observe quartet into an <see cref="ObserveOptionsDto"/> - or, when every
    /// value is still the tool's default, returns null so the wire request omits <c>observe</c>
    /// entirely. The agent's dispatch (<c>InspectorService.RunObserved</c>) treats a missing/null
    /// <c>observe</c> as "observe with these same defaults", so sending the defaults explicitly
    /// would be indistinguishable noise on the wire - and the
    /// <c>Input_Should_Forward_Observe_Options</c> contract test pins the omission.
    /// </summary>
    public static ObserveOptionsDto? BuildObserve(bool observe, int settleMs, string snapshot, bool pixelHash)
    {
        if (observe && settleMs == 250 && snapshot == "none" && !pixelHash)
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

    /// <summary>
    /// Deserializes a binary tool's typed result (<c>ScreenshotResult</c>/<c>OpenAssetResult</c>),
    /// turning a malformed shape into an actionable <see cref="McpException"/> instead of letting a
    /// raw <see cref="JsonException"/> escape the tool surface. <paramref name="isValid"/> is a
    /// second line of defense beyond the deserialize-succeeded/non-null check below: InspectorJson's
    /// options let a required-looking positional-record constructor parameter (e.g.
    /// <c>ScreenshotResult.Data</c>, <c>OpenAssetResult.ContentType</c>) come back null when the
    /// agent's JSON simply omits that property - no <see cref="JsonException"/> is thrown for a
    /// missing property, so callers that dereference those fields must say which ones matter.
    /// </summary>
    /// <exception cref="McpException">
    /// <paramref name="element"/> does not deserialize as <typeparamref name="T"/>, deserializes to
    /// null, or fails <paramref name="isValid"/> (when supplied).
    /// </exception>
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
