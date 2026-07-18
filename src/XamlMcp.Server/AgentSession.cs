using XamlMcp.Protocol;

namespace XamlMcp.Server;

/// <summary>
/// The one attached-app handle (design §5.4): a single, possibly-null <see cref="AgentClient"/>
/// behind a state machine, so tool calls (which the MCP SDK may dispatch concurrently with an
/// in-flight attach) never observe or mutate the client mid-transition. Every state transition -
/// attach, detach, conditional detach - runs under one async gate.
/// </summary>
public sealed class AgentSession : IAsyncDisposable
{
    /// <summary>
    /// Creates a detached session. <paramref name="directoryOverride"/> is forwarded to every
    /// <see cref="AppCatalog.ListLive"/> lookup <see cref="AttachAsync"/> makes - tests pass a
    /// temp directory instead of the OS default.
    /// </summary>
    public AgentSession(string? directoryOverride = null)
    {
        DirectoryOverride = directoryOverride;
    }

    /// <summary>The discovery directory override passed to the constructor, if any.</summary>
    public string? DirectoryOverride { get; }

    /// <summary>The currently attached client, or null if the session is detached.</summary>
    public AgentClient? Current => null;

    /// <summary>
    /// Attaches to <paramref name="pid"/>: looks it up among <see cref="AppCatalog.ListLive"/>,
    /// disposes the previously attached client (if any) BEFORE connecting - the agent's pipe
    /// serves one connection at a time, so connecting the replacement before releasing the old
    /// one would deadlock on a same-pid reattach - then connects and checks the protocol
    /// version. A failed attach leaves the session detached; the next call reports not-attached
    /// (see <see cref="Require"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="pid"/> is not among the currently running/known apps, or the agent's
    /// protocol version does not match this server's.
    /// M8 Task 3 will translate this to McpException at the tool layer.
    /// </exception>
    // TODO(M8 Task 2): implement attach under the gate (dispose-before-connect; mismatch check).
    public Task<CapabilitiesDto> AttachAsync(int pid, CancellationToken cancellationToken = default)
        => throw new NotImplementedException();

    /// <summary>The currently attached client.</summary>
    /// <exception cref="InvalidOperationException">
    /// No app is currently attached.
    /// M8 Task 3 will translate this to McpException at the tool layer.
    /// </exception>
    // TODO(M8 Task 2): implement.
    public AgentClient Require()
        => throw new NotImplementedException();

    /// <summary>
    /// Detaches only if <paramref name="client"/> is still the published <see cref="Current"/> -
    /// the failure path of a tool call that raced a reattach must not dispose the replacement
    /// that already took its place.
    /// </summary>
    // TODO(M8 Task 2): implement under the gate.
    public ValueTask DetachIfCurrentAsync(AgentClient client)
        => throw new NotImplementedException();

    /// <summary>Detaches unconditionally: disposes the current client (if any) and clears it. Idempotent.</summary>
    // TODO(M8 Task 2): implement under the gate.
    public ValueTask DetachAsync()
        => throw new NotImplementedException();

    /// <summary>Detaches and releases the gate. Idempotent.</summary>
    // TODO(M8 Task 2): implement (call DetachAsync, dispose the gate).
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;
}
