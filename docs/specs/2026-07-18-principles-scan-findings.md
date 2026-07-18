# SOLID / DRY / YAGNI scan — findings (2026-07-18)

Status: **partially resolved** — F1 (`2c2a852`+`389aac7`), F2 (`0c0bcfc`+`d5a5dcc`),
F3 (`cdd36d9`+`3d36689`+`5964b75`, amendment A2), F4 (`67fa06c`), F13 fixed; the rest open.
Scope: full source scan of `src/XamlMcp.Protocol`,
`src/XamlMcp.Avalonia`, `src/XamlMcp.Server`, plus a structural pass over
`tests/XamlMcp.Tests`. Method: five parallel area reviews, high-severity claims re-verified
against source before inclusion. Line numbers are as of the **uncommitted working tree** on
top of `f9b811c` (most source files carry uncommitted edits, so HEAD line numbers differ).

Intentional design decisions were **not** flagged: the Compat reflection shim (design §3.1),
hand-rolled framing/JSON-RPC (zero-dep Protocol), terse doc comments, named-pipe +
discovery-file transport.

## Severity key

- **H** — correctness- or security-adjacent; should be fixed deliberately.
- **M** — real drift risk or structural debt; batch into the next milestone touching the file.
- **L** — noted for completeness; fix opportunistically.

---

## F1 (H, DRY→correctness) — change digests miss long-text changes — **fixed**

`TreeFingerprint.ExtractText` truncates to 256 chars **before** storing
(`src/XamlMcp.Avalonia/Observation/TreeFingerprint.cs:100-102`); `ChangeDiff.CompareFacts`
diffs the truncated strings (`src/XamlMcp.Avalonia/Observation/ChangeDiff.cs:96`). A text
change entirely past character 256 truncates to identical before/after values, so the digest
reports no `"text"` change. Root cause is a second, drifted copy of the extraction rule:
`TreeService.ExtractText` (`src/XamlMcp.Avalonia/Nodes/TreeService.cs:194-208`) is
deliberately unbounded — its own comment explains why — but the fingerprint copy truncates
inline. An optional `pixelHash` can catch the change; the digest alone cannot.

**Fix:** extract one shared text-extraction helper (cap as caller parameter); fingerprint
should store or hash the untruncated text and truncate only for display. Failing-test-first
per coding guidelines.

## F2 (M, lifecycle) — discovery file can be resurrected after disposal — **fixed**

`InspectorServer.RefreshMainWindowTitle` (`src/XamlMcp.Avalonia/Hosting/InspectorServer.cs:89-93`)
calls `DiscoveryFile.Rewrite` with no disposed check, and `Rewrite`
(`src/XamlMcp.Avalonia/Hosting/DiscoveryFile.cs:54-55`) has no guard either. `AttachCore`
posts the title refresh at `DispatcherPriority.Background`; if it runs after (or races)
`DisposeAsync` — which deletes the file — it recreates a live-looking discovery file for a
dead server, violating the documented discovery-file lifecycle invariant. Impact is
stale-discovery pollution plus a lingering token file on disk (the dead server cannot accept
the token, so this is not direct credential exposure; catalog pruning eventually removes it).

**Fix:** a bare `_disposed` check in `RefreshMainWindowTitle` is itself race-prone (check
passes → dispose deletes → rewrite recreates). Serialize `Rewrite` and `Dispose` behind the
same lock/disposed state **inside `DiscoveryFile`**, making a post-disposal rewrite a
structural no-op.

## F3 (M-H, DRY) — action-pattern vocabularies string-synced by hand — **fixed (A2)**

Discovery (`src/XamlMcp.Avalonia/Values/PropertyService.cs:56-104`) and dispatch
(`src/XamlMcp.Avalonia/Interaction/ActionService.cs:44-57`) each spell the pattern literals
(`"invoke"`, `"toggle"`, …) independently; a typo compiles and fails only at runtime.
Additionally, 2 of 8 families intentionally don't round-trip — discovery advertises the UIA
family names `"expandCollapse"`/`"selectionItem"` while dispatch accepts the verbs
`"expand"`/`"collapse"`/`"select"`/`"addToSelection"`/`"removeFromSelection"` — documented
only in `docs/plans/M6-input-actions-assets.md:661-665`, not at either call site.

