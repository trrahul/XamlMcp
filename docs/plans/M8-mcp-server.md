# M8: MCP Server Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> for `[subagent]` tasks and superpowers:executing-plans for `[inline]` tasks (subagent
> execution per the roadmap status table; Tasks 0/5/6 are inline because they are
> preflight/e2e/gates). Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The design §5.4 stdio MCP server — `XamlMcp.Server` (net10.0, dotnet tool
`xamlmcp`) on the official `ModelContextProtocol` SDK: `list-apps`/`attach` over discovery
files (liveness + pid-reuse pruning), every agent RPC mapped 1:1 onto an MCP tool with
§8.4/§8.5 caveats in the descriptions, and `screenshot`/`open-asset` returning
`ImageContentBlock` instead of the SDK's base64-text fallback.

**Architecture:** A named-pipe JSON-RPC **client** (`AgentClient`) built on the Protocol
package's existing `FrameReader`/`FrameWriter` (the M3 `JsonRpcConnection` is server-shaped
— dispatch-handler — so the client side is new, single-flight, id-correlated). A singleton
`AgentSession` holds the currently attached client. Tool classes are thin: build the wire
request object, `CallAsync`, return the agent's result JSON verbatim (`GetRawText()`) —
except the two binary tools, which unpack into content blocks. Contract tests run against a
`FakeAgent` (a real named-pipe server reusing `JsonRpcConnection` with a scripted handler);
one live e2e drives the real server exe via the SDK's own `McpClient` over stdio against
TestHost.

**Tech Stack:** net10.0 exe, `ModelContextProtocol` **1.4.1** (stable),
`Microsoft.Extensions.Hosting` 10.x, xunit contract tests, SDK `McpClient` +
`StdioClientTransport` for the e2e.

## Global Constraints

- **Both Avalonia legs** before every commit: `dotnet test` **and**
  `dotnet test -p:AvaloniaTestVersion=12.1.0`. Server code never touches Avalonia, but the
  suite always runs both legs — capture **per-leg exit codes immediately** after each run
  (the M7 lesson: a later command resets `$LASTEXITCODE`).
- **Test naming:** `Calling_Foo_Should_Increment_Bar` style (coding-guidelines).
- **No AI signatures/trailers in commit messages — ever.** Applies to subagents.
- **ProtocolVersion stays 1** — M8 adds no wire changes; the one Protocol edit
  (`DiscoveryPaths`) is a helper move, not a contract change.
- **stdout belongs to the MCP stdio transport.** All server logging goes to stderr
  (`LogToStandardErrorThreshold = LogLevel.Trace`); a single stray `Console.WriteLine`
  corrupts the protocol stream.
- **The token is a credential** (design §9): `list-apps` output must never include `Token`
  or `PipeName`. Only `attach` consumes them, internally.
- **`_reference/mcp-csharp-sdk` is now pinned to tag `v1.4.1`** — the exact package
  version referenced. Keep it there (Avalonia-11 lesson: the clone must match the compile
  floor). Verified at that tag, 2026-07-18:
  - `AddMcpServer()` (`McpServerServiceCollectionExtensions`), `WithStdioServerTransport()`,
    `WithTools<T>()` (`McpServerBuilderExtensions`) — DI-registered tool types; instance
    tool classes are activated from the service provider (ctor injection works).
  - `[McpServerToolType]` on the class, `[McpServerTool(Name = "...")]` +
    `[Description]` on methods/params (`Server/McpServerToolAttribute.cs`).
  - Return-value conversion (`Server/AIFunctionMcpServerTool.cs` `InvokeAsync`):
    `string` → one `TextContentBlock`; `ContentBlock`/`IEnumerable<ContentBlock>` pass
    through; **anything else is JSON-text-serialized** — the design §5.4 hazard.
  - `ImageContentBlock.FromBytes(ReadOnlyMemory<byte>, string mimeType)`
    (`Protocol/ContentBlock.cs:446`).
  - Tool exceptions (`Server/McpServerImpl.cs:780`): `McpException` → `IsError` result
    **with the message**; any other exception type → message suppressed. Typed agent
    errors must therefore surface as `McpException`.
  - Client for the e2e: `McpClient.CreateAsync(clientTransport)`
    (`Client/McpClient.Methods.cs:40`) + `StdioClientTransport`.
