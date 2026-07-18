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
- `FrameReader` needs a max-frame callback: post-auth cap is
  `JsonRpcConnection.MaxFrameBytes`; pre-auth (`authenticate` itself) the agent's replies
  are small — one reader with the post-auth cap is fine (the cap protects the reader, and
  the client trusts its agent's sizes).
- Per-call guard: `CancellationTokenSource.CreateLinkedTokenSource(ct)` +
  `CancelAfter(TimeSpan.FromSeconds(30))` — the agent has its own 5 s + settle budget;
  30 s means a hung agent cannot hang the MCP session forever. On timeout throw
  `McpException("agent-timeout: ...")`.
- **A failed call must not poison the session**: the semaphore releases in `finally`; a
  timeout mid-read leaves the stream unsynchronized, so a timeout/transport error also
  marks the client dead (subsequent calls throw `AgentDisconnectedException` immediately).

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
  `InspectorRpcException(InspectorErrorCode.AuthenticationFailed, ...)` (read the real
  `InspectorServer.HandleWithAuthAsync` and mirror its behavior/codes exactly).
- Unscripted method → `InspectorRpcException(InspectorErrorCode.MethodNotFound, ...)`.

**Tests (`AgentClientTests`)** — each spins up a `FakeAgent`:
1. `Connecting_With_The_Discovery_Token_Should_Yield_Capabilities`
2. `Connecting_With_A_Wrong_Token_Should_Throw_McpException` (tamper `Instance.Token`)
3. `Calling_A_Method_Should_Round_Trip_Params_And_Result` (scripted echo; assert
   `LastParams` property names are camelCase wire names)
4. `A_Typed_Agent_Error_Should_Throw_InspectorRpcException_With_Code_And_Message`
   (script `stale-snapshot`; assert code `InspectorErrorCode.StaleSnapshot` and message)
5. `Concurrent_Calls_Should_Serialize_Not_Interleave` (two parallel calls against a
   slow scripted handler; both succeed with matching ids)
6. `A_Dead_Pipe_Should_Throw_AgentDisconnectedException_On_The_Next_Call`
   (dispose the FakeAgent between calls)

**Steps:** failing tests → red run (both legs) → implement → green both legs → commit
`feat(server): named-pipe JSON-RPC agent client + fake-agent test infra`.

---

### Task 2: `AppCatalog` + `AgentSession` `[subagent]`

**Files:**
- Create: `src/XamlMcp.Server/AppCatalog.cs`, `src/XamlMcp.Server/AgentSession.cs`,
  `tests/XamlMcp.Tests/Mcp/AppCatalogTests.cs`, `tests/XamlMcp.Tests/Mcp/AgentSessionTests.cs`

**Interfaces (produced):**

```csharp
// AppCatalog.cs — namespace XamlMcp.Server. Discovery listing + the liveness pruning that
// DiscoveryCatalog's doc explicitly delegates to M8.
public static class AppCatalog
{
    // DiscoveryCatalog.Read(DiscoveryPaths.ResolveDirectory(directoryOverride)), then per
    // entry: dead pid (Process.GetProcessById throws ArgumentException) → prune + delete
    // file; live pid whose StartTime.ToUniversalTime() differs from ProcessStartedUtc by
    // more than 5 s → pid reuse → prune + delete; StartTime unreadable
    // (Win32Exception access-denied) → KEEP (cannot disprove liveness; never delete a
    // live agent's credential); process exited between lookup and StartTime read
    // (InvalidOperationException) → prune + delete.
    public static IReadOnlyList<DiscoveryInstanceDto> ListLive(string? directoryOverride = null);
}

// AgentSession.cs — namespace XamlMcp.Server. The one attached-app handle (design §5.4).
public sealed class AgentSession : IAsyncDisposable
{
    public AgentSession(string? directoryOverride = null);  // tests pass a temp dir
    public string? DirectoryOverride { get; }
    public AgentClient? Current { get; }

    // Finds pid in ListLive (unknown pid → McpException naming list-apps), connects,
    // gates on ProtocolInfo.DescribeMismatch(caps.ProtocolVersion) — mismatch disposes
    // the client and throws McpException(mismatch message) — then replaces (and
    // disposes) any previous client.
    public Task<CapabilitiesDto> AttachAsync(int pid, CancellationToken cancellationToken = default);

    // Current or McpException("not-attached: call attach first; list-apps shows running apps.")
    public AgentClient Require();

    public ValueTask DetachAsync();   // dispose + null Current; idempotent
}
```

**Tests:**
- `AppCatalogTests` (temp discovery dir, files written with `InspectorJson`):
  1. `A_Dead_Pid_Entry_Should_Be_Pruned_And_Its_File_Deleted` (pid from a spawned+exited
     `cmd /c exit` process)
  2. `A_Live_Entry_With_Matching_Start_Time_Should_Be_Listed` (current process pid +
     its real `StartTime.ToUniversalTime()`)
  3. `A_Reused_Pid_With_A_Different_Start_Time_Should_Be_Pruned` (current pid,
     `ProcessStartedUtc` shifted by -1 h)
- `AgentSessionTests` (FakeAgent + its discovery file in a temp dir):
  4. `Attaching_To_A_Listed_Pid_Should_Connect_And_Report_Capabilities`
  5. `Attaching_To_An_Unknown_Pid_Should_Throw_With_ListApps_Guidance`
  6. `A_Protocol_Version_Mismatch_Should_Detach_And_Throw_The_Mismatch_Message`
     (FakeAgent capabilities with `ProtocolVersion: 999`; assert message matches
     `ProtocolInfo.DescribeMismatch(999)` and `Current` is null)
  7. `Reattaching_Should_Replace_The_Previous_Client`
  8. `Require_Without_Attach_Should_Throw_Not_Attached`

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
// The passthrough core every JSON tool uses: agent result verbatim, typed errors become
// McpException (the only exception type whose message reaches the model), transport
// death detaches the session so the next call gives the clean not-attached guidance.
internal static async Task<string> CallAsync(
    AgentSession session, string method, object? parameters, CancellationToken ct)
{
    try
    {
        var result = await session.Require().CallAsync(method, parameters, ct);
        return result.GetRawText();
    }
    catch (InspectorRpcException ex)
    {
        // InspectorErrorCodeNames.Name gives the kebab wire name for defined codes.
        throw new McpException($"{InspectorErrorCodeNames.Name(ex.Code)}: {ex.Message}");
    }
    catch (AgentDisconnectedException)
    {
        await session.DetachAsync();
        throw new McpException(
            "agent-disconnected: the app closed or the pipe died; list-apps + attach again.");
    }
}
```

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
1. `ListApps_Should_Report_Live_Apps_Without_Secrets` (serialize output, assert no
   `token`/`pipeName` substrings)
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

**`screenshot`** — params mirror `ScreenshotRequest` (`snapshotId?/nodeId?` →
`Ref` when both given, `background?`, `maxBytes?`). Calls `screenshot`, deserializes
`ScreenshotResult`, returns `IEnumerable<ContentBlock>`:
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

**`open-asset`** — params mirror `OpenAssetRequest` (`uri`, `maxBytes?`). Deserializes
`OpenAssetResult`; content-type switch:
- `image/*` → `ImageContentBlock.FromBytes(data, contentType)` + metadata text block
  (uri, contentType, length)
- `text/*`, `application/json`, `application/xml` → `TextContentBlock` with the UTF-8
  decoded content + metadata text block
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
10. `OpenAsset_Should_Return_Image_Text_Or_Base64_By_Content_Type` (three scripted calls)
11. `SetProp_Should_Build_The_ValueDto_Wire_Shape` (assert `LastParams("setProp")`
    has `value.kind`/`value.text`; and `unset:true` sends the unset kind)
12. `Input_Should_Forward_Observe_Options` (assert `observe.settleMs` etc. in params;
    and that omitting them sends observe with defaults — or omits the field — matching
    `InspectorService.RunObserved`'s "null means defaults" contract: **omit `Observe`
    entirely when the caller passed all defaults**)
13. `The_Server_Should_Expose_Exactly_The_Design_Tool_Surface` (the 15 names, via the
    `McpServerTool` attributes on the three classes)
14. `Every_Mutating_Tool_Description_Should_Carry_The_Latency_Guidance` (reflection over
    `[Description]` texts: contains "settleMs"; `input`'s mentions TopLevel attribution)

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

`A_Real_Mcp_Client_Should_Drive_TestHost_Through_The_Server`:
1. Temp discovery dir; spawn TestHost (`--headless`, `XAML_MCP=1`, `XAML_MCP_DIR=dir`).
2. `StdioClientTransport` launching `dotnet <path-to-XamlMcp.Server.dll>` with
   `XAML_MCP_DIR=dir` in its environment; `await McpClient.CreateAsync(transport)`.
3. `ListToolsAsync` → exactly the 15 tool names.
4. `list-apps` → TestHost's pid present; **no token in the returned text**.
5. `attach(pid)` → capabilities text mentions `"avalonia"`.
6. `tree` → contains `incrementButton`; parse `snapshotId` + node ids from the text.
7. `screenshot` → a content item of type image, mime `image/png`, base64 payload starts
   with the PNG magic once decoded.
8. `input` click on `incrementButton` (`settleMs: 0`) → `props` on `counterText` shows
   `"1"`.
9. Graceful: dispose client (server exits when stdin closes), kill TestHost in `finally`.

Run both legs; commit `test(server): live MCP stdio e2e through the real server exe`.

---

### Task 6: Gates + closeout `[inline]`

- [ ] Both legs green; `dotnet build -c Release` clean (TreatWarningsAsErrors).
- [ ] **verify gate:** live drive of the real surface per the repo verify skill, adapted
  to M8's surface — the MCP server itself: scratchpad MCP client (or `claude mcp add` a
  scratch registration) against a real TestHost; exercise list-apps → attach → tree →
  screenshot (confirm the image block renders) → input/action with digest → open-asset;
  probe: attach to a dead pid, call a tool before attach, kill TestHost mid-session and
  observe `agent-disconnected` + re-attach.
- [ ] `dotnet pack src/XamlMcp.Server -c Release` — the dotnet-tool package packs.
- [ ] Review gates on `git diff m7..HEAD`: `/code-review` (opus adversarial subagent) +
  `/codex-review`; triage in this file (fixed, or rejected with reasons).
- [ ] Closeout commit: roadmap row `done (date)`, plan boxes checked, ledger updated;
  tag `m8`.

## Review triage (m7..HEAD)

(filled at the gate)
