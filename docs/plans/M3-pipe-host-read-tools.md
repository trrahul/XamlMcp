# M3 — Pipe host, auth, discovery, dispatch; tree/search/ancestors: Implementation Plan
> Historical record - written before the M5.5 rename to XamlMcp; names herein are pre-rename.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A live agent: named-pipe JSON-RPC host with mandatory token handshake, discovery-file
lifecycle, serialized UI dispatch with timeout/abort semantics (§4), the popup registry (§8.5),
and the first three read-only tools — `getTree`/`search`/`getAncestors` — under the §6 identity
model, plus `tests/TestHost` and a live out-of-process attach test.

**Architecture:** Everything UI-touching flows through one `UiDispatcher` (serialized,
timeout+abort → `app-unresponsive`/`outcome-indeterminate`). `NodeRegistry` implements §6
(`ConditionalWeakTable` ids + per-snapshot weak dictionary). `TreeService` walks visual/logical
trees from an injectable `IRootsProvider` (headless tests inject roots; the real provider is
desktop-lifetime windows ∪ popup registry). `InspectorService` maps JSON-RPC methods onto these;
`InspectorServer` owns the pipe accept loop, token, and discovery file; dev-gated entry points
start it.

**Tech Stack:** M1 Protocol (FrameReader/Writer, `JsonRpcConnection` with pre-auth gating,
`InspectorRpcException`, `TreeNodeDto`/`TreeResult`/`SearchResult`/`NodeRef`/`InspectorErrorCode`);
M2 Compat (`AvaloniaCompat.Create()`, `CompatCapabilities`); `System.IO.Pipes`;
`Avalonia.Headless` test session (both matrix legs).

**Execution mode (roadmap M3 = mixed):** novel semantics inline (UiDispatcher, RPC service,
pipe host), well-specified mechanical tasks subagent. Marked per task.

## Global Constraints

- Agent compiles against Avalonia `11.3.18` (open range); nothing compile-time may differ between
  11.x and 12.x — version differences live in `Compat/` (M2).
- Matrix gate before any commit: `dotnet test` AND `dotnet test -p:AvaloniaTestVersion=12.1.0`.
- Every Tier-S/U usage carries a version-fork comment (coding-guidelines). Everything in this
  milestone is Tier P except capability reporting, which only consumes M2's already-shimmed flags.
- Typed errors only via `InspectorRpcException(InspectorErrorCode, message)` — the connection
  already maps them (code + kebab-case `error.data.code`).
- TDD per capability: failing-test commit → implementation commit (repo pattern).
- All UI-object access happens inside `UiDispatcher.RunAsync` (or a test's
  `HeadlessFixture.Dispatch`) — never from a pipe/threadpool thread directly.

## Verified API facts (all cited from `_reference/`, both lines)

- `Dispatcher.UIThread.InvokeAsync(...)` → public `DispatcherOperation`(`<T>`) with public
  `bool Abort()` and `GetTask()`; a successful abort transitions the task to **Canceled**
  (`DispatcherOperation.cs` 11:116-125/309-321, master:120-129/323-335).
- `Popup.IsOpenProperty` is a public `StyledProperty<bool>`; class-level subscription pattern is
  `IsOpenProperty.Changed.AddClassHandler<Popup>((popup, args) => ...)` (Popup.cs 11:48/170,
  master:48/164). `Popup.Child` is public; `TopLevel.GetTopLevel(Visual?)` public static.
  `PopupRoot` is public, but overlay-hosted popups live in an `OverlayPopupHost`
  (`ContentControl`, not a `TopLevel`) — `GetTopLevel(popup.Child)` uniformly yields the
  `PopupRoot` or the overlay host's window, which is why the registry stores top-levels obtained
  that way and never types `IPopupHost` (public-unstable in 11.x, **internal** in 12.x).
- Under `HeadlessUnitTestSession`, `Application.Current.ApplicationLifetime` is **null**
  (session uses `SetupUnsafe()`, never `SetupWithLifetime`) — hence `IRootsProvider` injection.
- `VisualExtensions.GetVisualChildren(Visual)` and `ILogical.LogicalChildren` are public.
- Enumerating `StyledElement.Classes` includes pseudo-classes (same underlying list; public
  mutation of `:`-entries is guarded, enumeration is not).
- `HeadlessUnitTestSession.Dispatch(Func<Task<TResult>>, CancellationToken)` exists — async test
  bodies pump the dispatcher while awaiting (needed by UiDispatcher tests).