- Agent-side facts (in-repo ground truth — mirror, don't invent):
  - Wire methods (`src/XamlMcp.Avalonia/InspectorService.cs` dispatch): `getCapabilities`,
    `getTree`, `search`, `getAncestors`, `getProps`, `setProp`, `getStyles`,
    `getResources`, `screenshot`, `pseudoClass`, `input`, `invokeAction`, `getAssets`,
    `openAsset`. Requests/results serialize with `InspectorJson.Options` (camelCase,
    null-omitting).
  - Discovery: `DiscoveryCatalog.Read(dir)` already deletes schema-invalid files;
    **liveness pruning is explicitly left to M8** (its class doc says so). The agent
    writes `ProcessStartedUtc = process.StartTime.ToUniversalTime()`
    (`Hosting/InspectorServer.cs:73`).
  - Auth flow (`Hosting/InspectorServer.cs` + `JsonRpcConnection`): first frame must be
    `authenticate {token}`; success returns `AuthenticateResult(Capabilities)`; a failed
    pre-auth frame closes the connection.
  - `NodeRef(long SnapshotId, int NodeId)`; `ScreenshotResult(Format, PixelWidth,
    PixelHeight, Scaling, byte[] Data)`; `OpenAssetResult(Uri, ContentType, Length,
    byte[] Data)`; `ObserveOptionsDto(Enabled=true, SettleMs=250, Snapshot="none",
    PixelHash)`.

## File structure

- Modify: `src/XamlMcp.Protocol/DiscoveryCatalog.cs` (add `DiscoveryPaths.ResolveDirectory`
  — new small static class in the same file or `DiscoveryPaths.cs`),
  `src/XamlMcp.Avalonia/Hosting/DiscoveryFile.cs` (delegate its `ResolveDirectory` to it)
- Create: `src/XamlMcp.Server/AgentClient.cs`, `AppCatalog.cs`, `AgentSession.cs`,
  `Tools/AppTools.cs`, `Tools/InspectionTools.cs`, `Tools/InteractionTools.cs`
- Rewrite: `src/XamlMcp.Server/Program.cs` (host wiring replaces the M5.5 stub),
  `src/XamlMcp.Server/XamlMcp.Server.csproj` (PackageReferences)
- Modify: `tests/XamlMcp.Tests/XamlMcp.Tests.csproj` (ProjectReference XamlMcp.Server +
  PackageReference ModelContextProtocol)
- Create: `tests/XamlMcp.Tests/Mcp/FakeAgent.cs`, `Mcp/AgentClientTests.cs`,
  `Mcp/AppCatalogTests.cs`, `Mcp/AgentSessionTests.cs`, `Mcp/ToolContractTests.cs`,
  `tests/XamlMcp.Tests/EndToEnd/LiveMcpTests.cs`

---

### Task 0: Preflight `[inline]`

- [x] `git tag --list m7` shows the tag; working tree clean apart from this plan.
- [x] `_reference/mcp-csharp-sdk` checked out at `v1.4.1` (done during planning —
  verify `git -C _reference/mcp-csharp-sdk describe --tags` says `v1.4.1`).
- [x] Both legs green at 298/298.
- [x] Commit this plan + roadmap row `plan written`:
  `git commit -m "docs(m8): MCP server implementation plan"`.

---

### Task 1: `AgentClient` + `FakeAgent` test infra `[subagent]`

**Files:**
- Create: `src/XamlMcp.Protocol/DiscoveryPaths.cs`, `src/XamlMcp.Server/AgentClient.cs`,
  `tests/XamlMcp.Tests/Mcp/FakeAgent.cs`, `tests/XamlMcp.Tests/Mcp/AgentClientTests.cs`
- Modify: `src/XamlMcp.Avalonia/Hosting/DiscoveryFile.cs` (`ResolveDirectory` body becomes
  `=> DiscoveryPaths.ResolveDirectory(directoryOverride);` — public surface unchanged),
  `tests/XamlMcp.Tests/XamlMcp.Tests.csproj` (add
  `<ProjectReference Include="..\..\src\XamlMcp.Server\XamlMcp.Server.csproj" />`)

**Interfaces (produced):**

```csharp
// DiscoveryPaths.cs — namespace XamlMcp.Protocol. The one directory both sides must agree
// on: explicit override → XAML_MCP_DIR env var → %LOCALAPPDATA%/XamlMcp/instances.
public static class DiscoveryPaths
{
    public static string ResolveDirectory(string? directoryOverride = null);
}

// AgentClient.cs — namespace XamlMcp.Server. One authenticated pipe session to one agent.
public sealed class AgentClient : IAsyncDisposable
{
    // Connects, authenticates with instance.Token, stores capabilities. Auth rejection or
    // connect timeout throws McpException with an actionable message.
    public static Task<AgentClient> ConnectAsync(
        DiscoveryInstanceDto instance, CancellationToken cancellationToken = default);

    public CapabilitiesDto Capabilities { get; }

    // Single-flight (SemaphoreSlim(1,1)) request/response over FrameWriter/FrameReader;
    // monotonically increasing int id; response id must match. Returns a CLONE of the
    // result element (the backing JsonDocument is disposed). Error envelopes throw
    // InspectorRpcException carrying the numeric code (cast to InspectorErrorCode — the
    // enum holds undefined values fine) and message; error.data.code is informational.
    // Transport death (IOException/EndOfStream/disposed) throws
    // AgentDisconnectedException (a small sealed exception defined in this file).
    public Task<JsonElement> CallAsync(
        string method, object? parameters, CancellationToken cancellationToken = default);
}
```

Implementation notes:
- Serialize requests with `InspectorJson.Options`:
  `{"jsonrpc":"2.0","id":N,"method":...,"params":...}` (reuse `JsonRpcRequest`? No — it
  has no writable id-as-number path; write a private request record).
- **Response frame cap is NOT `JsonRpcConnection.MaxFrameBytes`** (that is the agent's
  1 MiB *request* cap — a 2 MiB default screenshot is ~2.7 MiB as base64 and would be
  rejected). Define `AgentClient.MaxResponseFrameBytes = 16 * 1024 * 1024` with a comment
  deriving it: open-asset's server ceiling is 8 MiB raw → ~10.7 MiB base64 + envelope.
- **Connect/auth deadline**: `ConnectAsync` applies an internal 5 s deadline over both the
  pipe connect and the authenticate round-trip (`NamedPipeClientStream.ConnectAsync` can
  otherwise wait forever on a half-dead pipe); every failed connect/auth path disposes
  the stream before throwing.
- **Response envelope validation**: `jsonrpc == "2.0"`, id present and equal to the
  request id, exactly one of `result`/`error`. `FrameReader` returns `null` on clean EOF
  and throws `FramingException` on malformed/oversized frames — treat null, framing,
  `JsonException`, and invalid-envelope all as fatal: mark the client dead and throw
  `AgentDisconnectedException`.
- Per-call guard: `CancellationTokenSource.CreateLinkedTokenSource(ct)` +
  `CancelAfter(TimeSpan.FromSeconds(30))` — the agent has its own 5 s + settle budget;
  30 s means a hung agent cannot hang the MCP session forever. **Distinguish the two
  cancellation sources**: the caller's token cancelling surfaces as
  `OperationCanceledException`; the internal deadline firing throws
  `AgentTimeoutException` (sealed, defined next to `AgentDisconnectedException`).
- **A failed call must not poison the session**: acquire the semaphore with the caller's
  token and release it in `finally` **only if it was actually acquired**; a timeout or
  transport error after I/O has started leaves the stream unsynchronized, so both mark
  the client dead (`IsDead` property; subsequent calls throw
  `AgentDisconnectedException` immediately without touching the stream). Cancellation
  while still *waiting* for the semaphore does not kill the client — no I/O happened.

```csharp
// FakeAgent.cs — namespace XamlMcp.Tests.Mcp. A real pipe server reusing the Protocol's
// JsonRpcConnection with a scripted handler; mimics InspectorServer's auth contract.
public sealed class FakeAgent : IAsyncDisposable
{
    public FakeAgent(CapabilitiesDto capabilities);       // random pipe name + token
    public DiscoveryInstanceDto Instance { get; }          // pid = current process
    public void Handle(string method, Func<JsonElement?, object?> responder);
    public JsonElement? LastParams(string method);         // recorded raw params (clone)
    public void Start();                                   // accept loop like InspectorServer
}
```
- Auth handling: on `authenticate`, deserialize `AuthenticateRequest`; token match →
  `connection.IsAuthenticated = true`, return `AuthenticateResult(capabilities)`;
  mismatch → throw
  `InspectorRpcException(InspectorErrorCode.Unauthenticated, "Invalid token.")` — the
  exact code+message of `InspectorServer.HandleWithAuthAsync`
  (`Hosting/InspectorServer.cs:187`; there is no `AuthenticationFailed` member). The
  connection layer then closes the session (failed pre-auth frame), same as the real
  host.
- Like the real host, serve **one connection at a time** (`maxNumberOfServerInstances: 1`)
  — Task 2's reattach semantics depend on this being faithful.
- Unscripted method → `InspectorRpcException(InspectorErrorCode.MethodNotFound, ...)`.

**Tests (`AgentClientTests`)** — each spins up a `FakeAgent`:
1. `Connecting_With_The_Discovery_Token_Should_Yield_Capabilities`
2. `Connecting_With_A_Wrong_Token_Should_Throw_McpException` (tamper `Instance.Token`;
   the agent answers `Unauthenticated`/"Invalid token." and closes)
3. `Calling_A_Method_Should_Round_Trip_Params_And_Result` (scripted echo; assert
   `LastParams` property names are camelCase wire names)
4. `A_Typed_Agent_Error_Should_Throw_InspectorRpcException_With_Code_And_Message`
   (script `stale-snapshot`; assert code `InspectorErrorCode.StaleSnapshot` and message)
5. `Concurrent_Calls_Should_Serialize_Not_Interleave` (two parallel calls against a
   slow scripted handler; both succeed with matching ids)
6. `A_Dead_Pipe_Should_Throw_AgentDisconnectedException_On_The_Next_Call`
   (dispose the FakeAgent between calls)
7. `Connecting_To_An_Absent_Pipe_Should_Fail_Within_The_Deadline` (nonexistent pipe
   name; McpException, and it returns in well under 30 s)
8. `A_Response_Larger_Than_The_Request_Cap_Should_Still_Be_Read` (scripted ~2 MiB
   result — above `JsonRpcConnection.MaxFrameBytes`, below `MaxResponseFrameBytes`)
9. `Cancelling_While_Queued_Behind_Another_Call_Should_Not_Kill_The_Client` (slow
   scripted call + a second call cancelled while waiting; a third call still succeeds)
10. `A_Timed_Out_Call_Should_Mark_The_Client_Dead` (scripted handler that never
    responds with the internal deadline shortened via a test hook — expose
    `CallTimeout` as an init/settable property defaulting to 30 s; assert
    `AgentTimeoutException`, then `AgentDisconnectedException` on the next call)

**Steps:** failing tests → red run (both legs) → implement → green both legs → commit
`feat(server): named-pipe JSON-RPC agent client + fake-agent test infra`.

---

### Task 2: `AppCatalog` + `AgentSession` `[subagent]`

**Files:**
- Create: `src/XamlMcp.Server/AppCatalog.cs`, `src/XamlMcp.Server/AgentSession.cs`,
  `tests/XamlMcp.Tests/Mcp/AppCatalogTests.cs`, `tests/XamlMcp.Tests/Mcp/AgentSessionTests.cs`
- Modify: `src/XamlMcp.Protocol/DiscoveryCatalog.cs` (additive `ReadEntries` overload —
  see interface block below; existing `Read` behavior unchanged, existing tests stay green)

**Interfaces (produced):**

```csharp
// DiscoveryCatalog gains a path-aware overload (additive Protocol change) — the pruning
// side must delete the ACTUAL source file, not a path reconstructed from an untrusted DTO:
public readonly record struct DiscoveryEntry(string Path, DiscoveryInstanceDto Instance);
public static IReadOnlyList<DiscoveryEntry> ReadEntries(string directory);
// Read(directory) becomes a projection over ReadEntries.

// AppCatalog.cs — namespace XamlMcp.Server. Discovery listing + the liveness pruning that
// DiscoveryCatalog's doc explicitly delegates to M8.
public static class AppCatalog
{
    // DiscoveryCatalog.ReadEntries(DiscoveryPaths.ResolveDirectory(directoryOverride)),
    // then per entry:
    //  - filename stem must equal Instance.Pid (DiscoveryFile writes "<pid>.json";
    //    a mismatch is a stale/foreign file) → prune + delete;
    //  - dead pid (Process.GetProcessById throws ArgumentException) → prune + delete;
    //  - live pid whose StartTime.ToUniversalTime() differs from ProcessStartedUtc by
    //    more than 1 s → pid reuse → prune + delete (the agent recorded its own
    //    StartTime, so the values match to serialization precision on Windows; the 1 s
    //    tolerance only absorbs procfs jitter on Unix — document this);
    //  - StartTime unreadable (Win32Exception access-denied) → KEEP (cannot disprove
    //    liveness; never delete a live agent's credential);
    //  - process exited between lookup and StartTime read (InvalidOperationException)
    //    → prune + delete.
    // Deletion guard: re-read the file immediately before deleting and only delete if
    // it still parses to the same Pid+Token (an agent rewrite only changes
    // MainWindowTitle; a pid-generation replacement writes a new token and must not be
    // deleted). Delete failures are best-effort ignored, same as DiscoveryCatalog.
    public static IReadOnlyList<DiscoveryInstanceDto> ListLive(string? directoryOverride = null);
}

// AgentSession.cs — namespace XamlMcp.Server. The one attached-app handle (design §5.4).
// ALL state transitions run under one async gate (SemaphoreSlim(1,1)) — the MCP SDK can
// dispatch tool calls concurrently with attach.
public sealed class AgentSession : IAsyncDisposable
{
    public AgentSession(string? directoryOverride = null);  // tests pass a temp dir
    public string? DirectoryOverride { get; }
    public AgentClient? Current { get; }

    // Under the gate: find pid in ListLive (unknown pid → McpException naming
    // list-apps), then DISPOSE the current client FIRST — the agent serves one pipe
    // connection at a time (InspectorServer maxNumberOfServerInstances: 1), so
    // connect-before-dispose deadlocks on a same-pid reattach. Then connect, gate on
    // ProtocolInfo.DescribeMismatch(caps.ProtocolVersion) — mismatch disposes the new
    // client and throws McpException(mismatch message) — then publish. A failed attach
    // leaves the session detached (documented; the next call says not-attached).
    public Task<CapabilitiesDto> AttachAsync(int pid, CancellationToken cancellationToken = default);

    // Current or McpException("not-attached: call attach first; list-apps shows running apps.")
    public AgentClient Require();

    // Detach only if `client` is still the published one — the failure path of a tool
    // call that raced a reattach must not dispose the replacement.
    public ValueTask DetachIfCurrentAsync(AgentClient client);

    public ValueTask DetachAsync();   // unconditional; dispose + null Current; idempotent
}
```

**Tests:**
- `AppCatalogTests` (temp discovery dir, files written with `InspectorJson`):
  1. `A_Dead_Pid_Entry_Should_Be_Pruned_And_Its_File_Deleted` (pid from a spawned+exited
     `dotnet --version` process — cross-platform, not `cmd`)
  2. `A_Live_Entry_With_Matching_Start_Time_Should_Be_Listed` (current process pid +
     its real `StartTime.ToUniversalTime()`)
  3. `A_Reused_Pid_With_A_Different_Start_Time_Should_Be_Pruned` (current pid,
     `ProcessStartedUtc` shifted by -1 h)
  4. `A_File_Whose_Name_Does_Not_Match_Its_Pid_Should_Be_Pruned` (live-pid DTO saved as
     `999999.json`)
  5. `Pruning_Should_Not_Delete_A_File_Replaced_By_A_New_Token` (exercise the re-read
     guard: write a dead-pid file, replace its content with a live entry under the same
     path via the test's own hook between listing and delete if the implementation
     allows; if not directly injectable, cover the guard at the unit level — the
     delete-guard helper takes (path, expected pid, expected token))
- `AgentSessionTests` (FakeAgent + its discovery file in a temp dir):
  6. `Attaching_To_A_Listed_Pid_Should_Connect_And_Report_Capabilities`
  7. `Attaching_To_An_Unknown_Pid_Should_Throw_With_ListApps_Guidance`
  8. `A_Protocol_Version_Mismatch_Should_Detach_And_Throw_The_Mismatch_Message`
     (FakeAgent capabilities with `ProtocolVersion: 999`; assert message matches
     `ProtocolInfo.DescribeMismatch(999)` and `Current` is null)
  9. `Reattaching_To_The_Same_Pid_Should_Replace_The_Client_Without_Deadlock`
     (same FakeAgent, two `AttachAsync` calls — passes only with dispose-before-connect)
  10. `Reattaching_Should_Replace_The_Previous_Client` (two FakeAgents)
  11. `Require_Without_Attach_Should_Throw_Not_Attached`
  12. `DetachIfCurrent_With_A_Stale_Client_Should_Not_Detach_The_Replacement`

**Steps:** failing tests → red → implement → green both legs → commit
`feat(server): discovery liveness pruning + attach session`.

---

### Task 3: MCP host + app/read-only tools `[subagent]`

**Files:**
- Rewrite: `src/XamlMcp.Server/Program.cs`, `src/XamlMcp.Server/XamlMcp.Server.csproj`
- Create: `src/XamlMcp.Server/Tools/AppTools.cs`, `src/XamlMcp.Server/Tools/InspectionTools.cs`,
  `tests/XamlMcp.Tests/Mcp/ToolContractTests.cs`

**csproj additions:**
```xml
<PackageReference Include="ModelContextProtocol" Version="1.4.1" />
<PackageReference Include="Microsoft.Extensions.Hosting" Version="10.0.0" />
```
(Use the latest 10.0.x Hosting patch that restores.)

**Program.cs:**
```csharp
var builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services.AddSingleton<AgentSession>();
builder.Services
    .AddMcpServer(o => o.ServerInfo = new() { Name = "XamlMcp", Version = serverVersion })
    .WithStdioServerTransport()
    .WithTools<AppTools>()
    .WithTools<InspectionTools>()
    .WithTools<InteractionTools>();
await builder.Build().RunAsync();
```
where `serverVersion` is the exe's `AssemblyInformationalVersionAttribute` value (same
pattern as `InspectorService.BuildCapabilities`). Verify the exact server-info option
shape (`McpServerOptions.ServerInfo`, `Implementation` record) in the v1.4.1 clone
before writing — do not trust this sketch's property names.

