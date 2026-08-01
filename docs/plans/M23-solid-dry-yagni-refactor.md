# M23 — SOLID/DRY/YAGNI Consolidation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Implement the 50 in-scope findings from
[docs/specs/2026-07-23-solid-dry-yagni-review-findings.md](../specs/2026-07-23-solid-dry-yagni-review-findings.md)
(r2): consolidate the four agents' hand-copied framework-neutral infrastructure into
XamlMcp.Protocol and XamlMcp.Agent.Hosting, resolve the protocol-visible drift deliberately, and
land the per-framework local cleanups.

**Architecture:** Wire-visible rules (change-digest algorithm, settle clamps, value/MIME/limit
constants, method-name constants, `Params<T>` deserialization) move into **XamlMcp.Protocol**
(net8.0, zero deps). Runtime infrastructure (serialized dispatch gate, node registry,
tree-fingerprint walker, versioned journal) moves into **XamlMcp.Agent.Hosting** (net8.0,
already referenced by all four agent csprojs). Per-framework code keeps only genuinely
framework-specific extraction/adapters. Behavior-visible decisions are amended in the design
docs first (Task 0), per the repo change-control rule.

**Tech Stack:** .NET 8/10, xunit, Avalonia 11.3.18 + 12.1.0 dual-line test matrix.

**Execution model:** mixed. Each task is tagged `[subagent]` (mechanical, well-specified) or
`[inline]` (subtle concurrency / cross-cutting decisions). Every task cites its finding number(s)
in the findings doc — the finding's **Evidence** and **Suggested fix** sections are part of the
task spec; the implementer must read them before starting.

## Global Constraints

- Direct commits to master; **every commit compiles and its tests pass** (sole exception: the
  deliberate failing-test commit immediately followed by its fix commit).
- `dotnet test` (full solution) must be green before each phase-boundary commit; run
  `dotnet test -p:AvaloniaTestVersion=12.1.0` additionally before any commit touching
  `src/XamlMcp.Avalonia/Compat/` (Task 13) and at every phase boundary.
- XamlMcp.Protocol stays **zero-dependency** (BCL only). XamlMcp.Agent.Hosting references only
  XamlMcp.Protocol.
- Tier-S/U usages keep their version-fork comments (coding-guidelines).
- Test naming: `Calling_Foo_Should_Increment_Bar`. Bug-fix pattern: failing test commit, then fix
  commit — used where a task fixes observable drift (marked in the task).
- The findings doc's line numbers were taken at HEAD `751c618`; only
  `src/XamlMcp.Maui/Platforms/Android/AndroidMauiComposition.cs` and
  `AndroidMauiScreenshotBackend.cs` changed since — re-locate by symbol, not line, in MAUI tasks.
- Out of scope (do NOT touch): finding **7** (MAUI `IMauiAgentHost`/`IMauiPlatformLifecycle`
  reconciliation — explicitly deferred to M20 planning; do not delete the interfaces), and
  finding **18's contested remainder** (shared routing-table/`AgentEndpointBase` — only the
  uncontested subset in Task 17 lands; the rest needs a design-doc decision first).

## Decisions locked by this plan (ratified in Task 0 before any code)