---

### Task 1: Node registry — §6 identity model `[subagent]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Nodes/NodeRegistry.cs`
- Test: `tests/AvaloniaAiInspector.Tests/Nodes/NodeRegistryTests.cs`

**Interfaces (produces):**

```csharp
namespace AvaloniaAiInspector.Agent.Nodes;

/// <summary>§6: stable per-object ids + per-snapshot weak resolution. Not thread-safe by
/// design — every caller runs inside the serialized UI dispatch (§4).</summary>
public sealed class NodeRegistry
{
    public long CurrentSnapshotId { get; }          // 0 until the first BeginSnapshot
    public long BeginSnapshot();                    // ++id, clears the resolution table
    public int Record(AvaloniaObject node);         // stable id; adds node to current snapshot
    public AvaloniaObject Resolve(NodeRef nodeRef); // throws stale-snapshot / stale-node
}
```

Implementation notes: `ConditionalWeakTable<AvaloniaObject, NodeIdBox>` (private sealed class
`NodeIdBox { public int Id; }` — CWT needs a reference-type value) + `int _nextNodeId` +
`Dictionary<int, WeakReference<AvaloniaObject>> _currentSnapshot`. `Resolve`: snapshot mismatch →
`InspectorRpcException(InspectorErrorCode.StaleSnapshot, ...)`; missing id or dead weak ref →
`StaleNode`. `Record` before `BeginSnapshot` throws `InvalidOperationException` (programming
error, not a wire error).

**Steps:**
- [ ] Failing tests (all through `HeadlessFixture.Dispatch` where they touch AvaloniaObjects;
  plain xunit facts otherwise):
  - `Recording_A_Node_Should_Give_A_Stable_Id_Across_Snapshots` — record a `Button` in snapshot 1
    and again in snapshot 2; same id, both resolvable in their snapshot.
  - `Resolving_With_An_Old_SnapshotId_Should_Throw_Stale_Snapshot` — assert
    `InspectorRpcException.Code == InspectorErrorCode.StaleSnapshot`.
  - `Resolving_A_Collected_Node_Should_Throw_Stale_Node` — record a node created in a
    non-inlined helper, drop the reference, `GC.Collect()`, resolve → `StaleNode`.
  - `Resolving_An_Unknown_NodeId_Should_Throw_Stale_Node`.
- [ ] Commit `test(agent): failing tests for node registry - id stability, stale snapshot/node`.
- [ ] Implement; `dotnet test --filter "FullyQualifiedName~NodeRegistryTests"` green.
- [ ] Matrix gate both legs; commit `feat(agent): node registry - snapshot ids, weak resolution, staleness errors`.

### Task 2: Popup registry — §8.5, M3 scope `[subagent]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Nodes/PopupRegistry.cs`
- Test: `tests/AvaloniaAiInspector.Tests/Nodes/PopupRegistryTests.cs`

**Interfaces (produces):**

```csharp
namespace AvaloniaAiInspector.Agent.Nodes;

/// <summary>§8.5 popup registry, M3 scope: open popups as extra tree roots. The
/// WindowBase.IsVisible subscription and open/close journaling arrive with M7's digests.</summary>
public sealed class PopupRegistry : IDisposable
{
    public PopupRegistry();                               // subscribes Popup.IsOpenProperty.Changed
    public void Seed(IEnumerable<Visual> roots);          // find already-open Popups in the trees
    public IReadOnlyList<TopLevel> OpenPopupTopLevels();  // live view; prunes dead entries lazily
    public void Dispose();                                // unsubscribes
}
```