**Shared plumbing (internal static `ToolCall` helper class in `Tools/`):**
```csharp
// The element-returning CORE — all error translation lives here exactly once, because the
// binary tools (screenshot/open-asset, Task 4) need the JsonElement, not a string, and
// must get identical typed-error/detach behavior. The string form wraps it.
internal static async Task<JsonElement> CallElementAsync(
    AgentSession session, string method, object? parameters, CancellationToken ct)
{
    var client = session.Require();
    try
    {
        return await client.CallAsync(method, parameters, ct);
    }
    catch (InspectorRpcException ex)
    {
        // InspectorErrorCodeNames.Name gives the kebab wire name for defined codes.
        throw new McpException($"{InspectorErrorCodeNames.Name(ex.Code)}: {ex.Message}");
    }
    catch (AgentTimeoutException)
    {
        // The stream is unsynchronized; this client is dead. Detach only if it is still
        // the current one (a concurrent reattach must not lose its replacement).
        await session.DetachIfCurrentAsync(client);
        throw new McpException(
            "agent-timeout: the app did not answer in time; the session was detached — list-apps + attach again.");
    }
    catch (AgentDisconnectedException)
    {
        await session.DetachIfCurrentAsync(client);
        throw new McpException(
            "agent-disconnected: the app closed or the pipe died; list-apps + attach again.");
    }
}

internal static async Task<string> CallAsync(
    AgentSession session, string method, object? parameters, CancellationToken ct)
    => (await CallElementAsync(session, method, parameters, ct)).GetRawText();
```
Deserialization of a typed result inside a tool (`ScreenshotResult`, `OpenAssetResult`)
that fails (`JsonException`) → `McpException("internal error: malformed agent result
(<type>)")` — never a raw exception whose message the SDK suppresses.