**Fix:** two parts. Shared constants/table stop typo drift, but do **not** fix the round-trip
mismatch — `getProps` promises supported action patterns yet returns two values `invokeAction`
rejects. Fixing that requires a wire-level change (advertise the verbs, or an explicit
family-with-actions shape), so: design-doc amendment first, then the shared table.

## F4 (M, YAGNI) — `JsonRpcResponse` has zero consumers — **fixed (deleted)**

`src/XamlMcp.Protocol/JsonRpc/JsonRpcMessages.cs:25` defines the read-side envelope "for
clients parsing responses", but `AgentClient.ParseResponse`
(`src/XamlMcp.Server/AgentClient.cs:248-289`) hand-walks a `JsonDocument`, and
`LoopbackTests` defines its own local envelope record. Three implementations of one concept;
the shared one is dead.

**Fix:** delete it, or redesign it deliberately. Naively deserializing `AgentClient` through
the current record would *weaken* validation: its `"2.0"` default masks a missing `jsonrpc`
member, and nullable `Result`/`Error` cannot distinguish absent from explicitly-null —
`ParseResponse`'s presence/exclusivity/version/id checks must be retained whichever way.

## F5 (M, SRP/OCP) — `InspectorService` concerns + double-maintained method catalog — **fixed (method registry); SRP class-split deferred**

`src/XamlMcp.Avalonia/InspectorService.cs` is composition root (ctor wires 10 services),
14-arm wire-method router (`HandleAsync`), param binder (`Params<T>`), and observe
orchestrator (`RunObserved`). The router switch and `BuildCapabilities().Tools` are two
hand-maintained enumerations of the supported surface with no compile-time link.

**Fix (opportunity):** note the capability keys are **not** 1:1 with methods
(`search.styleClass`, `input-raw`, `action.command`, `observe` are feature flags), so a flat
`(method, handler, capabilityKey)` registry does not model this. Either a richer registry
(method entries + independent feature flags) or — cheaper — keep both lists and add a
contract test asserting every routed method has a capability entry.

## F6 (M, SRP+DRY) — pixel-hash rendering shares an unfactored core with `ScreenshotService` — **ceilings unified (ResponseLimits); extraction wontfix**

`ObservationService.HashRoots` (`src/XamlMcp.Avalonia/Observation/ObservationService.cs:141-177`)
repeats `ScreenshotService.Capture`'s rendering **core** — same ceilings (`8192`/side,
`16_777_216` total pixels), same `PixelSize`→`Vector(96·scaling)`→`RenderTargetBitmap`→`Save`
sequence; its comment says "same note as ScreenshotService". The surrounding policies differ
deliberately (screenshot: target resolution, typed validation, background compositing,
byte-limit errors; hashing: skip-on-failure, top-levels only), so this is a shared core, not
a verbatim clone. Separately, `RunObservedAsync` (~100 lines) owns validation, scope
resolution, fingerprinting, settle orchestration, rendering, diffing, and snapshot
resolution (SRP).

**Fix:** share the ceiling constants first (see F10 — that is the real drift risk); extract a
common render-to-bitmap helper only if both call sites' policies stay explicit at the call
site.

## F7 (M, DRY) — property-collection copy-paste — **fixed**

The "registered ∪ attached AvaloniaProperties, deduped" block is verbatim in
`src/XamlMcp.Avalonia/Interaction/CommandSlots.cs:20-35` and
`src/XamlMcp.Avalonia/Values/PropertyService.cs:199-215`; the CommandSlots comment
acknowledges the twin instead of extracting it.

## F8 (M, DRY) — logical-ancestor host walk duplicated — **fixed**

`ResourceService.HostChain` (`src/XamlMcp.Avalonia/Values/ResourceService.cs:70-89`) and
`StyleService.CollectStylesCollections` (`src/XamlMcp.Avalonia/Values/StyleService.cs:54-73`)
both implement "node → logical ancestors filtered to `StyledElement` → `Application.Current`",
differing only in projection. A shared walk helper gives host-precedence changes one landing
site.

## F9 (M, DRY/type-safety) — stringly-typed input fields duplicate validation — **parser extracted; enums wontfix**

`InputDtos` fields with closed value sets (`Kind`, `Button`, `Direction`, `Mechanism`) are
bare strings, so `InputService` writes the same direction guard twice
(`src/XamlMcp.Avalonia/Interaction/InputService.cs:83-104` and `:202-218`).