Implementation notes: keep a `List<WeakReference<Popup>>` of every popup ever seen open
(`IsOpenProperty.Changed.AddClassHandler<Popup>((popup, args) => ...)` — subscription is the
`IDisposable` to dispose). Do **not** capture the top-level at open time (the class handler can
run before the popup's own open logic materializes its host); instead `OpenPopupTopLevels()`
re-reads live state per entry: alive && `IsOpen` && `Child is not null` &&
`TopLevel.GetTopLevel(Child) is not null` → yield that top-level (distinct); prune dead/closed
entries in the same pass. `Seed` walks the given roots' visual trees
(`GetVisualChildren` recursive) collecting `Popup { IsOpen: true }`.

**Steps:**
- [ ] Failing tests (headless, via `HeadlessFixture.Dispatch`):
  - `Opening_A_Popup_Should_Register_Its_TopLevel` — Window + `Popup { Placement… }`, open it,
    assert one entry whose top-level is `TopLevel.GetTopLevel(popup.Child)`.
  - `Closing_The_Popup_Should_Remove_It`.
  - `Seed_Should_Find_A_Popup_Opened_Before_The_Registry_Existed`.
  - `Dispose_Should_Stop_Tracking_New_Popups`.
- [ ] Commit `test(agent): failing tests for popup registry`.
- [ ] Implement; class tests green; matrix gate; commit
  `feat(agent): popup registry - class-level IsOpen subscription, seed scan, live top-level view`.

### Task 3: Tree walking — `getTree` `[subagent]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Nodes/IRootsProvider.cs`
- Create: `src/AvaloniaAiInspector.Agent/Nodes/TreeService.cs`
- Modify: `src/AvaloniaAiInspector.Protocol/TreeDtos.cs` (add `TreeRequest`)
- Test: `tests/AvaloniaAiInspector.Tests/Nodes/TreeServiceTests.cs`

**Interfaces:**

```csharp
// Protocol (wire): scope "visual" | "logical"; Root null = all app roots.
public sealed record TreeRequest(
    string Scope = "visual", NodeRef? Root = null, int? Depth = null, int MaxNodes = 500);

// Agent:
public interface IRootsProvider
{
    IReadOnlyList<TopLevel> GetRoots();   // UI thread only
}

/// <summary>Desktop provider: lifetime windows ∪ open popup top-levels (deduplicated).</summary>
public sealed class DesktopRootsProvider(PopupRegistry popups) : IRootsProvider;
// (Application.Current.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows
// — empty list when the lifetime is not classic desktop.

public sealed partial class TreeService(NodeRegistry nodes, IRootsProvider roots)
{
    public TreeResult GetTree(TreeRequest request);   // UI thread only
}
```

Implementation notes: `GetTree` resolves `Root` (staleness first) **before**
`nodes.BeginSnapshot()`, then walks depth-first: visual scope via `GetVisualChildren()`, logical
via `(node as ILogical)?.LogicalChildren` — both Tier P. Every emitted node is `nodes.Record`ed.
`Depth` null = unlimited; `MaxNodes` cap stops emitting children but `ChildCount` is always the
real count (assistant descends via `Root`); `Truncated = true` when anything was cut;
`TotalNodes` = emitted count. `KeyProps` (string→string, only when meaningful): `"isVisible"`
when false; `"classes"` = joined `Classes` incl. pseudo-classes when non-empty; `"text"` from
`TextBlock.Text` / `TextBox.Text` / `ContentControl.Content as string` when non-empty. `Name`
maps from `(node as StyledElement)?.Name`. Unknown `Scope` →
`InspectorRpcException(InvalidQuery, …)`.

**Steps:**
- [ ] Failing tests (headless; a `ListRootsProvider(params TopLevel[])` test helper implements
  `IRootsProvider`):
  - `GetTree_Should_Report_A_Window_With_Its_Children_And_New_SnapshotId` — window with
    `StackPanel { Button (Name="ok", Content="Click"), TextBlock (Text="hello") }`; assert root
    type `Window`, named button present, `text` keyProp on the TextBlock, snapshot id increments
    across two calls.
  - `GetTree_With_MaxNodes_Should_Truncate_But_Keep_ChildCount` — 10-child panel, `MaxNodes` that
    cuts inside it; `Truncated == true`, panel node's `ChildCount == 10`.
  - `GetTree_With_RootRef_Should_Scope_To_That_Subtree` — take the panel's id from call 1, pass
    as `Root` in call 2, assert only the subtree returns and ids stay stable.
  - `GetTree_Logical_Scope_Should_Walk_Logical_Children` — content of a `ContentControl` appears
    at logical depth 1 even where the visual tree has template wrappers between.
  - `GetTree_Should_Include_An_Open_Popup_As_A_Root` — wire a real `PopupRegistry` into
    `DesktopRootsProvider`? No — desktop lifetime is null headless; test a
    `CompositeRootsProvider`-style seam instead: `DesktopRootsProvider` gets its windows list
    from a protected virtual / injected `Func<IReadOnlyList<TopLevel>>` so the popup-union logic
    is testable headless with an open popup.
- [ ] Commit `test(agent): failing tests for tree walking`.
- [ ] Implement; tests green; matrix gate; commit
  `feat(agent): getTree - visual/logical walk, maxNodes truncation, rootRef scoping, popup roots`.

### Task 4: Search — §8.1 subset `[subagent]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Nodes/TreeService.Search.cs` (same partial class)
- Modify: `src/AvaloniaAiInspector.Protocol/TreeDtos.cs` (add `SearchRequest`)
- Test: `tests/AvaloniaAiInspector.Tests/Nodes/SearchTests.cs`

**Interfaces:**

```csharp
// Protocol. All criteria AND-combine; at least one must be present (else invalid-query).
public sealed record SearchRequest(
    string? Type = null,           // type name; matched per TypeMatch
    string TypeMatch = "substring",// "exact" | "substring" (case-insensitive)
    string? Name = null,           // exact, ordinal
    string? StyleClass = null,     // Classes entry (non-pseudo)
    string? PseudoClass = null,    // ":pressed" (leading ':' added if missing)
    string? Text = null,           // case-insensitive substring of the text-ish content
    int MaxResults = 50,
    int Offset = 0);

// Agent (on TreeService):
public SearchResult Search(SearchRequest request);   // UI thread only
```

Implementation notes: walk the **visual** trees of all roots (popups included via the provider);
match against `GetType().Name`, `StyledElement.Name`, `Classes` (pseudo vs non-pseudo split on
leading `:`), and the same text extraction as Task 3. New snapshot (`BeginSnapshot`), record
**matches only**. `TotalMatches` counts all matches; the returned page is `Offset`-skipped,
`MaxResults`-capped flat `TreeNodeDto`s (`Children = null`, real `ChildCount`);
`Truncated = Offset + Matches.Count < TotalMatches`. No criteria, bad `TypeMatch`, or bad scope →
`InspectorRpcException(InvalidQuery, …)`.

**Steps:**
- [ ] Failing tests: match by exact type; by substring type (`"Butt"` finds `Button`); by name;
  by style class; by pseudo-class (set `:checked` via a `ToggleButton IsChecked=true`... use
  a `CheckBox` and assert pseudo-class search finds it); by text; combined criteria narrow;
  paging (`MaxResults=2, Offset` walks a 5-match set, `TotalMatches==5`, `Truncated` correct);
  empty query → `InvalidQuery`.
- [ ] Commit `test(agent): failing tests for search subset`.
- [ ] Implement; green; matrix gate; commit
  `feat(agent): search - type/name/class/pseudo/text subset with paging`.

### Task 5: Ancestors `[subagent]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Nodes/TreeService.Ancestors.cs`
- Modify: `src/AvaloniaAiInspector.Protocol/TreeDtos.cs` (add `AncestorsResult`)
- Test: `tests/AvaloniaAiInspector.Tests/Nodes/AncestorsTests.cs`

**Interfaces:**

```csharp
// Protocol:
public sealed record AncestorsResult(long SnapshotId, IReadOnlyList<TreeNodeDto> Ancestors);

// Agent (on TreeService):
public AncestorsResult GetAncestors(NodeRef nodeRef);  // UI thread only
```

Implementation notes: resolve (staleness first), then walk `GetVisualParent()` to the root,
nearest ancestor first. **No new snapshot** — ancestors are recorded into the *current* snapshot
(ids are CWT-stable, the snapshot dictionary just gains entries; decision documented here so the
service comment cites the plan). `SnapshotId` in the result echoes `CurrentSnapshotId`. Nodes are
flat `TreeNodeDto`s (real `ChildCount`, `Children = null`).

**Steps:**
- [ ] Failing tests: button inside panel inside window → ancestors `[panel..window]` nearest
  first, all resolvable under the same snapshot id; stale ref → `StaleSnapshot`.
- [ ] Commit `test(agent): failing tests for ancestors`.
- [ ] Implement; green; matrix gate; commit `feat(agent): getAncestors - visual parent chain in the current snapshot`.

### Task 6: UiDispatcher — §4 serialized dispatch, timeout, abort `[inline]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Dispatch/UiDispatcher.cs`
- Modify: `tests/AvaloniaAiInspector.Tests/Compat/HeadlessFixture.cs` (add async Dispatch overload)
- Test: `tests/AvaloniaAiInspector.Tests/Dispatch/UiDispatcherTests.cs`

**Interfaces (produces):**

```csharp
namespace AvaloniaAiInspector.Agent.Dispatch;

/// <summary>§4: one UI operation in flight at a time; timeout → Abort() →
/// app-unresponsive (never started) or outcome-indeterminate (already started).</summary>
public sealed class UiDispatcher
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);
    public Task<T> RunAsync<T>(Func<T> operation, TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);
}
```

Implementation: `SemaphoreSlim(1, 1)` gate (await with the caller token) around:
`var op = Dispatcher.UIThread.InvokeAsync(operation);` then await `op.GetTask()` vs
`Task.Delay(timeout)`. On timeout: `op.Abort()` returns true →
`InspectorRpcException(AppUnresponsive, …)`; false → the operation started —
`InspectorRpcException(OutcomeIndeterminate, …)` (mutation may still land; assistant must
re-query). A successful abort also cancels the operation task — observe it to avoid unobserved
exceptions. Handler exceptions (incl. `InspectorRpcException` from staleness checks) propagate
unchanged. No fire-and-forget: every path awaits or observes the dispatcher task.

`HeadlessFixture` gains:
```csharp
public static Task<T> Dispatch<T>(Func<Task<T>> func)
    => s_session.Value.Dispatch(func, CancellationToken.None);
```

**Steps:**
- [ ] Failing tests (each `await HeadlessFixture.Dispatch(async () => …)` so the session pumps):
  - `RunAsync_Should_Execute_On_The_UI_Thread_And_Return` — returns
    `Dispatcher.UIThread.CheckAccess()` from inside; assert true.
  - `A_Queued_Operation_That_Never_Starts_Should_Error_App_Unresponsive` — post a
    `Thread.Sleep(1000)` directly via `Dispatcher.UIThread.Post`, then
    `RunAsync(() => 1, timeout: 100ms)` → `InspectorRpcException` with `AppUnresponsive`.
  - `An_Operation_That_Started_But_Overran_Should_Error_Outcome_Indeterminate` —
    `RunAsync(() => { Thread.Sleep(1000); return 1; }, timeout: 100ms)` → `OutcomeIndeterminate`.
  - `Operations_Should_Serialize` — two concurrent `RunAsync`s appending to a list with an
    internal delay; assert no interleaving (second starts after first completes).
  - `Handler_Exceptions_Should_Propagate` — an `InspectorRpcException(StaleNode, …)` thrown
    inside arrives unchanged.
- [ ] Commit `test(agent): failing tests for serialized UI dispatch with timeout/abort`.
- [ ] Implement; green; matrix gate; commit
  `feat(agent): UiDispatcher - serialized dispatch, abort on timeout, app-unresponsive/outcome-indeterminate`.

### Task 7: InspectorService — JSON-RPC method table `[inline]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/InspectorService.cs`
- Modify: `src/AvaloniaAiInspector.Protocol/InspectorErrorCode.cs` (add `MethodNotFound = 1011`)
- Test: `tests/AvaloniaAiInspector.Tests/InspectorServiceTests.cs`

**Interfaces (produces):**

```csharp
namespace AvaloniaAiInspector.Agent;

/// <summary>Maps wire methods onto the services. Wire names: authenticate, getCapabilities,
/// getTree, search, getAncestors (design §7 RPC column, camelCased).</summary>
public sealed class InspectorService
{
    public InspectorService(AvaloniaCompat compat, TreeService tree, UiDispatcher dispatcher);
    public CapabilitiesDto BuildCapabilities();
    /// <summary>The JsonRpcConnection handler (post-auth methods; authenticate is the host's).</summary>
    public Task<object?> HandleAsync(JsonRpcRequest request, CancellationToken cancellationToken);
}
```

Implementation: params deserialize via
`request.Params?.Deserialize<T>(InspectorJson.Options) ?? new T()` (defaults when omitted);
`getTree`/`search`/`getAncestors` run inside `dispatcher.RunAsync(() => tree.X(request))`;
`getCapabilities` is UI-free. Unknown method →
`InspectorRpcException(MethodNotFound, $"Unknown method '{name}'.")`. `BuildCapabilities()`:
`Product = "AvaloniaAiInspector"`, `ProductVersion` from the assembly informational version,
`AvaloniaVersion`/`Tools` from `compat.Capabilities` — implemented tools `true`
(`tree`, `search`, `ancestors`), shim-gated flags forwarded (`styles` ← `StyleDiagnostics`,
`input-raw` ← `RawInput`); unimplemented tools omitted until their milestone lands.

**Steps:**
- [ ] Failing tests (construct the service directly; call `HandleAsync` with hand-built
  `JsonRpcRequest`s): `getTree` round-trips a `TreeResult` for a shown window (roots provider
  injected); unknown method → `MethodNotFound`; `getCapabilities` reports `tree/search/ancestors`
  true and the two shim flags; `getTree` with stale ref surfaces `StaleSnapshot` through the
  dispatcher.
- [ ] Commit `test(agent): failing tests for the RPC method table`.
- [ ] Implement (+ error code addition); green; matrix gate; commit
  `feat(agent): InspectorService - method table, capabilities from compat flags`.

### Task 8: Pipe host, token handshake, discovery file, entry points `[inline]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Hosting/InspectorServer.cs`
- Create: `src/AvaloniaAiInspector.Agent/Hosting/DiscoveryFile.cs`
- Create: `src/AvaloniaAiInspector.Agent/AttachExtensions.cs`
- Modify: `src/AvaloniaAiInspector.Protocol/CapabilitiesDto.cs` (add `DiscoveryInstanceDto`)
- Test: `tests/AvaloniaAiInspector.Tests/Hosting/InspectorServerTests.cs`,
  `tests/AvaloniaAiInspector.Tests/Hosting/DiscoveryFileTests.cs`

**Interfaces (produces):**

```csharp
// Protocol — the discovery file's schema (§4); the M8 MCP server deserializes this exact record.
public sealed record DiscoveryInstanceDto(
    int Pid, DateTime ProcessStartedUtc, string PipeName, string Token,
    string ProcessName, string? MainWindowTitle, DateTime StartedUtc, string AvaloniaVersion);

// Agent:
public sealed record InspectorServerOptions
{
    public string? DiscoveryDirectory { get; init; }  // default: resolver below
    public Func<JsonRpcRequest, CancellationToken, Task<object?>>? Handler { get; init; } // test seam
}

public sealed class InspectorServer : IAsyncDisposable
{
    public static InspectorServer Start(InspectorService service, InspectorServerOptions? options = null);
    public string PipeName { get; }   // "avalonia-ai-inspector.<pid>"
    public string Token { get; }      // 32 bytes RNG, base64url, per launch
    public ValueTask DisposeAsync();  // stops the loop, deletes the discovery file
}

public static class AttachExtensions
{
    [Conditional("DEBUG")] public static void AttachAiInspector(this Application application);
    public static AppBuilder AttachAiInspector(this AppBuilder builder); // env-gated, fluent
}
```

Implementation notes:
- **Pipe:** `NamedPipeServerStream(PipeName, InOut, maxNumberOfServerInstances: 1,
  Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly)`. One instance = the "small
  pending backlog": while a session is served, later clients block in `Connect` at the OS.
  Accept loop: `WaitForConnectionAsync` → `new JsonRpcConnection(pipe, HandleWithAuth,
  leaveOpen: true)` → `RunAsync` → `Disconnect()` → next. One session at a time by construction.
- **Auth:** the server wraps the service handler: `authenticate` deserializes
  `AuthenticateRequest`, compares via `CryptographicOperations.FixedTimeEquals` on UTF-8 bytes,
  flips `connection.IsAuthenticated`, returns `AuthenticateResult(service.BuildCapabilities())`;
  wrong token → `InspectorRpcException(Unauthenticated, …)` (connection already closes pre-auth
  failures). Everything else delegates to `service.HandleAsync`.
- **Discovery:** directory = `options.DiscoveryDirectory` ??
  env `AVALONIA_AI_INSPECTOR_DIR` ??
  `%LOCALAPPDATA%/AvaloniaAiInspector/instances`. On non-Windows: create directory with
  `UnixFileMode` 0700 and write the file then `File.SetUnixFileMode(path, 0600)` (§9). Content:
  `DiscoveryInstanceDto` serialized with `InspectorJson.Options`;
  `ProcessStartedUtc = Process.GetCurrentProcess().StartTime.ToUniversalTime()` (pid-reuse guard
  input); `MainWindowTitle` read lazily/nullable (desktop lifetime main window title or null).
  Deleted in `DisposeAsync` and on `ProcessExit` (best effort).
- **Entry points (§5.2/§9):** the `Application` overload is `[Conditional("DEBUG")]` (must
  return void); the `AppBuilder` overload chains `.AfterSetup(_ => …)` and no-ops unless
  `Environment.GetEnvironmentVariable("AVALONIA_AI_INSPECTOR") == "1"`. Both idempotent — a
  single static server slot per process; second call is a no-op.

**Steps:**
- [ ] Failing tests:
  - `DiscoveryFileTests` (temp dir via options): file appears with all §4 fields (deserialize
    `DiscoveryInstanceDto`, `Pid == Environment.ProcessId`); deleted after `DisposeAsync`.
  - `InspectorServerTests` over `NamedPipeClientStream` (test handler seam or a real service
    with injected roots): wrong-token authenticate → `Unauthenticated` error and the connection
    closes; correct token → `AuthenticateResult` with capabilities, then `getCapabilities`
    round-trips; a second client connecting during an active session does not get served until
    the first disconnects (assert its `ConnectAsync` completes only after
    `first.Dispose()`, with generous timeouts).
- [ ] Commit `test(agent): failing tests for pipe host, handshake, discovery lifecycle`.
- [ ] Implement; green; matrix gate; commit
  `feat(agent): pipe host + token handshake + discovery file + dev-gated attach entry points`.

### Task 9: TestHost + live out-of-process test `[subagent]`

**Files:**
- Create: `tests/TestHost/TestHost.csproj` (net10.0 exe; `Avalonia.Desktop` 11.3.18 +
  `Avalonia.Headless` + `Avalonia.Themes.Simple`; ProjectReference to Agent), add to `AvaloniaAiInspector.slnx`
- Create: `tests/TestHost/Program.cs`, `tests/TestHost/App.axaml(.cs)` or code-only `TestHostApp`
- Test: `tests/AvaloniaAiInspector.Tests/EndToEnd/LiveAttachTests.cs`
- Modify: `tests/AvaloniaAiInspector.Tests/AvaloniaAiInspector.Tests.csproj` (ProjectReference to
  TestHost with `ReferenceOutputAssembly="false"` so it builds first)

**Interfaces (consumes):** `AttachAiInspector(AppBuilder)`, discovery via
`AVALONIA_AI_INSPECTOR_DIR`, `DiscoveryInstanceDto`, `FrameReader/Writer` as the test client.

Implementation notes: code-only app (no axaml build steps): main window `Title="TestHost"` with
`StackPanel { Button Name="incrementButton" Content="Increment", TextBlock Name="counterText",
Button Name="flyoutButton" with an attached Flyout }`. `--headless` switch selects
`.UseHeadless(new AvaloniaHeadlessPlatformOptions())` instead of `UsePlatformDetect()` and the
app then must keep a lifetime running headless — use
`StartWithClassicDesktopLifetime(args)` in both modes (headless platform supports it; this also
gives `DesktopRootsProvider` real windows). Program sets nothing itself — the test sets
`AVALONIA_AI_INSPECTOR=1` + `AVALONIA_AI_INSPECTOR_DIR=<temp>` in `ProcessStartInfo`.

Live test flow: locate the TestHost dll by walking up from `AppContext.BaseDirectory` to the
directory containing `AvaloniaAiInspector.slnx`, then
`tests/TestHost/bin/<Configuration>/net10.0/TestHost.dll` (`#if DEBUG` picks the configuration);
start `dotnet <dll> --headless`; poll the temp discovery dir (≤10 s) for `<pid>.json`; connect
`NamedPipeClientStream(".", instance.PipeName, InOut, PipeOptions.Asynchronous)`; authenticate
with `instance.Token`; call `getTree`; assert a node named `incrementButton` exists; kill the
process; assert nothing (file deletion is only graceful-shutdown — killing skips it; that
pruning is the M8 MCP server's job per §4).

**Steps:**
- [ ] Failing test `A_Real_Client_Should_Attach_To_TestHost_And_Walk_The_Tree` (fails: no
  TestHost yet).
- [ ] Commit `test(agent): failing live out-of-process attach test`.
- [ ] Build TestHost; test green on this machine; matrix gate (headless suite both legs —
  TestHost itself pins 11.3.18, noted as fine: the matrix exercises the in-process suite).
- [ ] Commit `feat(tests): TestHost exe + live attach/walk end-to-end test`.

### Task 10: Gates + closeout `[inline]`

- [x] Full suite green on both legs (111/111 after review fixes).
- [x] `dotnet pack` Agent and Protocol (Release) succeed.
- [x] Verify gate: the Task 9 live test (real process, pipe, token, tree walk) re-run green.
- [x] `/code-review` (2 finder angles + opus whole-branch review with the per-task Minor ledger)
  + `/codex-review` on `m2..HEAD`; triage below.
- [x] Roadmap M3 → `done`; CLAUDE.md project-structure line gains `tests/TestHost`; tag `m3`.

## Review triage (m2..HEAD)

Whole-branch verdict: READY (no Critical/Important). Codex verdict FAIL (3 HIGH / 4 MEDIUM),
converging with the finder angles; all fix-now items landed in commits `9de7343` + `f5b43f6`:

**Fixed:**

1. **UiDispatcher caller-cancellation path** (codex HIGH): cancellation mid-wait threw without
   aborting/observing the queued operation — it could run later, mutating state unseen, and turn
   faults into unobserved exceptions. Now aborts + observes before throwing OCE; the fast path
   also cancels the timeout `Task.Delay` via a linked CTS instead of leaking a live timer per
   call (whole-branch finding).
2. **Discovery-file Unix permission window** (codex HIGH + finder): the token file was created at
   umask permissions before the chmod, and a pre-existing loose directory was never tightened.
   Files are now born 0600 via `FileStreamOptions.UnixCreateMode` and the directory mode is
   forced on every write. Inspection-verified (no Unix runner on this machine).
3. **Bounded responses** (codex HIGH, design §4): `getTree` now rejects `MaxNodes <= 0` /
   `Depth < 0` (`invalid-query`, parity with search), clamps `MaxNodes` at a 10 000 hard
   ceiling, and truncates the `text` KeyProp at 256 chars — search matching still runs over the
   full text.
4. **`DisposeAsync` idempotence + fault-safe cleanup** (finder + codex MEDIUM): double dispose
   no longer throws; a faulted accept loop can no longer leave the discovery file (a live
   credential) on disk. The accept loop also backs off 100 ms on persistent `IOException`
   instead of spinning.
5. **Malformed params escaped as internal errors** (codex MEDIUM): wrong JSON shape/types now
   map to typed `invalid-query` naming the method.
6. **`MainWindowTitle` always null** (finder B; design §4 promises it, M8 `list-apps` consumes
   it): `InspectorServer.RefreshMainWindowTitle` rewrites the discovery file; `AttachCore`
   posts a background-priority UI job that reads the classic-desktop `MainWindow.Title` after
   framework init (attach itself runs in `AfterSetup`, before `MainWindow` exists).

**Rejected / deferred, with reasons:**

- *Recursive tree walk can stack-overflow on extreme depth* (finder + codex): real visual trees
  are tens of levels deep; `getTree` recursion is additionally bounded by the `MaxNodes` budget.
  Revisit with an iterative walk if M4+ ever meets a pathological tree.
- *Search buffers all matches before paging*: the buffer holds object references only (DTOs are
  built per page); `totalMatches` requires the full count. Acceptable at desktop-tree scale.
- *Search `MaxResults = 0` count-probe returns `Truncated = true`*: accurate — the page
  genuinely excludes matches; `totalMatches` is the count-probe's answer.
- *Second-client test may behave differently on Unix* (codex): test-only portability note; the
  contract under test is serving order, not connect completion. Revisit when CI adds Unix.
- Per-task Minor ledger (null guard on `Record`, test-thread bookkeeping calls, list pre-size,
  `TypeMatch` validated when `Type` null, ordinal class matching, popup lazy pruning): all
  adjudicated defer by the whole-branch review — none reachable as wire-visible defects;
  popup pruning is spec-mandated lazy and owned by M7.
- *Discovery file written before the accept loop listens* (whole-branch observation): inherent
  startup race; clients poll/retry (the live test does). No action.

## Self-review notes

- Roadmap M3 exit = "headless suite covers snapshot/staleness semantics, search paging, popup
  roots in `tree` while a flyout is open; a real client can attach to TestHost and walk the
  tree" → Tasks 1 (staleness), 4 (paging), 2+3 (popup roots — the popup-as-root test lives in
  Task 3), 9 (live attach).
- §8.5's `WindowBase.IsVisibleProperty.Changed` subscription and open/close journaling are
  deliberately **not** in M3 — their consumer is M7's digest engine; the registry ships the
  M3-needed surface only (decision recorded in Task 2).
- Ancestors reuse the *current* snapshot rather than issuing a new id — recorded in Task 5;
  §6's "snapshot-producing calls" list is unchanged (tree/search/scoped-snapshot).
- Known risk: `NamedPipeServerStream` single-instance backlog behavior differs subtly across
  OSes (Windows queues connects; Unix domain sockets accept then block on first read) — the
  Task 8 second-client test asserts ordering, not transport internals, so it holds on both.
- Known risk: class-handler timing on `Popup.IsOpenProperty.Changed` — mitigated by resolving
  top-levels lazily at enumeration time instead of capture-at-open (Task 2 notes).