**AppTools** (`[McpServerToolType]`, ctor takes `AgentSession`):
- `list-apps` — no params; returns `InspectorJson`-serialized
  `{ apps: [{pid, processName, mainWindowTitle, frameworkId, frameworkVersion, startedUtc}] }`
  from `AppCatalog.ListLive(session.DirectoryOverride)`. **Token/PipeName never leave the
  process.** Description: "run this first; attach requires a pid from here".
- `attach` — `int pid`; returns serialized `CapabilitiesDto` (product, versions, tool
  flags) so the model knows what is available. Description mentions per-tool capability
  flags gating.

**InspectionTools** (ctor takes `AgentSession`) — thin passthroughs; every tool parameter
mirrors its request DTO property (same camelCase name, same default, `[Description]` on
each). Node-scoped tools take `long snapshotId, int nodeId` and build
`new NodeRef(snapshotId, nodeId)`:
- `tree` → `getTree` (mirror `TreeRequest` — read `src/XamlMcp.Protocol/TreeDtos.cs`)
- `search` → `search` (mirror `SearchRequest`)
- `ancestors` → `getAncestors` (`NodeRef`)
- `props` → `getProps` (`PropsRequest`: ref + filter)
- `styles` → `getStyles` (`NodeRef`)
- `resources` → `getResources` (mirror `ResourcesRequest`)
- `assets` → `getAssets` (no params)