| # | Decision |
|---|----------|
| D1 | Change-digest **path-shift reporting is dropped** — MAUI's silent `path` comparison is drift, not design; the three-framework consensus (no path reporting) becomes canonical. |
| D2 | Change-digest property comparison order is **ordinal key sort** (affects which entries survive `MaxEntriesPerCategory`; migrates Avalonia's fixed-field order). |
| D3 | Dispatcher canon: **keep** the linked-CTS fast-path delay cancellation (MAUI gains it) and **keep** WinUI's late-completion recheck after a failed CAS (MAUI gains it); cancellation-checked-before-timeout ordering is canonical. |
| D4 | `Params<T>` canonical exception filter: `JsonException`, `InvalidOperationException`, `NotSupportedException` → `InvalidQuery` (WinUI's filter; Avalonia/WPF/MAUI gain `NotSupportedException` mapping). |
| D5 | Disabled-capability semantics: routing-level `Enabled` check throws `UnsupportedCapability` **uniformly on every endpoint**; disabled entries are handlerless (null handler). |
| D6 | Driver slug vocabulary (pre-release rename): `stale-ref` (stale/malformed refs, generation mismatch), `unsupported-action` (unknown action strings), `not-attached` (no attached app); `unsupported-dialog` restricted to its documented adapter meaning; `DriverService.cs:348`-class window-act failures reclassify to `act-failed`. |
| D7 | `IDriverHost` becomes typed: returns `DialogWaitResult` / `DialogActResult` / `IReadOnlyList<WindowInfo>` / `WindowActResult`; serialization happens once in `DriverTools.Call`; `DriverJson` moves to XamlMcp.Driver.Contracts. |

---

### Task 0: Design-doc and contract-ledger amendments `[inline]`

**Findings:** change-control preconditions for 1, 2, 17, 18(a), 49, 52.

**Files:**
- Modify: `docs/specs/2026-07-11-avalonia-ai-inspector-design.md` (new amendment section)
- Modify: `docs/specs/2026-07-17-xamlmcp-driver-design.md` (slug vocabulary + typed seam)
- Modify: `docs/specs/2026-07-19-m10-contract-ledger.md` (slug rows, `IDriverHost` seam rows)
- Modify: `docs/roadmap.md` (add M23 row, status `in progress`)

**Interfaces:** none (docs only).

- [x] **Step 1:** Append an amendment (dated 2026-07-24, labeled "M23 consolidation decisions")
  to the main design doc recording D1–D5 verbatim from the table above, each with a one-line
  rationale and a pointer to the findings doc section. State the new ownership boundary:
  wire-visible rules → XamlMcp.Protocol; runtime infrastructure → XamlMcp.Agent.Hosting.
- [x] **Step 2:** Amend the driver design doc with D6 (slug table: old → new, meaning, recovery
  path) and D7 (typed seam, `DriverJson` relocation, byte-identical wire output requirement).
  Update the m10 contract ledger rows for the slugs and the `IDriverHost` member signatures.
- [x] **Step 3:** Add roadmap status row: `| M23 | SOLID/DRY/YAGNI consolidation (findings r2) | mixed | in progress |`.
- [x] **Step 4:** Commit: `docs(m23): ratify consolidation decisions D1-D7 and open milestone`

---

## Phase 1 — XamlMcp.Protocol consolidations

### Task 1: ProtocolObserveRules — settle default/clamp + observe defaults `[subagent]`

**Findings:** 19 (primary), 6 (subsumed), 46.

**Files:**
- Modify: `src/XamlMcp.Protocol/ProtocolRules.cs` (add class beside `ProtocolDigestRules`)
- Modify: `src/XamlMcp.Protocol/ObservationDtos.cs` (defaults reference the consts)
- Modify: `src/XamlMcp.Avalonia/Observation/ObservationService.cs`, `src/XamlMcp.Avalonia/InspectorService.cs`
- Modify: `src/XamlMcp.Wpf/Observation/WpfObservationService.cs`, `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs` (timeout extension)
- Modify: `src/XamlMcp.WinUI/Observation/WinUiObservationService.cs`, `src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs`
- Modify: `src/XamlMcp.Maui/Observation/MauiObservationService.cs`, `src/XamlMcp.Maui/MauiInspectorEndpoint.cs`
- Modify: `src/XamlMcp.Server/Tools/ToolCall.cs` (`BuildObserve` elision), `src/XamlMcp.Server/Tools/InteractionTools.cs` (4 signatures)
- Test: `tests/XamlMcp.Tests/Protocol/ProtocolObserveRulesTests.cs` (new)

**Interfaces:**
- Produces:
```csharp
public static class ProtocolObserveRules
{
    public const int MaxSettleMs = 5000;
    public const int DefaultSettleMs = 250;
    public const string DefaultSnapshot = "none";
    public static int EffectiveSettleMs(ObserveOptionsDto? options)
        => options is { Enabled: false } ? 0
         : Math.Clamp(options?.SettleMs ?? DefaultSettleMs, 0, MaxSettleMs);
}
```

- [x] **Step 1:** Write failing tests in `ProtocolObserveRulesTests.cs`: disabled → 0; null →
  250; negative → 0; 9999 → 5000; in-range passthrough. Run
  `dotnet test --filter "FullyQualifiedName~ProtocolObserveRulesTests"` — expect FAIL (type missing).
- [x] **Step 2:** Add the class to `ProtocolRules.cs`; change `ObserveOptionsDto.SettleMs` init
  to `= ProtocolObserveRules.DefaultSettleMs;`. Run the test — PASS.
- [x] **Step 3:** Delete the four per-agent `MaxSettleMs` consts and the three per-agent
  `EffectiveSettleMs` helpers; redirect all callers (incl. endpoint timeout extensions at
  `WpfInspectorEndpoint.cs:226`, `WinUiInspectorEndpoint.cs:179`, `MauiInspectorEndpoint.cs:277`).
  In Avalonia: replace the inline clamp at `ObservationService.cs:57` with the helper, and
  simplify `InspectorService.cs:190-193` to
  `var timeout = UiDispatcher.DefaultTimeout + TimeSpan.FromMilliseconds(ProtocolObserveRules.EffectiveSettleMs(options));`
  (delete the local `enabled`/`settle` computation — see finding 19's per-site notes).
- [x] **Step 4:** Server: in `ToolCall.cs:62` replace `250`/`"none"` literals with the consts;
  in the four `InteractionTools` signatures use the consts as parameter defaults.
- [x] **Step 5:** `dotnet build && dotnet test` — green. Commit:
  `refactor(protocol): centralize observe settle rules as ProtocolObserveRules (findings 19,6,46)`

### Task 2: ProtocolMethods wire-method constants `[subagent]`

**Findings:** 51.

**Files:**
- Create: `src/XamlMcp.Protocol/ProtocolMethods.cs`
- Modify: `src/XamlMcp.Server/Tools/InspectionTools.cs`, `ToolCall.cs` (all method-literal call sites)
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs` (`_methods` keys), `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`, `src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs`, `src/XamlMcp.Maui/MauiInspectorEndpoint.cs` (routing keys)

**Interfaces:**
- Produces: `public static class ProtocolMethods` with one `public const string` per wire method
  (`GetTree = "getTree"`, `Search`, `GetAncestors`, `GetProps`, `SetProp`, `GetStyles`,
  `GetResources`, `Screenshot`, `PseudoClass`, `Input`, `InvokeAction`, `GetAssets`,
  `OpenAsset`, `GetCapabilities`, plus every other literal found by
  `grep -n '"get\|"set\|"invoke\|"search\|"screenshot\|"pseudo\|"input\|"open'` across the five
  routing/call files — enumerate from the Avalonia `_methods` table, which is the complete set).

- [x] **Step 1:** Enumerate the union of method-name literals from the four routing tables and
  the server call sites; create `ProtocolMethods.cs` with one const per method. Values must be
  byte-identical to today's literals (wire compatibility — no renames).
- [x] **Step 2:** Replace the literals at all server call sites and all four agents' routing-table
  keys. Do NOT touch capability-name strings ("tree", "props", …) — distinct vocabulary.
- [x] **Step 3:** `dotnet build && dotnet test` — green (behavior identical; existing loopback
  tests are the safety net). Commit:
  `refactor(protocol): add ProtocolMethods wire constants, replace bare literals (finding 51)`

### Task 3: JsonRpcParams.Deserialize<T> — single Params helper, canonical exception filter `[subagent]`

**Findings:** 17 (decision D4). Bug-fix pattern applies (Avalonia/WPF/MAUI gain
`NotSupportedException`→`InvalidQuery` mapping).

**Files:**
- Create: `src/XamlMcp.Protocol/JsonRpc/JsonRpcParams.cs` (beside `InspectorJson`)
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs:205-221`, `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs:228-245`, `src/XamlMcp.Maui/MauiInspectorEndpoint.cs:297-313`, `src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs:289-306` (delete private copies, call the shared helper)
- Test: `tests/XamlMcp.Tests/Protocol/JsonRpcParamsTests.cs` (new)

**Interfaces:**
- Produces: `public static class JsonRpcParams { public static T Deserialize<T>(JsonRpcRequest request) where T : new(); }`
  — body moved verbatim from the WinUI copy (widest catch): omitted-params default,
  `InspectorJson.Options` deserialization, catch `(JsonException or InvalidOperationException or NotSupportedException)`
  → `InspectorRpcException(InspectorErrorCode.InvalidQuery, $"Malformed params for '{request.Method}'...")`
  preserving the existing message text.

- [x] **Step 1 (failing test):** In `JsonRpcParamsTests.cs`, write tests: omitted params →
  default instance; well-formed params → populated DTO; malformed JSON → `InspectorRpcException`
  with `InvalidQuery`; and a params payload that provokes `NotSupportedException` from STJ →
  `InvalidQuery`. Run — FAIL (type missing). Commit:
  `test(protocol): pin Params deserialization contract incl. NotSupportedException mapping`
- [x] **Step 2:** Add `JsonRpcParams` (WinUI body). Replace the four private `Params<T>` methods
  with delegations/direct calls; delete the private copies. Run
  `dotnet test --filter "FullyQualifiedName~JsonRpcParamsTests"` then full `dotnet test` — green.
- [x] **Step 3:** Commit: `fix(protocol): single Params deserializer with canonical exception filter (finding 17)`

### Task 4: Shared MimeTypes table + shared ResponseLimits `[subagent]`

**Findings:** 50.

**Files:**
- Create: `src/XamlMcp.Protocol/MimeTypes.cs`, extend `src/XamlMcp.Protocol/ProtocolRules.cs` (or sibling file) with `ResponseLimits`
- Modify: `src/XamlMcp.Avalonia/Assets/AssetService.cs:110-122`, `src/XamlMcp.Wpf/Assets/WpfAssetService.cs:248-262`, `src/XamlMcp.WinUI/Assets/WinUiAssetService.cs:148-161`
- Delete: `src/XamlMcp.Maui/Assets/MauiMimeTypes.cs`, `src/XamlMcp.Avalonia/ResponseLimits.cs`, `src/XamlMcp.Wpf/ResponseLimits.cs`, `src/XamlMcp.WinUI/ResponseLimits.cs`, `src/XamlMcp.Maui/MauiResponseLimits.cs`
- Test: `tests/XamlMcp.Tests/Protocol/MimeTypesTests.cs` (new)

**Interfaces:**
- Produces: `public static class MimeTypes { public static string ForExtension(string pathOrName); }`
  covering the union table (finding 50): `.png/.jpg/.jpeg/.gif/.bmp/.ico/.webp/.svg/.xaml/.axaml/.json/.xml/.txt/.html/.htm/.css/.js/.pdf`
  → current values, default `application/octet-stream`; `.axaml` → `application/xaml+xml`.
- Produces: `public static class ResponseLimits { public const int MaxBytes = 8 * 1024 * 1024; public const int MaxSidePixels = 8192; public const int MaxTotalPixels = 16_777_216; }`
  carrying the "client MaxBytes can only lower, never raise" comment.

- [x] **Step 1 (failing test):** `MimeTypesTests.cs`: assert the union table entries and the
  octet-stream default. Run — FAIL.
- [x] **Step 2:** Add both types. Replace the three private `ContentTypeFor` switches and
  `MauiMimeTypes` usages with `MimeTypes.ForExtension`; keep WPF's compiledBaml→octet-stream
  short-circuit at its call site. Delete the four per-project limits classes; redirect all their
  consumers to the Protocol type (grep `ResponseLimits.` / `MauiResponseLimits.` per project).
- [x] **Step 3:** `dotnet build && dotnet test` — green. Commit:
  `refactor(protocol): shared MIME table and ResponseLimits, heal per-framework drift (finding 50)`

### Task 5: Base64Url helper `[subagent]`

**Findings:** 41.

**Files:**
- Modify: `src/XamlMcp.Protocol` (new `public static class Base64Url` — one file or inside an existing utility file)
- Modify: `src/XamlMcp.Server/Catalog/DesktopDiscoveryCatalogSource.cs:45-48`, `src/XamlMcp.Server/Android/AndroidAdbCatalogSource.cs:218-219` (+ `CreateDeviceDisplay`), `src/XamlMcp.Agent.Hosting/DesktopAgentServer.cs:51`, `src/XamlMcp.Maui/Platforms/Android/AndroidAgentDescriptor.cs:38`

**Interfaces:**
- Produces: `public static string Base64Url(ReadOnlySpan<byte> bytes)` =
  `Convert.ToBase64String(...).TrimEnd('=').Replace('+','-').Replace('/','_')`.

- [x] **Step 1:** Add the helper (public — Maui/Agent.Hosting consume cross-assembly). Replace
  the four inline chains. Do NOT unify the id-material builders (explicitly rejected in the
  finding).
- [x] **Step 2:** `dotnet build && dotnet test` — green. Commit:
  `refactor(protocol): single Base64Url helper for instance-id minting (finding 41)`

### Task 6: ChangeDigestBuilder — one canonical digest algorithm in Protocol `[inline]`

**Findings:** 1 (decisions D1, D2). Bug-fix pattern applies (MAUI path-reporting drift removed;
Avalonia comparison-order change).

**Files:**
- Create: `src/XamlMcp.Protocol/ChangeDigestBuilder.cs` (beside `ProtocolDigestRules`)
- Modify: `src/XamlMcp.Wpf/Observation/WpfChangeDiff.cs`, `src/XamlMcp.WinUI/Observation/WinUiChangeDiff.cs`, `src/XamlMcp.Maui/Observation/MauiChangeDiff.cs`, `src/XamlMcp.Avalonia/Observation/ChangeDiff.cs` (become thin adapters or are deleted; callers pre-map journals)
- Modify: `src/XamlMcp.Avalonia/Observation/TreeFingerprint.cs` (NodeFacts fixed fields → `IReadOnlyDictionary<string,string?>` properties at capture time; keep keys `isVisible/isEnabled/bounds/classes/text`)
- Test: `tests/XamlMcp.Tests/Protocol/ChangeDigestBuilderTests.cs` (new; port representative cases from the existing per-framework diff tests)

**Interfaces:**
- Produces:
```csharp
public sealed record DigestNodeFacts(
    string Path, string Type, string? Name,
    IReadOnlyDictionary<string, string?> Properties);

public static class ChangeDigestBuilder
{
    public static ChangeDigestDto Diff<TNode>(
        IReadOnlyDictionary<TNode, DigestNodeFacts> before,
        IReadOnlyDictionary<TNode, DigestNodeFacts> after,
        IReadOnlyList<DigestTopLevelChangeDto> journalSlice,
        int journalTotal, bool renderChanged, int settleMs, bool truncated)
        where TNode : class;
}
```
- Canonical body: port `WpfChangeDiff.cs:16-110` verbatim, generified — reference-keyed
  added/removed set diff, ordinal-sorted key union compare, `'text'` special case via
  `ProtocolDigestRules.DivergentDisplayPair`, `AddBounded`/`MaxEntriesPerCategory` capping,
  `Truncated` OR. **No path comparison** (D1). Callers pre-map their journal entry types to
  `DigestTopLevelChangeDto` (one `Select` per framework).

- [x] **Step 1 (failing tests):** Write `ChangeDigestBuilderTests.cs` against a fake node type:
  added/removed/changed nodes, text special-case, per-category cap + `Truncated`, journal
  passthrough, and **a path-shift produces no property change** (pins D1). Run — FAIL. Commit:
  `test(protocol): pin canonical change-digest contract`
- [x] **Step 2:** Implement `ChangeDigestBuilder` from the WPF copy. Tests PASS. Commit:
  `feat(protocol): canonical ChangeDigestBuilder (finding 1)`
- [x] **Step 3:** Migrate WPF and WinUI: their `*ChangeDiff` types shrink to a facts-mapping +
  one `Diff` call (or delete the type and call from the observation service). Run
  `dotnet test --filter "FullyQualifiedName~WpfChangeDiff|FullyQualifiedName~WinUiChangeDiff"`
  and the Wpf/WinUI test projects — green. Commit:
  `refactor(wpf,winui): adopt ChangeDigestBuilder (finding 1)`
- [x] **Step 4:** Migrate MAUI: drop the `path` comparison (D1) and the
  `MaximumEntriesPerCategory` alias. Update any MAUI digest test asserting path reporting to
  assert the canonical behavior instead. Commit: `fix(maui): drop path-shift digest drift, adopt ChangeDigestBuilder (finding 1, D1)`
- [x] **Step 5:** Migrate Avalonia: convert `NodeFacts` fixed fields to the properties dictionary
  at fingerprint-capture time; comparison order becomes ordinal (D2). Run full `dotnet test` AND
  `dotnet test -p:AvaloniaTestVersion=12.1.0` — green. Commit:
  `refactor(avalonia): dictionary node facts, adopt ChangeDigestBuilder (finding 1, D2)`
- [x] **Step 6:** Verify zero framework-local digest copies remain
  (`grep -rn "MaxEntriesPerCategory" src/ | grep -v Protocol` returns nothing). Phase-1 boundary:
  full `dotnet test` on both Avalonia lines — green.

---

## Phase 2 — XamlMcp.Agent.Hosting infrastructure

### Task 7: SerializedDispatchGate + enqueue-handle adapters `[inline]`

**Findings:** 2 (primary, decision D3), 4 (subsumed — Avalonia sync overload). Bug-fix pattern
applies (MAUI timer leak + late-completion misreport).

**Files:**
- Create: `src/XamlMcp.Agent.Hosting/SerializedDispatchGate.cs` (+ handle types, same file or siblings)
- Modify: `src/XamlMcp.Avalonia/Dispatch/UiDispatcher.cs`, `src/XamlMcp.Wpf/Dispatch/WpfDispatcher.cs`, `src/XamlMcp.WinUI/Dispatch/WinUiDispatcher.cs`, `src/XamlMcp.Maui/Dispatch/MauiDispatcher.cs` (become adapters)
- Test: `tests/XamlMcp.Tests/Hosting/SerializedDispatchGateTests.cs` (new; fake enqueue handles — no UI framework needed)

**Interfaces:**
- Produces (shape per finding 2's fix; exact signatures fixed here):
```csharp
public sealed class SerializedDispatchGate
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);
    public SerializedDispatchGate(string frameworkName);
    // Abortable-operation adapter (Avalonia DispatcherOperation, WPF DispatcherOperation):
    public Task<T> RunAsync<T>(Func<(Task<T> Task, Func<bool> TryAbort)> enqueue,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default);
    // CAS-entry adapter (WinUI DispatcherQueue.TryEnqueue, MAUI IDispatcher.Dispatch):
    public Task<T> RunAsync<T>(Func<Task<T>> operation, Func<Action, bool> tryEnqueue,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default);
}
```
- Gate owns: `SemaphoreSlim(1,1)`, linked-CTS `Task.Delay` race via `Task.WhenAny`,
  cancellation-checked-before-timeout branching (D3), `AppUnresponsive` (never started) vs
  `OutcomeIndeterminate` (started-but-unfinished) `InspectorRpcException` mapping with the
  framework name in messages, deferred gate release (`ObserveAndRelease` continuation), and — for
  the CAS adapter — the `Pending/Entered/Abandoned` `Interlocked.CompareExchange` machine +
  `TaskCompletionSource`, **including the late-completion recheck after a failed CAS** (D3).

- [x] **Step 1 (failing tests):** `SerializedDispatchGateTests.cs` with fake handles: serialized
  entry (second op waits); timeout → `AppUnresponsive` when never entered; timeout →
  `OutcomeIndeterminate` when entered-not-finished; gate released only after abandoned op
  completes; cancellation wins over timeout; fast-path completion cancels the delay (no live
  timer — assert via injected delay observation or completed-synchronously path); late completion
  after failed CAS returns the result (pins D3). Run — FAIL. Commit:
  `test(hosting): pin serialized dispatch gate semantics`
- [x] **Step 2:** Implement the gate. Canonical sources: `UiDispatcher.cs:74-139` for the
  abortable path; `WinUiDispatcher.cs:38-163` for the CAS path (it has the late-completion
  recheck). Tests PASS. Commit: `feat(hosting): SerializedDispatchGate (finding 2, D3)`
- [x] **Step 3:** Migrate Avalonia: `UiDispatcher` keeps its public surface
  (`RunAsync<T>(Func<T>,…)`, `RunAsync<T>(Func<Task<T>>,…)`, `DefaultTimeout`) but delegates to
  the gate; the sync overload delegates to the async one via
  `return RunAsync(() => Task.FromResult(operation()), timeout, cancellationToken);` with the
  `ArgumentNullException.ThrowIfNull(operation)` kept outside the async body (finding 4).
  Preserve the InvokeAsync-abortability and zombie-gate comments (finding 4's merge note). Run
  full Avalonia-line tests (both versions). Commit:
  `refactor(avalonia): UiDispatcher delegates to SerializedDispatchGate (findings 2,4)`
- [x] **Step 4:** Migrate WPF (abortable adapter), then WinUI (CAS adapter). Run their test
  projects. Commit each: `refactor(wpf): adopt SerializedDispatchGate (finding 2)` /
  `refactor(winui): adopt SerializedDispatchGate (finding 2)`
- [x] **Step 5:** Migrate MAUI (CAS adapter) — this **fixes** the leaked 5s timer and the
  late-completion `OutcomeIndeterminate` misreport. If MAUI dispatcher tests exist, add/adjust
  cases pinning the fixed behavior first (failing-test commit), then migrate. Commit:
  `fix(maui): adopt SerializedDispatchGate, heal timer leak and late-completion drift (finding 2, D3)`

### Task 8: NodeRegistry<TNode> in Agent.Hosting `[subagent]`

**Findings:** 13 (option (a) — WinUI stays as-is). Heals Avalonia's missing `Resolve<T>`/null-check drift.

**Files:**
- Create: `src/XamlMcp.Agent.Hosting/NodeRegistry.cs`
- Modify: `src/XamlMcp.Avalonia/Nodes/NodeRegistry.cs`, `src/XamlMcp.Wpf/Nodes/WpfNodeRegistry.cs`, `src/XamlMcp.Maui/Nodes/MauiNodeRegistry.cs` (become subclasses/aliases of the generic)
- Do NOT modify: `src/XamlMcp.WinUI/Nodes/WinUiNodeRegistry.cs` (captured-state validation is genuinely different)
- Test: `tests/XamlMcp.Tests/Hosting/NodeRegistryTests.cs` (new, fake node type)

**Interfaces:**
- Produces: `public class NodeRegistry<TNode> where TNode : class` with
  `int BeginSnapshot()`, `NodeRef Record(TNode node)` (ConditionalWeakTable id assignment +
  per-snapshot `Dictionary<int, WeakReference<TNode>>`), `TNode Resolve(NodeRef reference)`,
  `TDerived Resolve<TDerived>(NodeRef reference) where TDerived : class, TNode`, throwing
  `InspectorRpcException` with the canonical `StaleSnapshot`/`StaleNode` messages (WPF copy is
  canonical — `WpfNodeRegistry.cs:9-81`).

- [x] **Step 1 (failing test):** `NodeRegistryTests.cs`: stable id across snapshots; stale
  snapshot rejected; collected node → `StaleNode`; `Resolve<TDerived>` cast failure message. FAIL.
- [x] **Step 2:** Implement from the WPF copy, generified. PASS. Commit:
  `feat(hosting): generic NodeRegistry (finding 13)`
- [x] **Step 3:** Retarget Avalonia/WPF/MAUI registries (subclass `NodeRegistry<Visual>` etc. or
  alias); Avalonia gains `Resolve<T>` + null-check and the canonical messages — if any Avalonia
  test pins the old divergent message text, update it deliberately. Full `dotnet test` both
  Avalonia lines. Commit: `refactor(agents): adopt shared NodeRegistry, heal Avalonia drift (finding 13)`

### Task 9: TreeFingerprint<TNode,TFacts> bounded walker `[subagent]` (after Task 6)

**Findings:** 15. Depends on Task 6's Avalonia dictionary-facts normalization.

**Files:**
- Create: `src/XamlMcp.Agent.Hosting/TreeFingerprint.cs`
- Modify: `src/XamlMcp.Avalonia/Observation/TreeFingerprint.cs:44-81`, `src/XamlMcp.Wpf/Observation/WpfTreeFingerprint.cs:52-81`, `src/XamlMcp.Maui/Observation/MauiTreeFingerprint.cs:44-71`, `src/XamlMcp.WinUI/Observation/WinUiTreeFingerprint.cs:41-75` (keep only Name/Children/Properties extraction)
- Test: `tests/XamlMcp.Tests/Hosting/TreeFingerprintTests.cs` (new, fake node type — pins the path grammar and truncation once)

**Interfaces:**
- Produces:
```csharp
public static class TreeFingerprint
{
    public const int MaxNodes = 10_000;
    public static (IReadOnlyDictionary<TNode, TFacts> Facts, bool Truncated)
        Capture<TNode, TFacts>(
            IReadOnlyList<TNode> roots,
            Func<TNode, string?> getName,
            Func<TNode, IReadOnlyList<TNode>> getChildren,
            Func<TNode, string, string, string?, TFacts> createFacts) // (node, path, type, name)
        where TNode : class;
}
```
- Owns: MaxNodes cap + Truncated flag, `ReferenceEqualityComparer`-keyed dictionary,
  `ContainsKey` cycle guard, and the path grammar `/{Type}#{Name}` else `/{Type}[{siblingIndex}]`
  (a de-facto wire contract feeding `DigestNodeDto.Path`). WinUI's iterative variant migrates to
  the recursive walker (same pre-order traversal — verified in the finding). MAUI drops the
  `MaximumNodes` alias.

- [x] **Step 1 (failing test):** path-segment format (named vs indexed), sibling indices, cycle
  guard, truncation at cap. FAIL.
- [x] **Step 2:** Implement (canonical source: `WpfTreeFingerprint.cs:52-81`). PASS. Commit:
  `feat(hosting): shared bounded tree-fingerprint walker (finding 15)`
- [x] **Step 3:** Migrate the four capture methods; run each framework's fingerprint/digest
  tests + full both-line suites. Commit:
  `refactor(agents): adopt shared fingerprint walker (finding 15)`

### Task 10: VersionedJournal<TEntry> + Avalonia TopLevelJournal split `[subagent]`

**Findings:** 16 (primary), 5 (Avalonia SRP split rides the same rail).

**Files:**
- Create: `src/XamlMcp.Agent.Hosting/VersionedJournal.cs` (+ shared `Subscription` IDisposable helper)
- Modify: `src/XamlMcp.Wpf/Nodes/WpfTopLevelJournal.cs`, `src/XamlMcp.WinUI/Observation/WinUiTopLevelJournal.cs`, `src/XamlMcp.Maui/Observation/MauiLogicalJournal.cs` (keep only `Watch()` adapters)
- Create: `src/XamlMcp.Avalonia/Observation/TopLevelJournal.cs` (finding 5's extraction, built on `VersionedJournal`)
- Modify: `src/XamlMcp.Avalonia/Nodes/PopupRegistry.cs` (slim to popup tracking only), `src/XamlMcp.Avalonia/Observation/ObservationService.cs`, `src/XamlMcp.Avalonia/InspectorService.cs`, `src/XamlMcp.Avalonia/AttachExtensions.cs` (constructor rewires)
- Test: `tests/XamlMcp.Tests/Hosting/VersionedJournalTests.cs` (new); update Avalonia popup/journal tests to cover the two halves independently

**Interfaces:**
- Produces: `public sealed class VersionedJournal<TEntry>` — `RetainedEntries = 512` (ctor knob),
  lock-gated `Queue<TEntry>`, monotonic `long Version` (locked getter),
  `void Record(TEntry entry)` (dequeue past cap), `(IReadOnlyList<TEntry> Entries, int Total) Since(long baseline, int maxEntries)`
  with `Total = (int)Math.Min(int.MaxValue, Version - baseline)`; plus
  `public sealed class Subscription(Action unsubscribe) : IDisposable` guarded by
  `Interlocked.Exchange`. Canonical source: `WinUiTopLevelJournal.cs:15-91`.
- Produces (Avalonia): `TopLevelJournal` owning journal state + BOTH class-handler subscriptions
  used for journaling (`Popup.IsOpenProperty.Changed` popup-opened/closed description logic and
  `Visual.IsVisibleProperty.Changed` for `WindowBase` incl. the PopupRoot double-count guard —
  finding 5 lists the exact source lines). `PopupRegistry` keeps `_popups`, its own
  `Popup.IsOpen` subscription → `TrackIfNew`, `Seed`, `OpenPopupTopLevels`.
- Consumes: nothing from other tasks (independent of 6–9).

- [x] **Step 1 (failing test):** `VersionedJournalTests.cs`: version monotonicity, cap eviction,
  `Since` slicing + true total, `Subscription` double-dispose safety. FAIL.
- [x] **Step 2:** Implement; migrate WPF/WinUI/MAUI journals to it (WPF's PresentationSource
  unsubscribe wraps in an `Action` closure; MAUI gains a Timestamp field — harmless per the
  finding). PASS + framework test projects green. Commit:
  `refactor(hosting,agents): shared VersionedJournal (finding 16)`
- [x] **Step 3:** Avalonia split (finding 5): extract `TopLevelJournal`, slim `PopupRegistry`,
  rewire `ObservationService`/`InspectorService` constructors to take `TopLevelJournal`,
  `AttachExtensions` constructs and disposes both. Update tests to cover journal and tracking
  independently. Both Avalonia lines green. Commit:
  `refactor(avalonia): split TopLevelJournal from PopupRegistry (finding 5)`

### Task 11: Consolidate the auth state machine inside JsonRpcConnection `[inline]`

**Findings:** 3.

**Files:**
- Modify: `src/XamlMcp.Protocol/JsonRpc/JsonRpcConnection.cs`
- Modify: `src/XamlMcp.Agent.Hosting/AuthenticatedAgentConnection.cs` (shrinks to token-compare + BuildCapabilities delegate)
- Modify: `tests/XamlMcp.Tests/Mcp/FakeAgent.cs` + the ~14 pre-authenticating test sites (constructor parameter instead of setter)

**Interfaces:**
- Produces: `JsonRpcConnection` gains optional ctor params
  `Func<JsonRpcRequest, CancellationToken, Task<object?>>? authenticator = null` and
  `bool startAuthenticated = false`; `IsAuthenticated` becomes **get-only** (private `_isAuthenticated`
  flipped internally on authenticator success). When `authenticator` is present the connection
  intercepts `AuthenticateMethod` itself (authenticator returns the AuthenticateResult payload or
  throws `InspectorRpcException`); close-after-failed-auth stays where it is. Protocol stays
  zero-dep (token compare arrives as a delegate; `CryptographicOperations.FixedTimeEquals` is BCL
  and stays on the Hosting side).

- [x] **Step 1 (failing test):** loopback tests: authenticate via ctor-injected authenticator
  succeeds and unlocks post-auth methods; failed authenticate closes the connection; the
  public-setter path no longer exists (compile-level). Adapt one existing auth test first to the
  new surface to drive the design. FAIL/red on the new surface.
- [x] **Step 2:** Implement in `JsonRpcConnection`; shrink `AuthenticatedAgentConnection`;
  migrate `FakeAgent` + the pre-auth test sites to `startAuthenticated: true`. Full
  `dotnet test --filter "FullyQualifiedName~LoopbackTests"` then full suite — green.
- [x] **Step 3:** Commit: `refactor(protocol): own the auth state machine in JsonRpcConnection (finding 3)`

### Task 12: Agent.Hosting small cleanups — handler defaulting + DiscoveryFile pass-through `[subagent]`

**Findings:** 21, 22.

**Files:**
- Modify: `src/XamlMcp.Agent.Hosting/DesktopAgentServer.cs` (drop `_handler` field + ctor param; build immutable `StreamAgentServerOptions { Token = token, Handler = options?.Handler }` once into a `_connectionOptions` field used in `AcceptLoopAsync`; `AuthenticatedAgentConnection.cs:22` stays the sole owner of the `?? endpoint.HandleAsync` default; keep `_endpoint`)
- Modify: `src/XamlMcp.Agent.Hosting/DiscoveryFile.cs` (delete `ResolveDirectory` member; `Write` calls `DiscoveryPaths.ResolveDirectory(directoryOverride)` directly)
- Modify: `docs/plans/M5.5-xamlmcp-rename.md:256` (stale doc reference)

- [x] **Step 1:** Apply both changes (no behavior change; existing hosting tests are the net).
  `dotnet build && dotnet test` — green.
- [x] **Step 2:** Commit: `refactor(hosting): single handler-defaulting home, drop DiscoveryFile pass-through (findings 21,22)`
- [x] **Phase-2 boundary:** full `dotnet test` on both Avalonia lines — green.

---

## Phase 3 — Per-framework cleanups (independent; parallelizable)

### Task 13: Avalonia local cleanups `[subagent]` — touches Compat/: run BOTH Avalonia lines

**Findings:** 23, 24, 25.

**Files:**
- Create: `src/XamlMcp.Avalonia/PngRender.cs` (internal static; or under Observation/)
- Modify: `src/XamlMcp.Avalonia/Observation/ObservationService.cs` (HashRoots), `src/XamlMcp.Avalonia/ScreenshotService.cs`
- Create: `src/XamlMcp.Avalonia/Values/HostSurfaces.cs`
- Modify: `src/XamlMcp.Avalonia/Values/ResourceService.cs` (3 switches), `src/XamlMcp.Avalonia/Values/StyleService.cs` (CollectStylesCollections)
- Modify: `src/XamlMcp.Avalonia/Compat/CompatMember.cs` (delete `OrNull()`), `tests/XamlMcp.Tests/Compat/CompatCoreTests.cs:15`, `docs/plans/M2-compat-shim.md` (closing note)

- [x] **Step 1 (finding 23):** Extract `PngRender`: `RenderToPngBitmap(Visual, double scaling)`,
  `TryGetRenderPixelSize(Size, double, out PixelSize)` (shared ResponseLimits ceiling check —
  HashRoots skips on false, ScreenshotService keeps its throw), and `SavePng(Bitmap, Stream)`
  isolating the 12.x-`[Obsolete]` `Bitmap.Save` in one place (replaces all three Save sites).
  Keep throw-vs-skip and scaling acquisition in the callers.
- [x] **Step 2 (finding 24):** Add `HostSurfaces` with `ResourcesOf(object)`, `StylesOf(object)`,
  `ThemeVariantOf(object)` (StyledElement/Application two-case switches + the single "no common
  interface" comment); collapse the four switch copies. No further abstraction.
- [x] **Step 3 (finding 25):** Delete `CompatMember<T>.OrNull()`; rework the test assertion to
  `IsResolved == false` + `Require()` throws naming member and FailureReason; note in the M2 plan
  doc.
- [x] **Step 4:** `dotnet test` AND `dotnet test -p:AvaloniaTestVersion=12.1.0` — green. Commit:
  `refactor(avalonia): PngRender + HostSurfaces helpers, drop dead OrNull (findings 23,24,25)`

### Task 14: WPF local cleanups `[subagent]`

**Findings:** 34, 35, 36, 37, 38, 39, 40. Finding 36 includes a drift fix (journal drops
FrameworkContentElement names) — bug-fix pattern for that piece.

**Files:**
- Create: `src/XamlMcp.Wpf/WpfRenderMetrics.cs` — `Measure(Visual) -> (Size logicalSize, double scaling, int pixelWidth, int pixelHeight)` (RenderSize-vs-GetContentBounds, GetDpi, Math.Ceiling); optional shared `ExceedsPixelCaps`; validation/throw-vs-skip stays in callers (finding 34)
- Modify: `src/XamlMcp.Wpf/Observation/WpfObservationService.cs` (HashRoots), `src/XamlMcp.Wpf/Values/WpfScreenshotService.cs` (Capture)
- Modify: `src/XamlMcp.Wpf/Interaction/WpfActionPatterns.cs` — add `internal static readonly FrozenSet<string> DispatchableVerbs = s_providerVerbs.SelectMany(e => e.Verbs).ToFrozenSet(StringComparer.Ordinal);`; `src/XamlMcp.Wpf/Interaction/WpfActionService.cs:28-38` guard → `DispatchableVerbs.Contains` (finding 35; error ordering preserved)
- Modify: `src/XamlMcp.Wpf/Nodes/WpfNodeText.cs` — add `Name(DependencyObject)` + `Describe(DependencyObject)`; replace the four switch copies + WpfValueCodec format duplication; fix `WpfTopLevelJournal` (now the Watch adapter from Task 10) to use `WpfNodeText.Name` (finding 36)
- Delete: `src/XamlMcp.Wpf/Nodes/WpfSearchCapabilities.cs`; unconditional rejections in `WpfTreeService.cs:88-95` mirroring `WinUiTreeService.cs:57-64`; update `WpfSearchTests.cs:98` (finding 37)
- Modify: `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs` — `MethodEntry.Handler` nullable; `Disabled(key)` returns `new(key, Enabled: false, Handler: null)`; single UnsupportedCapability throw stays in HandleAsync (finding 38, coordinates with Task 17/D5)
- Modify: `src/XamlMcp.Wpf/Interaction/WpfInputService.cs` — private `RaiseKey`/`RaiseText` helpers exactly as written in finding 39; Key() and TypeText() collapse; Click/Move untouched
- Delete: `WpfResourceScopeExtensions` (`WpfResourceService.cs:153-168`); call site becomes `application is null ? scopes : scopes.Append((application, "Application"))` (finding 40)

- [x] **Step 1:** Failing test for the journal name drift (FrameworkContentElement name now
  captured). Commit, then implement finding 36 and the rest in any order; each finding's fix is
  fully specified above and in the findings doc.
- [x] **Step 2:** `dotnet build && dotnet test` (Wpf test project + full suite) — green. Commit:
  `refactor(wpf): local DRY/YAGNI cleanups (findings 34-40)`

### Task 15: WinUI local cleanups `[subagent]`

**Findings:** 10, 11, 30, 31, 32, 33, plus finding 35's WinUI sibling and finding 40's WinUI
`AppendApplication`. Finding 11 includes a drift fix (fingerprint lacks the `peer as T` fallback).

**Files:**
- Modify: `src/XamlMcp.WinUI/Interaction/WinUiActionService.cs` — (finding 10) extract
  `ResolveAndValidate(ActionRequest)` (null check first, resolve+cast, known-pattern, disabled,
  Discover gate, scroll-percent validation — one canonical order) + `RunGuarded(pattern, element, func)`
  (InspectorRpcException-rethrow + four-exception `Cannot()` catch); delete sync `Scroll`
  (:257-273) + its switch arm (:64) — `ScrollAsync` is the single implementation; hoist the shared
  ChangeView offset math; migrate the sync-scroll tests at
  `tests/XamlMcp.WinUI.Tests/Interaction/WinUiActionServiceTests.cs:82-90,:112-118` to
  `InvokeActionAsync`. Also apply the `DispatchableVerbs` guard derivation (finding 35 sibling —
  WinUI's set includes Command).
- Create: `src/XamlMcp.WinUI/WinUiAutomation.cs` — `TryGetPeer(FrameworkElement)` =
  `FromElement ?? CreatePeerForElement` (with the exception guard), `TryGetProvider<T>(AutomationPeer?, PatternInterface)`
  = `GetPattern as T ?? peer as T`; adopt in `WinUiActionService.Provider<T>/TryProvider<T>`,
  `WinUiActionPatterns.Provider<T>`, and `src/XamlMcp.WinUI/Observation/WinUiTreeFingerprint.cs`
  AddProviderState/TryAdd — fixing the missing `peer as T` fallback drift (finding 11; failing
  test first for the fingerprint fix).
- Modify: `src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs` — (finding 30) generic
  `RunObservedAsync<TResult>(ObserveOptionsDto?, NodeRef?, Func<Task<TResult>>, Func<TResult, ChangeDigestDto?, ObservedSnapshotDto?, TResult>)`;
  ObservedSetProp/Action/Input become one-liners with `(r, d, s) => r with { Digest = d, Snapshot = s }`;
  optional `ObservedMethod` registration factory; do NOT add a Protocol interface. (finding 33)
  remove ctor chaining: extract `BuildMethods()`, parameterless ctor does `_methods = BuildMethods();`,
  internal ctor null-checks + composes inline + `BuildMethods()`; delete the private ctor, the
  dummy `bool compose`, `_ = compose;`, and the unreachable branch.
- Create: `src/XamlMcp.WinUI/Nodes/WinUiVisualTree.cs` — `GetTopRoot`, `EnumerateAncestors`,
  `GetChildren` (dedupe + GetChildrenCount/GetChild, explicit exception policy); adopt in
  `WinUiNodeRegistry.FindTopRoot/FindXamlRoot`, `WinUiObservationService.TopVisualRoot`,
  `WinUiTreeService.GetAncestors/GetChildren`, `WinUiTreeFingerprint.Children` (finding 31).
- Create: `src/XamlMcp.WinUI/WinUiRender.cs` — `ExceedsPixelCaps(double, double)` +
  `ReadBgra8Async(RenderTargetBitmap, CancellationToken)`; adopt in
  `WinUiObservationService.HashRootsAsync` and `WinUiScreenshotService.CaptureAsync`; RenderAsync
  + failure handling stay at call sites (finding 32).
- Modify: `src/XamlMcp.WinUI/Values/WinUiResourceService.cs:129` — delete `AppendApplication`,
  use LINQ `Append` (finding 40).

- [x] **Step 1:** Failing test for the fingerprint `peer as T` fallback (finding 11 drift), commit,
  then implement all items; each fix is fully specified above.
- [x] **Step 2:** `dotnet build && dotnet test` (WinUI test project + full suite) — green. Commit:
  `refactor(winui): local DRY/YAGNI cleanups (findings 10,11,30-33,35,40)`

### Task 16: MAUI local cleanups `[subagent]`

**Findings:** 8, 9, 20, 26, 27, 28, 29. Finding 28 includes a drift fix (input backend missing
hwnd==0 guard). Re-locate MAUI line refs by symbol (composition files changed post-findings).

**Files:**
- Create: `src/XamlMcp.Maui/Platform/MauiPlatformJournal.cs` (`internal sealed`, ctor knobs
  `int capacity = 512, int maxPathLength = 1024`); delete `Platforms/Windows/WindowsMauiPlatformJournal.cs`
  + `Platforms/Android/AndroidMauiPlatformJournal.cs`; update both compositions and the
  concrete-type dependencies in `WindowsMauiInputBackend.cs`, `WindowsMauiWindowRegistry.cs`,
  `AndroidMauiInputBackend.cs` (finding 8)
- Modify: `src/XamlMcp.Maui/MauiInspectorEndpoint.cs` — (finding 9) add the `RunObserved<TRes>`
  helper exactly as written in the finding (attach-callback shape; `with` cannot apply to a type
  parameter) + `ResolveOptionalLeaseAsync(NodeRef?, CancellationToken)` for the
  HandleScreenshot/HandleInput optional-lease blocks; HandleAction's required-lease code stays
- Modify: `src/XamlMcp.Maui/Composition/MauiInspectorComposition.cs` — (finding 20) the four
  optional backends become nullable (`IMauiScreenshotBackend?`, `IMauiInputBackend?`,
  `IMauiActionBackend?`, `IMauiPackagedFileBackend?`), delete the four bools; endpoint gates
  become null checks matching the `_assets` pattern; `MauiObservationService.HashRootsAsync`
  takes the nullable backend and skips pixel-hashing when null; `MauiUnavailablePlatform` shrinks
  to `IMauiPlatformViewResolver` + `IMauiPlatformJournal`
- Create: `src/XamlMcp.Maui/Platform/MauiPackagedFileBackend.cs`; delete the two per-platform
  copies; update both compositions (finding 26)
- Create: `src/XamlMcp.Maui/Platform/MauiHandlerResolution.cs` —
  `RequirePlatformView<TView>(IVisualTreeElement, string platformViewDescription)` returning
  `(IElement Logical, IElementHandler Handler, TView View)` with the existing message texts +
  the `Unsupported(string)` factory; adopt in both view resolvers; dispatcher/window/activity
  checks and lease staleness stay per-platform (finding 27)
- Modify: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiWindowRegistry.cs` — add
  `internal static nint RequireHwnd(Window window, string subject)`; adopt at the three sites
  (registry/view resolver/input backend), closing the input backend's missing zero-handle guard
  (finding 28; failing test first if the input backend is unit-testable, else document in commit)
- Modify: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiDispatcher.cs` — delete the dead sync
  `RunAsync<T>(Func<T>,…)` overload; optional static-factory reduction is skipped (judgment call
  per the finding — the load-bearing fix is the dead overload) (finding 29)

- [x] **Step 1:** Implement findings 8 and 26 (shared Platform/ types) first — they change the
  composition roots the other items touch.
- [x] **Step 2:** Implement 20, then 9, 27, 28, 29.
- [x] **Step 3:** `dotnet build && dotnet test` (Maui test project + full suite) — green. Commit:
  `refactor(maui): local DRY/YAGNI cleanups (findings 8,9,20,26-29)`

### Task 17: Uniform disabled-capability semantics + conformance test `[inline]` (after Tasks 14–16)

**Findings:** 18 uncontested subset (decision D5).

**Files:**
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs:148-162` — HandleAsync gains the routing-level
  `entry.Enabled` check → `UnsupportedCapability` (today Avalonia invokes handlers without
  checking Enabled)
- Modify: the four endpoints' disabled entries to the null-handler shape where not already done
  by Tasks 14–16
- Test: `tests/XamlMcp.Tests/` — a conformance test asserting a disabled capability returns
  `UnsupportedCapability` on every endpoint that exposes disabled entries (use each framework's
  test project where the endpoint can't be constructed from net10.0 tests; the Avalonia case
  lives in XamlMcp.Tests)

- [x] **Step 1 (failing test):** Avalonia: disabled entry → `UnsupportedCapability` (currently
  invokes the handler). FAIL. Commit: `test(avalonia): pin disabled-capability routing semantics`
- [x] **Step 2:** Implement the Enabled check; equivalent assertions in WPF/WinUI/MAUI test
  projects (should already pass). Green. Commit:
  `fix(agents): uniform disabled-capability semantics (finding 18, D5)`

### Task 18: Server YAGNI cleanups `[subagent]`

**Findings:** 42, 43, 44, 45.

**Files:**
- Modify: `src/XamlMcp.Server/Transport/IAgentConnector.cs` (delete `Kind`), `NamedPipeAgentConnector.cs:16`, `AndroidForwardConnector.cs:41`; remove the four test-fake stubs (`AgentClientStreamTests.cs:85`, `AndroidAdbCatalogSourceTests.cs:332`, `CompositeAgentCatalogTests.cs:229,:238`) and the literal assertion in `AndroidForwardConnectorTests.cs:26` (finding 42)
- Modify: `src/XamlMcp.Server/AgentSession.cs` — delete unread `DirectoryOverride` (:26, :40);
  public ctor chains: `public AgentSession(string? directoryOverride = null, IDriverHost? driver = null) : this(new CompositeAgentCatalog([new DesktopDiscoveryCatalogSource(directoryOverride)]), driver) { }`; do NOT unify with Program.cs composition (finding 43)
- Modify: `src/XamlMcp.Server/AgentClient.cs:44` — DTO `ConnectAsync` overload public → internal
  (InternalsVisibleTo already admits the test callers) (finding 44)
- Modify: `src/XamlMcp.Server/Tools/AppTools.cs:24-25` — delete sync `ListApps()`; update
  `ToolContractTests.cs:40` and `:95` to `await tools.ListAppsAsync(CancellationToken.None)` (finding 45)

- [x] **Step 1:** Apply all four; `dotnet build && dotnet test` — green.
- [x] **Step 2:** Commit: `refactor(server): YAGNI cleanups (findings 42-45)`

### Task 19: Driver internal cleanups `[subagent]`

**Findings:** 12, 47, 48. Finding 12 is a race fix — bug-fix pattern where testable.

**Files:**
- Modify: `src/XamlMcp.Driver/DriverService.cs` — (finding 12) `ResolveRef` returns
  `(nint Hwnd, int Generation, int Pid)` captured under `_gate`; `WindowAct` passes the pid into
  `CloseWindow(hwnd, node, pid)`; both enumeration sites use the parameter; lift the magic 500 ms
  settle into `DriverOptions.CloseSettleDelay`; route it and the DialogWait poll sleep through a
  single injectable delay helper so the `_time.GetUtcNow(); // touch clock` workaround (:110)
  is deleted
- Modify: `src/XamlMcp.Driver/DriverOptions.cs` (add `CloseSettleDelay`)
- Modify: `src/XamlMcp.Driver/Uia/IUiaNode.cs:10-12`, `Uia/FlaUiSurface.cs:40-44`,
  `tests/XamlMcp.Driver.Tests/FakeUiaNode.cs:12-14` — delete `SupportsInvoke/SupportsValue/SupportsWindowPattern` (finding 47)
- Modify: `src/XamlMcp.Driver/DialogMatcher.cs` — add `public const string NativeDialogClassName = "#32770";`
  + `FindNewOwnedNativeDialogs(baseline, current)`; replace both DriverService call sites (:96-97, :251) (finding 48)

- [x] **Step 1 (finding 12):** Failing test under fake time for the pid-capture race if
  constructible; otherwise a test pinning `CloseSettleDelay` is honored via TimeProvider. Then
  implement all three findings.
- [x] **Step 2:** `dotnet build && dotnet test` (Driver tests + full suite) — green. Commit:
  `fix(driver): capture pid under gate, injectable delays; drop dead Supports* flags; consolidate dialog classification (findings 12,47,48)`

### Task 20: Driver contract changes — slugs + typed IDriverHost `[inline]` (after Task 0)

**Findings:** 49 (D6), 52 (D7). Contract changes — Task 0's amendments must be committed first.

**Files:**
- Modify: `src/XamlMcp.Driver.Contracts/IDriverHost.cs` — typed returns
  (`DialogWaitResult`, `DialogActResult`, `IReadOnlyList<WindowInfo>`, `WindowActResult`) + doc
  comment updated to the D6 slug vocabulary
- Move: `src/XamlMcp.Driver/DriverJson.cs` → `src/XamlMcp.Driver.Contracts/DriverJson.cs`
  (zero-dep: STJ is in-box for net10.0; wire profile — camelCase, string enums — lives beside the
  records)
- Modify: `src/XamlMcp.Driver/DriverService.cs` — return typed records (serialization removed);
  slug renames per D6: `stale-dialog` → `stale-ref` (:191, :267, :297), unknown action →
  `unsupported-action` (:141, :224), `:348` window-act reclassify to `act-failed`;
  `NullDriverHost` signatures updated
- Modify: `src/XamlMcp.Server/Tools/DriverTools.cs` — serialize once in `Call` (byte-identical
  JSON output — assert in test)
- Modify: `docs/plans/M11-xamlmcp-driver.md` slug references (as-built record note)
- Test: driver + server tool tests updated to the typed seam; one test asserts the serialized
  output of each tool is byte-identical to the pre-change golden shape

- [x] **Step 1 (failing tests):** Update driver tests to expect the new slugs (red), commit;
  implement the renames (green), commit (`fix(driver): domain-neutral slug vocabulary (finding 49, D6)`).
- [x] **Step 2 (typed seam):** Golden-output test first (capture current JSON), then switch
  `IDriverHost` to typed returns + `DriverTools.Call` serialization; golden test proves
  byte-identical wire output. Full suite green. Commit:
  `refactor(driver): typed IDriverHost seam, single serialization point (finding 52, D7)`

---

## Gates (Definition of done)

- [x] **G1:** All plan tasks checked; `dotnet test` green AND
  `dotnet test -p:AvaloniaTestVersion=12.1.0` green.
- [x] **G2:** `/verify` end-to-end against the live TestHost loop (tree/props/setProp/input with
  observation on — exercises digest, dispatch gate, journal, registry paths end to end).
- [x] **G3:** Independent architecture and adversarial reviews covered the M23 implementation diff
  (`1f17083..edff657`) plus post-merge commits `504247e` and `0da4c56`; all findings were
  triaged and fixed as recorded below. (`m22` was never tagged, so the ratified-plan commit is the
  correct implementation baseline.)
- [x] **G4:** `docs/framework-feature-matrix.md` did not require an update because no advertised capability
  changed (none expected); update the findings doc header status line to
  "Status: implemented in M23 (see docs/plans/M23-solid-dry-yagni-refactor.md)".
- [x] **G5:** Tag `m23`; roadmap status row → `done (2026-08-01)` in the closing commit.

## Task dependency summary

- Task 0 → everything (change control).
- Task 6 → Task 9 (Avalonia dictionary facts).
- Task 10 → Task 14's journal name-drift fix (journal type moves first).
- Tasks 14–16 → Task 17 (null-handler shape lands per-framework first).
- Task 0 → Task 20 (contract amendments).
- Everything else is order-independent within its phase; Phase 3 tasks are mutually independent.

## Self-review record

- Spec coverage: findings 1–6, 8–17, 18(uncontested), 19–52 all mapped to tasks; 7 and
  18(contested) explicitly out of scope with reasons; Appendix A items are refuted/withdrawn and
  intentionally unimplemented.
- Finding 6 is subsumed by Task 1 (the Protocol helper supersedes the Avalonia-local helper the
  finding proposed — finding 19 notes this).
- Finding 4 is subsumed by Task 7 Step 3.
- Type-consistency: `ProtocolObserveRules`, `ChangeDigestBuilder.Diff`, `SerializedDispatchGate`,
  `NodeRegistry<TNode>`, `TreeFingerprint.Capture`, `VersionedJournal<TEntry>` names are used
  consistently across consuming tasks.

## M23 final review record (2026-08-01)

Two independent reviewers examined the complete implementation range and the two post-merge
cleanup commits. The post-merge commits had no findings. All implementation findings were fixed:

| Severity | Finding | Resolution |
| -------- | ------- | ---------- |
| high | Recursive `TreeFingerprint.Capture` could overflow the stack before reaching its 10,000-node bound | Replaced recursion with an explicit depth-first stack; a 10,001-node chain regression test proves bounded truncation without stack growth |
| important | An abortable dispatch could report `OutcomeIndeterminate` when the operation completed between the timeout race and a failed abort | Re-check completion after `tryAbort()` returns false and return the completed result; covered by a deterministic late-completion test |
| important | The authentication constructor change removed the public `(Stream, handler, bool leaveOpen)` behavior | Restored the legacy overload without creating overload ambiguity; a loopback test exercises its stream-lifetime behavior |
| medium | A close could read process liveness from a concurrently replaced attachment, while the first remediation held the lifecycle lock across UI Automation | Added reference-counted, attachment-scoped process leases; concurrent reattach now completes during a blocked close while the in-flight action retains its original process identity |
| important | Disposal could tear down UI Automation during an active action and still permit a later reattach | Disposal now invalidates the generation, waits for registered operations, and rejects reattachment; a blocked-close test exercises the lifecycle behavior |
| minor | Avalonia's disabled styles registry entry still stored a non-null handler, contrary to D5 | Made handlers nullable and constructed the disabled entry through the shared handlerless shape |

Verification used the full gates once, then focused tests after review fixes to avoid redundant
matrix runs: Debug build clean (0 warnings/errors); shared tests passed on Avalonia 11.3.18 and
12.1.0 (1,101 passed and 22 environment-gated skips on each); live TestHost verification passed
11/11 grouped checks. Focused regressions passed for fingerprints (6), dispatch (3), JSON-RPC
loopback (18), disabled capabilities (1), and DriverService (20).

## Codex review record (pre-M23 release gate, 2026-07-25)

`codex exec` review of `git diff m19..HEAD` (28 commits, 79 files — the M18/M20–M22 release-gate
and backend work, run as the G3 gate before M23 implementation starts). Ten findings, all in the
release gate and consumer proofs rather than the agent code; Codex found no concurrency defect in
the dispatch gates, journals, or registries, and no issue with the Compat reflection pattern.
All ten fixed:

| # | Severity | Finding | Fix |
| - | -------- | ------- | --- |
| 1 | high | `winui-release` gate can never pass: filter includes tests that skip unconditionally in Release, and `Assert-ReleaseTrxGate` requires `notExecuted=0` | `Invoke-ReleaseTests.ps1`: added a `winui-debug` gate and excluded the three Debug-only classes from the Release filter. Codex named only `WinUiDriverLiveTests`; `LiveWinUiSampleTests` and `WinUiSampleAgentDiagnostics` (both `[WinUiSampleFact]`) had the same defect — ~10 skipped tests, not 1 |
| 2 | high | WinUI/MAUI consumer proofs kill the app then require its discovery credential gone; `Process.Kill` skips the managed shutdown that deletes it, so the `finally` always throws | Probes gained a close affordance (`consumerCloseButton`); the tests drive it, wait for exit, and poll for cleanup — the pattern Avalonia/WPF already used. `Stop-ReleaseConsumerProcess` + `Assert-ReleaseDiscoveryCleared` added as a shared, non-throwing safety net in all four proofs |
| 3 | high | Git cleanliness and commit identity checked only at preflight; packing then reads the mutable worktree | `Assert-ReleaseWorktreeUnchanged` re-verifies status and HEAD immediately before `Invoke-ReleasePack` |
| 4 | medium | LIFO cleanup releases the repository lock first, so a second run can start while the first still deletes restore caches | `Register-ReleaseCleanup -Last` puts the lock in a `FinalCleanup` stack drained after everything else |
| 5 | medium | Validator calls a bare nuspec version "pinned exactly"; bare means `>=` in NuGet range syntax | `Directory.Build.targets` rewrites internal `ProjectReference` dependencies to `[1.0.0-preview.1]`; validator now requires the bracketed form. Verified by packing `XamlMcp.Avalonia`: internal deps exact, third-party `Avalonia 11.3.18` still a minimum |
| 6 | medium | Packaged Driver validation checks only ZIP entry names, so a truncated or stale assembly passes every gate | `Assert-ReleaseManagedAssemblyEntry` reads each packaged `.dll` (CRC-checked), rejects truncation, and verifies managed metadata and assembly name via `PEReader` |
| 7 | medium | Consumer tests do not prove input and action independently; a no-op input backend is masked by the action that follows | Avalonia/WPF assert with a reset between the two; WinUI asserts the click counter at 1 then 2; MAUI asserts `consumerStatus` after the input click |
| 8 | medium | `NotifyEditChanged` uses blocking `SendMessageW`; a dialog that stops pumping hangs the server | `SendMessageTimeoutW` with `SMTO_ABORTIFHUNG` and a 2 s bound; the notification is advisory, so a timeout is dropped |
| 9 | medium | Every release command waits with parameterless `WaitForExit`; a hung gate strands lock, junction, and processes with no evidence | Bounded waits with process-tree termination in `Invoke-ReleaseProcess` (1 h default), `Invoke-ReleasePreflightCommand` (15 min), and ADB forward cleanup (60 s); captured output is preserved in the log |
| 10 | low | `checksums.sha256` (the acceptance marker) is written before evidence, so a run that fails while reporting can retain it | Written after evidence, staged and moved into place so a throw mid-write cannot leave a partial file |

Verification: solution builds clean in Debug and Release (0 warnings); shared suite green on
Avalonia 11.3.18 and 12.1.0 (501 passed); Driver 47, MAUI net10.0 209, WPF ReleaseContract 3, WinUI
Release-gate filter 127 passed. Both attach probes build against a local package feed. All 13
release/proof scripts parse.

Not verified here — needs the interactive desktop release run: the four remaining `winui-release`
skips are `[WinUiDesktopFact]` gated on `XAMLMCP_DESKTOP_TESTS=1`, which the gate environment sets
(static reading, not executed — those tests inject synthetic desktop input); and the finding 2 and
7 consumer-proof paths only execute inside a full local preview run.