**Fix:** short term, extract a shared direction parser (kills the duplication with no wire
change). Enums are only an upgrade with a strict converter — the default
`JsonStringEnumConverter` accepts integer/undefined values, which would *weaken* today's
typed unknown-value errors — and are a **wire-contract change: design-doc amendment first.**

## F10 (M, DRY) — scattered response ceilings — **fixed (ResponseLimits)**

`ServerMaxBytes = 8 MiB` declared independently in
`src/XamlMcp.Avalonia/Values/ScreenshotService.cs:25` and
`src/XamlMcp.Avalonia/Assets/AssetService.cs:15`; pixel ceilings live in two files (see F6).
A single `ResponseLimits` class makes the design §4 bounded-response policy auditable in one
place.

## F11 (L, DRY) — `Digest`/`Snapshot` trailing pair in four result DTOs

`InputResult`, `PseudoClassResult`, `ActionResult`, `SetPropResult` each redeclare
`ChangeDigestDto? Digest = null, ObservedSnapshotDto? Snapshot = null`
(`src/XamlMcp.Protocol/InputDtos.cs:52-53` et al.) — four coordinated edit sites for one
concept. Downgraded to L: this is declarative wire shape, not duplicated behavior, and no
shape-preserving fix exists today (flattening into an embedded DTO changes JSON shape; an
interface doesn't remove the declarations; no source generation is in place). Accept it, or
propose a concrete generation design if the pair ever grows.

## F12 (M, DRY) — mutation-tool description boilerplate ×4 — **fixed**

`src/XamlMcp.Server/Tools/InteractionTools.cs` repeats a ~90-word caveat tail and four
identical observe-parameter `[Description]`s across `SetProp`/`PseudoClass`/`Input`/`Action`;
a `ToolContractTests` contract test (line 592) polices the drift among other things.
`[Description]` accepts `const string` concatenation — shared consts remove the authoring
duplication; the test stays (it verifies the user-visible caveats exist at all, not just
that copies agree).

## F13 (M, DRY, tests) — `Mcp/` test classes lack a shared fixture — **fixed**

`CreateTempDirectory`, `WriteDiscoveryFile`/`WriteInstance`, and `SampleCapabilities` are
duplicated across `ToolContractTests`, `AgentSessionTests`, `AppCatalogTests`
(+`AgentClientTests`), and ~35 test methods repeat the identical
`try { … } finally { Directory.Delete(…) }` wrapper. A
`TempDiscoveryDirectory : IDisposable` + shared `McpTestSupport` helper collapses it.
(No existing temp-dir fixture precedent — `HeadlessFixture` is a shared UI session, a
different concern — so this introduces the pattern.) Ranked M: largest mechanical cleanup
found, but test-only, not correctness-adjacent.

## F14 (L) — best-practice notes — **mostly fixed; search bounding and sync list-apps IO deferred**

- **Unbounded search walk:** `TreeService.Search.cs:67-76` collects every match before paging,
  unlike `GetTree`'s early break. Caveat: exact `TotalMatches` requires the full walk —
  bounding is a contract change, not a free fix.
- **Per-node `ToList()`:** `TreeService.GetChildren` (`TreeService.cs:160`) copies
  `VisualChildren` for every visited node; `TreeFingerprint.Walk` foreaches directly — the
  two traversals disagree. Search also recomputes the list per matched node for `.Count`
  (`TreeService.Search.cs:163`).
- **Signal-free broad catches:** `AssetService.cs:35-46` and `ObservationService.cs:169-173`
  catch bare `Exception` without binding; rationale documented, but real bugs are
  indistinguishable from the expected case. Bind and trace.
- **Framing hot path:** `FrameReader.cs:63-129` reads headers one awaited byte at a time and
  allocates via `Split` per frame; `FrameWriter` shows the pooled pattern to copy if volume
  grows.
- **`PopupRegistry` (SRP):** also journals general window show/hide; the `PopupRoot`
  double-count guard exists only because two concerns share the class
  (`PopupRegistry.cs:145-158`).
- **Minor:** duplicated catch clauses in `JsonRpcConnection.RunAsync` (collapsible into one
  exception filter); triplicated IO-swallow idiom in `DiscoveryCatalog`; sync file I/O in the
  `list-apps` tool path (`AppTools.cs:36-49`); `_inputMembers`/`_allMembers` re-list members
  in `AvaloniaCompat.cs:27-35`; `AvaloniaCompat.Capabilities` recomputed per access;
  `InspectorErrorCodeNames.Name()` recomputes kebab-case per call; identical
  `TextContentBlock` metadata built twice in `InspectionTools.BuildOpenAssetBlocks`;
  media-type routing (`ParseMediaType`/`IsTextMediaType`) living in the "thin passthrough"
  `InspectionTools`; `ValueCodec` lists the 11 numeric primitives twice (`ValueCodec.cs:30`,
  `:375-378`); duplicate positive-guard blocks within `ScreenshotService.ResolveVisual` and
  `ResourceService.GetResources` branches.

## Non-findings (checked, deliberately not flagged)

- No unused public surface in the Avalonia services — all ten are wired in
  `InspectorService`.
- Protocol DTOs are uniformly `sealed record` with init-only/positional members.
- No vacuous tests found in the sampled `Mcp/` pass; contract tests assert values, not just
  key presence.
- `DiscoveryCatalog.ReadEntries` deleting unreadable files is documented amendment A1
  behavior (method-level doc could restate it, but the class doc covers it).

## Closed decisions (2026-07-18)

- **F9 enums: wontfix.** The duplicated validation is gone (shared parser). Migrating the
  closed-set fields to enums is a broad wire-contract change whose default converter would
  *weaken* validation (accepts integers/undefined values) — negative cost/benefit for zero
  remaining duplication.
- **F6 renderer extraction: wontfix.** The ceilings (the real drift risk) are shared via
  `ResponseLimits`; the remaining ~6-line render sequence sits inside deliberately different
  policies (typed errors + compositing vs. skip-on-failure), so extraction would hide the
  policy split for no dedup gain.
- **F14 search bounding: deferred with intent.** Bounding `CollectMatches` changes the exact
  `TotalMatches` contract; if pursued, it needs a design-doc amendment defining
  truncated-total semantics first.

## Post-fix review residuals (2026-07-18 /code-review + codex passes)

Accepted, not fixed — noted for future milestones:

- **Server tool-description verb list** (`InteractionTools.cs:148,159`) hand-spells the 11
  pattern verbs twice; `ActionPatterns` is internal to the Agent assembly and the Server only
  references Protocol, so cross-assembly single-sourcing is structural. The round-trip
  contract test (`Every_Advertised_Pattern_Should_Be_Accepted_By_InvokeAction`) guards the
  wire contract; the prose can still drift.
- **Temp-dir idiom** in `Hosting/InspectorServerTests` and the three `EndToEnd/Live*Tests`
  files — migrated onto `TempDiscoveryDirectory` (second pass).
- **`ValueCodec.MaxTextLength`** (no-ellipsis, value-encoding cap) coincidentally equals
  `NodeText.MaxDisplayLength`; different domains, left separate deliberately.
- **`InspectorServer.RefreshMainWindowTitle`** still mutates `_instance` after disposal
  (inert — no other reader); the file-level guard lives in `DiscoveryFile`.
- **`NodeText.Truncate`** surrogate-pair split at the cap boundary — fixed (second pass):
  the cut backs off one unit rather than stranding a high surrogate.
- **Race test for `DiscoveryFile`**: codex suggested an injectable file-op barrier to test
  the rewrite/dispose interleaving deterministically; declined — the lock makes the race
  structurally impossible and the seam would exist only for that test.
- **`TreeService.GetChildren` returns the live `VisualChildren` list** (no per-node copy,
  F14): two review angles flagged pathological mid-walk mutation
  (`InvalidOperationException`), a third refuted it mechanistically — the walk is synchronous
  on the UI thread, never pumps the dispatcher, and reads only framework `GetValue` paths
  that execute no user code. Kept (matches `TreeFingerprint.Walk`'s existing live iteration);
  revisit if an app-defined control ever proves able to mutate the tree during a walk.
- **Capability contract test is itself a hand-maintained catalog** (codex): a routed method
  omitted from the test's map goes unchecked. Documented in the test; the deferred F5
  method-registry refactor is the structural fix.

## Suggested order

1. **F1** — failing-test commit, then fix (digest correctness).
2. **F2** — serialize rewrite/dispose inside `DiscoveryFile` (lifecycle hygiene).
3. **F3** — design-doc amendment for the pattern vocabulary, then the shared table.
4. **F13** — mechanical test cleanup, large payoff.
5. **F4** — delete (or deliberately redesign) `JsonRpcResponse`.
6. Remainder batched into whichever milestone next touches the files; F9's enum option (if
   taken) needs a design-doc amendment first (wire contract).