Tool descriptions carry the §6/§8 caveats verbatim where they apply: node refs come from
`tree`/`search` and **any snapshot-minting call invalidates all earlier refs**
(`stale-snapshot` → re-query); `styles` may be capability-gated off (check attach output).

**Contract tests (`ToolContractTests`)** — construct tool classes directly with an
`AgentSession` attached to a `FakeAgent`:
1. `ListApps_Should_Report_Exactly_The_Sanitized_Property_Set` (parse the output JSON;
   assert each app object's property names are exactly
   `{pid, processName, mainWindowTitle, frameworkId, frameworkVersion, startedUtc}`,
   **and** that the actual token and pipe-name *values* from the discovery file appear
   nowhere in the output string — substring checks on key names alone prove nothing)
2. `Attach_Should_Return_The_Capability_Flags`
3. `Tree_Should_Send_The_Wire_Request_And_Return_The_Result_Verbatim` (FakeAgent
   `LastParams("getTree")` matches DTO wire names; returned string is the scripted JSON)
4. `A_Node_Scoped_Tool_Should_Build_The_Ref_From_SnapshotId_And_NodeId` (props;
   assert `ref.snapshotId`/`ref.nodeId` in `LastParams`)
5. `A_Typed_Agent_Error_Should_Surface_As_McpException_With_The_Code_Name`
   (scripted stale-snapshot on `getProps`; `Assert.Throws<McpException>` message starts
   `stale-snapshot:`)
6. `A_Dead_Agent_Should_Detach_And_Report_Agent_Disconnected`
7. `Calling_Before_Attach_Should_Report_Not_Attached`

Also assert once (test 8, `The_Server_Should_Expose_Exactly_The_Design_Tool_Surface`):
reflection over the three tool classes finds exactly the 15 design tool names
(`list-apps attach tree search ancestors props set-prop styles resources pseudo-class
screenshot input action assets open-asset`) — Task 4 adds the missing ones, so write
this test in Task 4 if it cannot pass earlier (it lists InteractionTools members).
Keep it in Task 4.

**Steps:** failing tests → red → implement (verify every SDK name against the v1.4.1
clone, not memory) → green both legs → Release build clean → commit
`feat(server): MCP stdio host, list-apps/attach, read-only tool surface`.

---

### Task 4: Binary + mutating tools `[subagent]`

**Files:**
- Create: `src/XamlMcp.Server/Tools/InteractionTools.cs`
- Modify: `src/XamlMcp.Server/Tools/InspectionTools.cs` (screenshot + open-asset live here
  or in a shared partial — implementer's choice, but tool names are fixed),
  `tests/XamlMcp.Tests/Mcp/ToolContractTests.cs` (extend)

**`screenshot`** — params mirror `ScreenshotRequest` (`snapshotId?`/`nodeId?` →
`Ref` when **both** given; exactly one of them supplied →
`McpException("invalid-query: snapshotId and nodeId must be supplied together")`, never a
silent fall-back to the app root; `background?`, `maxBytes?`). The same both-or-neither
guard applies to every tool with an optional ref. Calls `screenshot` via
`CallElementAsync`, deserializes `ScreenshotResult`, returns `IEnumerable<ContentBlock>`:
```csharp
return new ContentBlock[]
{
    ImageContentBlock.FromBytes(result.Data, "image/png"),
    new TextContentBlock { Text = JsonSerializer.Serialize(
        new { result.Format, result.PixelWidth, result.PixelHeight, result.Scaling },
        InspectorJson.Options) },
};
```
(The SDK passes `IEnumerable<ContentBlock>` through untouched — design §5.4: without this
the PNG would reach the model as base64 *text*.)

**`open-asset`** — params mirror `OpenAssetRequest` (`uri`, `maxBytes?`). Via
`CallElementAsync`; deserializes `OpenAssetResult`; content-type switch (parse the media
type case-insensitively, strip `;`-parameters like charset):
- `image/*` → `ImageContentBlock.FromBytes(data, contentType)` + metadata text block
  (uri, contentType, length)
- `text/*`, `application/json`, `application/xml`, **and any `+xml`/`+json` suffix**
  (`application/xaml+xml` is what `AssetService`'s table emits for `.axaml`/`.xaml` — the
  single most inspectable asset kind must not fall through to base64) →
  `TextContentBlock` with the UTF-8 decoded content + metadata text block
- anything else → `TextContentBlock` with
  `{ uri, contentType, length, encoding: "base64", data: Convert.ToBase64String(...) }`

**InteractionTools** — the four mutating tools; each takes the observe quartet
`bool observe = true, int settleMs = 250, string snapshot = "none", bool pixelHash = false`
mapped to `ObserveOptionsDto`, plus its own params:
- `set-prop` → `setProp`: `long snapshotId, int nodeId, string name, string? owner`,
  value as `string? value, string valueKind = "string", bool unset = false` → build the
  `ValueDto` wire shape (read `src/XamlMcp.Protocol/ValueDto.cs` and mirror; `unset:true`
  wins over value).
- `pseudo-class` → `pseudoClass`: mirror `PseudoClassRequest`.
- `input` → `input`: mirror `InputRequest` (kind, x/y, button, clickCount, deltas, key,
  direction, text, modifiers, mechanism).
- `action` → `invokeAction`: mirror `ActionRequest` (pattern, args…).

**Tool descriptions are a deliverable, not decoration** (roadmap M8 exit + M7 ledger
note). They must include:
- Observe latency: "each call waits `settleMs` (default 250 ms) to observe effects; pass
  `settleMs: 0` or `observe: false` for rapid sequences".
- Snapshot minting: "`snapshot != \"none\"` returns a fresh scoped snapshot and
  **invalidates every previously issued nodeId**".
- `input`: raw mechanism attributes to the TopLevel, not the leaf node; `routed` (default)
  reports the ref'd node.
- Mutating tools: `outcome-indeterminate` means the mutation may still have applied —
  re-query before trusting state (§4).

**Contract tests (extend `ToolContractTests`):**
9. `Screenshot_Should_Return_An_Image_Content_Block_Not_Text` (scripted PNG bytes;
   assert first block is `ImageContentBlock` with `MimeType == "image/png"` and
   `DecodedData` round-trips the bytes)
10. `OpenAsset_Should_Return_Image_Text_Or_Base64_By_Content_Type` (four scripted calls:
    `image/png`, `text/plain`, **`application/xaml+xml` decodes as text**, and
    `application/octet-stream` falls back to base64)
11. `SetProp_Should_Build_The_ValueDto_Wire_Shape` (assert `LastParams("setProp")`
    has `value.kind`/`value.text`; and `unset:true` sends the unset kind)
12. `Input_Should_Forward_Observe_Options` (assert `observe.settleMs` etc. in params;
    and that omitting them sends observe with defaults — or omits the field — matching
    `InspectorService.RunObserved`'s "null means defaults" contract: **omit `Observe`
    entirely when the caller passed all defaults**)
13. `The_Server_Should_Expose_Exactly_The_Design_Tool_Surface` (the 15 names, via the
    `McpServerTool` attributes on the three classes)
14. `Every_Mutating_Tool_Description_Should_Carry_The_Section_Caveats` (reflection over
    `[Description]` texts: every mutating tool mentions "settleMs" (latency guidance)
    and "outcome-indeterminate" (re-query rule); tools with a `snapshot` param state
    that a non-none snapshot **invalidates previously issued node ids**; `input`'s
    mentions the raw-mechanism TopLevel attribution; `screenshot`'s carries the §8.4
    caveats (native/GPU content and popups may not appear; capture is local-origin))
15. `Screenshot_With_A_Partial_Ref_Should_Report_Invalid_Query` (only `snapshotId` /
    only `nodeId` → McpException starting `invalid-query:`)
16. `A_Typed_Agent_Error_On_A_Binary_Tool_Should_Surface_As_McpException` (scripted
    `too-large` on `screenshot` — proves the binary path shares `CallElementAsync`'s
    translation; and a malformed `ScreenshotResult` JSON → the "malformed agent result"
    McpException, not a raw JsonException)

**Steps:** failing tests → red → implement → green both legs → Release clean → commit
`feat(server): screenshot/open-asset content blocks + mutating tools with observe`.

---

### Task 5: Live MCP e2e `[inline]`

**Files:**
- Create: `tests/XamlMcp.Tests/EndToEnd/LiveMcpTests.cs`
- Modify: `tests/XamlMcp.Tests/XamlMcp.Tests.csproj` (PackageReference
  `ModelContextProtocol` 1.4.1 for the client types — the ProjectReference to the server
  already flows its build output)

One test, mirroring `LiveAttachTests`' process discipline (kill children in `finally`):

`A_Real_Mcp_Client_Should_Drive_TestHost_Through_The_Server` — the roadmap exit
criterion is "lists and calls **every** tool", so the drive is a full 15-tool matrix:
1. Temp discovery dir; spawn TestHost (`--headless`, `XAML_MCP=1`, `XAML_MCP_DIR=dir`).
2. `StdioClientTransport` launching `dotnet <path-to-XamlMcp.Server.dll>` with
   `XAML_MCP_DIR=dir` in its environment; `await McpClient.CreateAsync(transport)`.
3. `ListToolsAsync` → exactly the 15 tool names.
4. `list-apps` → TestHost's pid present; **neither the token value nor the pipe-name
   value** (read them from the discovery file) appears in the returned text.
5. `attach(pid)` → capabilities text mentions `"avalonia"`.
6. `tree` → contains `incrementButton`; parse `snapshotId` + node ids from the text.
7. `search` (name query `counterText`) → finds the node.
8. `ancestors` on `counterText` → contains `Window`.
9. `props` on `counterText` → has a `Text` row. `styles` on it → non-error (or the
   typed capability message if gated — assert one of the two, not silence).
   `resources` (app scope) → non-error.
10. `set-prop` `counterText.Text = "mcp-e2e"` (`settleMs: 0`) → `props` reads it back.
11. `pseudo-class` `:pointerover` on `incrementButton` on, then off (`settleMs: 0`) →
    non-error.
12. `screenshot` → a content item of type image, mime `image/png`, base64 payload
    starts with the PNG magic once decoded.
13. `input` click on `incrementButton` (`settleMs: 0`) → `props` on `counterText`
    shows `"1"` — **run the input/counter steps before step 10 or re-`tree` after any
    snapshot-minting call** (drive order must respect §6 ref invalidation; all calls
    here use `snapshot: "none"`, so refs stay valid — note it and keep it true).
14. `action` pattern `command` on `commandButton` (`settleMs: 0`) → `props` on
    `commandStatus` shows `ran:42`.
15. `assets` → contains `avares://TestHost/Assets/sample.txt`; `open-asset` on it →
    text content `xamlmcp-test-asset`.
16. Graceful: dispose client (server exits when stdin closes), kill TestHost in
    `finally`.

Run both legs; commit `test(server): live MCP stdio e2e through the real server exe`.

---

### Task 6: Gates + closeout `[inline]`

- [x] Both legs green; `dotnet build -c Release` clean (TreatWarningsAsErrors).
- [x] **verify gate:** live drive of the real surface per the repo verify skill, adapted
  to M8's surface — the MCP server itself: scratchpad MCP client (or `claude mcp add` a
  scratch registration) against a real TestHost; exercise list-apps → attach → tree →
  screenshot (confirm the image block renders) → input/action with digest → open-asset;
  probe: attach to a dead pid, call a tool before attach, kill TestHost mid-session and
  observe `agent-disconnected` + re-attach. (17-probe drive PASS — incl. partial-ref
  invalid-query, stale ref, invalid valueKind, pruning after kill, same-pid reattach.)
- [x] `dotnet pack src/XamlMcp.Server -c Release` — the dotnet-tool package packs.
- [x] Review gates on `git diff m7..HEAD`: `/code-review` (opus adversarial subagent) +
  `/codex-review`; triage in this file (fixed, or rejected with reasons).
- [x] Closeout commit: roadmap row `done (date)`, plan boxes checked, ledger updated;
  tag `m8`.

## Plan review triage (codex on d2aeddb, pre-execution)

Codex verdict FAIL — 2 BLOCKER / 5 HIGH / 5 MEDIUM; all 12 verified against the repo and
folded into the tasks above before any execution:

1. **BLOCKER — nonexistent `InspectorErrorCode.AuthenticationFailed`**: confirmed; the
   enum has `Unauthenticated = 1009` and `InspectorServer.cs:187` throws it with
   "Invalid token." → Task 1 FakeAgent spec corrected.
2. **BLOCKER — reattach deadlock + unsynchronized session**: confirmed
   (`maxNumberOfServerInstances: 1`, one served session at a time) → AgentSession now
   specifies an async gate, dispose-before-connect, `DetachIfCurrentAsync`, and
   same-pid-reattach/stale-detach tests.
3. **HIGH — 1 MiB client frame cap rejects valid 2 MiB screenshots**: confirmed via DTO
   defaults → dedicated `MaxResponseFrameBytes = 16 MiB` (derived from open-asset's
   8 MiB server ceiling as base64) + over-1-MiB read test.
4. **HIGH — binary tools bypass the error helper**: accepted → `CallElementAsync` core;
   string form wraps it; binary-tool error tests added (test 16).
5. **HIGH — connect/cancel/malformed-response gaps**: accepted → connect/auth deadline,
   envelope validation, EOF/framing/JSON fatality, acquired-only semaphore release,
   caller-cancel vs internal-timeout distinction, timeout-detaches-session; tests 7–10.
6. **HIGH — pruning lacks file identity for safe deletion**: accepted →
   `DiscoveryCatalog.ReadEntries` (path-aware, additive), filename-pid check,
   re-read Pid+Token guard before delete, tolerance tightened 5 s → 1 s with the
   platform rationale documented.
7. **HIGH — e2e missed the "every tool" exit criterion**: accepted → Task 5 is now a
   full 15-tool matrix.
8. **MEDIUM — description tests under-enforce §8.4/§8.5**: accepted → test 14 extended
   (outcome-indeterminate, snapshot invalidation, screenshot caveats).
9. **MEDIUM — partial screenshot ref silently retargets**: accepted → both-or-neither
   guard + test 15.
10. **MEDIUM — `application/xaml+xml` fell to base64**: confirmed against
    `AssetService`'s table → `+xml`/`+json` suffixes decode as text + `.axaml` test.
11. **MEDIUM — weak secret tests / credential-bearing listing**: accepted → exact
    property-set assertion + secret-value absence in contract test 1 and e2e step 4.
    `ListLive` keeps returning full DTOs (AttachAsync needs the token) but only
    `AppTools` serializes outward, through an explicit allowlist.
12. **MEDIUM — Windows-only dead-process test**: accepted → `dotnet --version`.

## Review triage (m7..HEAD)

Gates: opus whole-milestone review NOT READY (2 Important, 9 recorded per-task minors all
triaged DEFER); codex FAIL (2 HIGH / 4 MEDIUM). Consolidated — 6 fixed
(red tests 48f5582 + fixes d67eb6b, re-review READY), 1 rejected with reason:

**Fixed:**
1. (opus Important / codex MEDIUM) Connect-timeout `McpException` interpolated
   `instance.PipeName` — the one reachable credential-class leak. Now pid-only; test
   asserts neither pipe-name nor token appears in attach-failure errors.
2. (opus Important) Client `NamedPipeClientStream` lacked `PipeOptions.CurrentUserOnly` —
   the client is the side that transmits the token; the flag closes the pipe-name squat
   race (design §9 mandates it everywhere; the server already set it).
3. (codex MEDIUM) Malformed authenticate result: `JsonException` escaped un-sanitized and
   null `capabilities` NRE'd later in AgentSession → both now
   `McpException("Agent handshake returned a malformed result.")` with the stream
   disposed.
4. (codex MEDIUM) `ScreenshotResult.Data` / `OpenAssetResult.ContentType|Data` null →
   NRE (SDK-suppressed) instead of the promised malformed-result error →
   `DeserializeResult` gained a validity hook; both binary tools validate.
5. (codex MEDIUM) `AgentSession.DisposeAsync` disposed the gate while operations could
   still be queued (release-after-dispose) → gate is no longer disposed (same rationale
   as AgentClient), `_disposed` under the gate, post-dispose attach →
   `McpException("The server is shutting down.")`.
6. (codex HIGH, resolved as contract clarification) "Failed attach leaves the session
   detached" contradicted the code preserving the attachment on an unknown-pid lookup.
   Resolved contract: lookup failure PRESERVES the attachment (a typo'd pid must not
   cost the session); failures after the previous client is disposed leave it detached.
   XML doc updated; both phases pinned by tests.

**Rejected with reason:**
- (codex HIGH) "Tool calls obtain the client without the session gate — a concurrent
  attach can let a mutation modify the wrong process." A racing call uses the client
  that was current when it started; `AttachAsync` disposes that client FIRST, so the
  call either completes against the app its refs belong to (indistinguishable from the
  attach arriving a moment later — MCP requests are logically concurrent and unordered)
  or dies with the typed `agent-disconnected` error. It can never reach the new app
  with the old app's refs, because refs resolve inside the old app's snapshot registry.
  The opus reviewer probed the same seam and cleared it; serializing every tool call
  through the session gate would instead head-of-line-block reads behind attach.

**Per-task review minors deferred to M9** (all triaged DEFER by the final reviewer):
FakeAgent CurrentUserOnly omission (test-only); hang-test thread leak (test-only);
pessimistic `ioStarted` (accepted safety bias); `_current` non-volatile read (atomic,
self-healing); Win32Exception KEEP branch untested (correct by inspection);
`DeleteIfUnchanged` public (test seam); `mainWindowTitle` key omitted when null
(WhenWritingNull); `BuildValue` accepts numeric/`unset`/`complex` ValueKind strings
(agent validates; add `Enum.IsDefined` in M9); `ParseMediaType` NRE on null contentType
(agent always sets it).

Final state: 347/347 both legs, Release clean, live 17-probe verify drive PASS,
`XamlMcp.Server` packs as dotnet tool `xamlmcp`.
