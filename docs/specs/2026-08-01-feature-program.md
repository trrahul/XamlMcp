# Reliable XAML agent feature program

**Date:** 2026-08-02
**Baseline:** `1.0.0-preview.2`
**Status:** approved feature program; M23.5–M26 complete, M29–M34 not started
**Roadmap:** [milestones and task governance](../roadmap.md)
**Governs:** M23.5, M24, M25, M26, M29, M30, M31, M32, M33, M28, M34, M27

## 1. Purpose

This program makes XamlMcp easier to target, safer to automate, and deeper to diagnose across
Avalonia, WPF, WinUI 3, and MAUI. It replaces separate planning documents with one implementation
contract.

The program has six committed outcomes:

1. A client can name and act on elements without refreshing snapshot references before every call.
2. Multi-step automation can wait, inspect coordinates, and return evidence in bounded calls.
3. XAML-specific diagnostics explain bindings, templates, value origins, focus order, and later
   layout/binding churn.
4. Secure values, framework capability gaps, and partial captures are explicit rather than silent.
5. One cross-agent conformance harness prevents framework-local implementations from drifting.
6. A client can follow the same application across a rebuild without reusing process identity,
   credentials, snapshots, or node references from the previous launch.

The primary product contract remains precise and capability-aware: one authenticated, local,
Debug-gated interface across four XAML frameworks, with exact feature and platform limits. Framework
breadth is useful only when shared behavior is enforced and differences are reported honestly.

## 2. Baseline and final surface

`1.0.0-preview.2` ships 19 MCP tools:

| Group | Tools |
|---|---|
| [AppTools](../../src/XamlMcp.Server/Tools/AppTools.cs) | `list-apps`, `attach` |
| [InspectionTools](../../src/XamlMcp.Server/Tools/InspectionTools.cs) | `tree`, `search`, `ancestors`, `props`, `styles`, `resources`, `assets`, `screenshot`, `open-asset` |
| [InteractionTools](../../src/XamlMcp.Server/Tools/InteractionTools.cs) | `set-prop`, `pseudo-class`, `input`, `action` |
| [DriverTools](../../src/XamlMcp.Server/Tools/DriverTools.cs) | `dialog-wait`, `dialog-act`, `window-list`, `window-act` |

The primary feature batch adds five tools: `wait-for`, `hit-test`, `bindings`, `sequence`, and `focus-order`. It
ships 24 tools if M31 retains `window-list`, or 23 if M31 retires it. Tool count is a recurring schema
cost for AI clients, so new depth belongs in results and shared contracts rather than a separate tool
for every operation. M34 extends `attach` and adds no tool. Later feedback-gated candidates do not
change this count until usage selects and scopes them.

## 3. Phases and milestones

| Phase | Milestones | Outcome |
|---|---|---|
| 0 — Converge the foundation | M23.5 | Fix shipped cross-agent drift; share mutation and registry policy; establish conformance |
| 1 — Reliable identity and observation | M24, M25 | Durable targets, ambiguity errors, waiting, hit-testing, screenshot node maps |
| 2 — XAML diagnostic depth | M26 | Binding, DataContext, and template diagnostics |
| 3 — Workflows and trust | M29, M30 | Typed action sequences, secure-write flags, default screenshot redaction |
| 4 — UI coverage and accessibility | M31, M32 | Foreign top-level roots and focus-order inspection |
| 5 — Contract closure | M33 | Capability reasons and conformance across the final tool surface |
| 6 — Release foundation | M28 | CI, publishing, onboarding CLI, and public-protocol scenario execution |
| 7 — Session continuity | M34 | Wait for and authenticate a replacement application after rebuild |
| 8 — Usage-gated selection | M27 plus milestones added after selection | Select diagnostic and workflow depth from real use |

M23.5 blocks M24–M33. Within the feature batch, M25 depends on M24; M29 depends on M24 and M25;
M31 also depends on the shipped Driver from M11. M26, M30, and M32 can proceed independently after
M23.5 where staffing permits. M33 closes the primary feature surface. M28 then releases that surface
and supplies the CLI needed to gather feedback. M34 adds the one known workflow blocker that cannot
wait for feedback: continuity across rebuilds. Only after M28 and M34 ship does M27 select diagnostic
depth and any additional workflow milestone from observed use.

## 4. Feature decisions

These decisions govern milestone plans. A plan that disagrees amends this document first.

### FD1 — Durable locators are a target union, not a separate lookup tool

Every operation that accepts a node reference accepts a `target` that is either an exact
`{snapshotId, nodeId}` or a locator. Exact references remain useful for an operation immediately
following a walk. Locators remove the required discovery round trip for longer workflows.

Locator keys, in resolution precedence order, are `automationId`, `name`, `type`, `text`, and
`styleClass`, with optional `within` ancestor scoping and `nth`. Resolution happens at the last
responsible moment, inside the same UI-thread dispatch as the operation.

Structured keys are preferred over a selector string: they are schema-visible, independently
validated, and can produce candidate-bearing ambiguity errors.

### FD2 — Ambiguity is an error

A locator matching more than one element returns typed `ambiguous-target`, up to a bounded number
of candidates, and the properties that distinguish each candidate: automation id, name, text, or
nearest named ancestor. Resolution never silently chooses the first match. `nth` is the explicit
escape hatch when ordering is intentional.

### FD3 — Waiting takes a locator

`wait-for` accepts a locator because the target may not exist yet. It supports `exists`,
`notExists`, `visible`, `enabled`, `focused`, and a property predicate. It polls through bounded
UI-thread probes and honors cancellation and a bounded timeout.

The result is discriminated:

- `{ satisfied: true, reference }` for a positive condition;
- `{ satisfied: true, reference: null }` when `notExists` succeeds;
- a typed timeout carrying last-observed state, partial matches, and closest candidates.

### FD4 — Binding, DataContext, and template diagnostics form one answer

The `bindings` tool returns the XAML binding graph for a node: path, source, mode, converter, current
value, status, and errors; DataContext type and inheritance origin; templated parent; and control/data
template identity.

These facts stay in one tool because they answer one debugging question: why a control shows the
wrong value. One capability gate can then describe the whole diagnostic honestly on frameworks that
cannot expose it. OPEN-4 allows M26 to split the tool only if real capability boundaries require it.

WPF uses public `BindingOperations.GetBindingExpression`. Avalonia begins with Tier classification
against the reference/runtime split: `UntypedBindingExpressionBase` exposes public description,
error, priority, target-property, and target-type state, while binding entries are reachable through
the `GetStoreDiagnostic` frame list used by the existing styles shim. M26 must survive an Avalonia
Tier-S outcome as a documented capability gap. WinUI and MAUI degrade explicitly where their public
APIs cannot supply equivalent facts.

### FD5 — Release infrastructure precedes feedback-selected depth

CI, `doctor`, `init`, and a public-protocol scenario runner follow M33's stable primary contract and
land before feedback-selected depth. They make installation, failure diagnosis, reproducible use,
and feedback possible. Automated publishing still waits until the package identities and release set
are stable. Local verification remains mandatory throughout feature implementation; M28 turns that
verification into public automation without waiting on M27.

### FD6 — Product claims match verified behavior

Documentation describes developer outcomes, supported frameworks, capability gates, security
boundaries, and known limitations. It avoids unsupported priority or uniqueness claims. Empty or
unavailable results must not masquerade as successful inspection.

### FD7 — Visual observations carry their coordinate contract

`screenshot` can return an ordered node map—clipped bounds plus node reference per captured entry—
from the same capture and snapshot as the image. A client can correlate pixels with semantic nodes
without a separate tree walk or coordinate guess.

When part of the tree cannot render, the tool returns the image it captured plus a typed account of
the missing regions or nodes. It does not fail the entire capture.

`hit-test` and the screenshot node map share root resolution, logical/physical coordinate
transforms, clipping rules, and node identity. Their traversals stay distinct: point hit-testing
returns the stack at one coordinate, while the node map enumerates captured nodes and clipped bounds,
including nodes that cannot be reconstructed from point queries.

### FD8 — Sequences return per-step evidence

`sequence` runs ordered `input`, `action`, `set-prop`, `pseudo-class`, and `wait` steps as one
serialized agent operation. Each step resolves its locator when it acts. The sequence stops at the
first failure by default; an explicit flag continues. The result contains every step outcome and one
cumulative change digest.

Sequence steps accept locators only. A pre-sequence exact reference is the wrong identity for a flow
that can replace or create UI between steps. The implementation must yield the UI thread between
wait probes while retaining serialized operation ownership.

### FD9 — Same-process foreign windows appear as typed roots

Opt-in `tree` traversal includes same-process native top-level windows and dialogs as typed foreign
roots with a capability-limited node contract. The Driver's process scoping, trust boundary, and
destructive-action rules remain unchanged; only discovery becomes uniform.

The foreign walk is off by default so a bare `tree` pays no UI-Automation cost. M31 owns OPEN-3:
either teach `window-act` to accept a foreign-root target and retire `window-list`, or keep
`window-list` as the physical-geometry/actuation path while `tree` is the discovery path. Shipping
two identity spaces without documenting their relationship is not allowed.

### FD10 — Focus order is inspectable

`focus-order` reports traversal order for a scope, the focusable set, and focus traps. Existing key
input can drive Tab traversal but cannot explain it; this tool supports form automation and the
cross-framework accessibility audit.

### FD11 — Capability reasons and conformance are executable contracts

`attach` preserves `CapabilitiesDto.Tools` as boolean values for compatibility. It adds a parallel
optional reason map for false framework/app capabilities, using `not-instrumented` and
`framework-cannot`. A targeted tool reports `control-does-not` in its typed
unsupported-capability error, where control context exists.

M23.5 establishes the conformance harness around existing shared behavior. M33 expands it across
the final tool schemas, capability contracts, and action sets. Any cross-framework difference must
be either a failing test or a matching entry in the
[framework feature matrix](../framework-feature-matrix.md).

### FD12 — Secret discipline covers writes and pixels

Secure-input nodes are redacted in screenshots by default and reported as redacted. The opt-out is
explicit. `set-prop`, `input`, and `action` results flag mutations targeting secure-input nodes. The
existing masked-read discipline remains in force.

### FD13 — A future journal is M7's asynchronous sibling

M7 remains the authoritative observation for one mutating call: fingerprint before, settle, diff,
and attribute the bounded result to that call. If post-M34 usage selects a journal, it covers
asynchronous changes between cursor positions and reuses M7's normalized structural change shapes;
it does not introduce a competing diff model.

A cursor is independent of snapshot lifetime and scoped to one authenticated attachment generation.
Detach, process exit, or rebuild invalidates it. A cursor never resumes against a replacement
process, and journal entries never carry snapshot-scoped node references.

### FD14 — A future recording compiles to M29 sequences

If usage selects interaction recording, its output uses M29 step types, M24 locators, M25 wait
semantics, and the existing typed failure contract. Recording does not create a second replay format.
It records semantic events only, never video. Selector synthesis, semantic inference, and assertion
inference remain explicit implementation costs and require per-framework live evidence.

### FD15 — Application continuity does not preserve process identity

M34 extends `attach` so a client can wait boundedly for a replacement of the most recently attached
application. The server matches against its retained, sanitized application metadata; it exposes no
new durable identity or credential. Every replacement gets a new process identity, instance id,
transport endpoint, authentication token, attachment generation, snapshots, and node references.
Multiple candidates return typed ambiguity, and timeout returns the last observed candidates.

### FD16 — Diagnostic logs remain bounded and opt-in

General log aggregation remains out of scope. If a feedback-selected journal includes diagnostic
logs, binding failures, or exceptions, the caller explicitly selects categories and bounds. Secure
values, credentials, private paths, and unrestricted exception payloads remain redacted.

### FD17 — Resource experiments mean reversible temporary overrides

Existing property observation already reports old/new transitions, and `props` reports value origin
and priority. The feedback-gated resource candidate is narrower: typed temporary overrides at app or
theme scope, with the replaced value and origin recorded so the override can be removed exactly.

### FD18 — Scenario execution uses the public protocol

M28 adds a CLI runner that consumes authored M29 sequences and drives the packaged public protocol.
It cannot call framework internals or a privileged test-only path. Later recording, journal, or
artifact work may enrich the same runner, but does not create a separate execution engine.

## 5. Phase 0 — M23.5 cross-agent convergence

### 5.1 Verified shipped divergences

#### Collection mutation

WPF, WinUI, and MAUI reject `ValueKind.Collection` with `NotSettable`. Avalonia's
`ConvertForSet` guard omits `Collection`, so the bounded diagnostic projection falls through to text
conversion. Collections have no lossless mutation wire format and are read-only on every framework.

Locations:

- `src/XamlMcp.Avalonia/Values/ValueCodec.cs:53`
- `src/XamlMcp.Wpf/Values/WpfValueCodec.cs:65`
- `src/XamlMcp.WinUI/Values/WinUiValueCodec.cs:67`
- `src/XamlMcp.Maui/Values/MauiValueCodec.cs:73`

Failing-test candidate:
`Calling_ConvertForSet_With_Collection_Should_Return_NotSettable` in all four codec suites. The
Avalonia assertion fails before the fix.

#### Empty text assigned to a nullable target

Avalonia, WPF, and WinUI return `null` for empty text assigned to a nullable target. MAUI unwraps the
nullable type first, then rejects the empty text. The canonical behavior is `null`; empty text for a
non-nullable, non-string target remains `InvalidQuery`.

Locations:

- `src/XamlMcp.Avalonia/Values/ValueCodec.cs:78`
- `src/XamlMcp.Wpf/Values/WpfValueCodec.cs:85`
- `src/XamlMcp.WinUI/Values/WinUiValueCodec.cs:87`
- `src/XamlMcp.Maui/Values/MauiValueCodec.cs:93`

Failing-test candidate:
`Calling_ConvertForSet_With_Empty_Text_And_Nullable_Target_Should_Return_Null` in all four suites.
The MAUI assertion fails before the fix.

### 5.2 Why local tests missed them

Each codec suite tests a different subset. Avalonia covers nullable empty text but not collection
mutation. WPF and WinUI cover representative conversions and selected read-only kinds. MAUI covers
neither case. Four framework-local expected-value tables would preserve this failure mode; the new
matrix consumes one canonical expectation set and records only explicit framework exceptions.

The matrix covers every `ValueKind` against reference, nullable-value, non-nullable-value, string,
object, and deliberately unsupported targets. It labels every assertion with its framework, kind,
and target shape so a drift failure identifies the broken contract. `Uri` is the canonical reference
target on all four agents; an unsupported target returns `NotSettable`.

### 5.3 Shared value-mutation policy

The four current codecs total 1,046 lines. Move the common `ConvertForSet` policy into a shared
composition helper or template method that owns:

- always-read-only `Binding`, `Template`, `ControlRef`, `Collection`, and `Complex` kinds;
- `Unset` rejection at the codec boundary;
- null assignment and nullable unwrapping;
- empty/missing text validation;
- invariant bool, numeric, string, object, and enum conversion;
- stable `NotSettable` and `InvalidQuery` mapping.

Framework codecs retain Color, Brush, Thickness, Rect, Point, and other framework types. Additional
read-only kinds remain explicit—for example, MAUI currently treats Brush as read-only while desktop
agents accept a solid-brush text form.

### 5.4 Shared node registry with framework validation

`WinUiNodeRegistry` forks `NodeRegistry<TNode>` to add dispatcher affinity, XamlRoot identity, and
top-root identity. Extend or compose the shared registry with access-validation and entry-metadata
hooks, then move WinUI onto it without weakening those checks.

The shared registry is UI-thread-confined and unlocked. WinUI enforces its owning DispatcherQueue
inside the registry; Avalonia, WPF, and MAUI rely on their serialized endpoint dispatch and state
that contract on their registry types.

### 5.5 Bounded snapshot history

Stable object ids currently become unusable whenever a later tree/search snapshot clears the only
reverse map. Retain weak maps for the current and previous three snapshots. Resolve accepts a
reference from any retained snapshot. Evicted snapshots return `StaleSnapshot`; collected,
detached, re-rooted, or invalid nodes return `StaleNode`. WinUI metadata validation also applies to
historical entries.

This changes no wire shape and reduces short-lived stale-reference failures without replacing M24
locators.

Reusable item containers also retain a weak semantic item identity where the framework tree exposes
the container. Avalonia, WPF, and WinUI reject a retained ref after that container is rebound to a
different item; ordinary content changes do not invalidate a node. MAUI traverses logical
`IVisualTreeElement` nodes rather than native `CollectionView` platform containers, so native
recycling is not represented in `MauiNodeRegistry`.

### 5.6 Extraction boundaries

Post-M23 source still contains parallel framework code:

| Concern | Current total lines | M23.5 treatment |
|---|---:|---|
| Value codecs | 1,046 | Extract shared mutation policy |
| Tree services | 1,370 | Keep framework traversal; share no whole service |
| Inspector endpoints | 978 | Defer routing consolidation unless required by a feature |
| Observation services | 782 | Keep framework settling/capture behavior |
| Resource services | 676 | Keep framework lookup semantics |
| Property services | 672 | Share only policy proven identical by tests |
| Tree-fingerprint adapters | 409 | Keep adapters over the existing shared walker |
| Dispatchers | 256 | M23 already extracted the serialized gate |
| Command slots | 229 | Defer until a shared contract yields net simplification |
| Change-diff adapters | 118 | M23 already extracted `ChangeDigestBuilder`; remove adapters only if a shared journal record simplifies callers |

Line totals identify review boundaries, not deletion targets. Framework-specific APIs remain local.

### 5.7 M23.5 sequence and exit

1. Commit each divergence as a failing test, following the repository bug-fix pattern.
2. Fix both behaviors before moving code.
3. Add the canonical cross-agent value matrix.
4. Extract shared mutation policy under the green matrix.
5. Add failing registry retention, eviction, collection, and metadata tests.
6. Implement four-snapshot history and move WinUI onto the shared registry.
7. Remove residual adapters only where measured code and contract complexity decrease.

Exit requires both bug contracts on all agents, one canonical matrix, one common mutation policy,
WinUI's three validations on the shared registry, correct four-snapshot retention/eviction, both
Avalonia lines, every framework suite, solution and Release gates, and no MCP or pipe DTO change.

## 6. Phase 1 — reliable identity and observation

### M24 — Durable targeting, automation ids, and ambiguity

Ten existing tools adopt the target union:

| Tool | Existing reference shape |
|---|---|
| `props`, `set-prop`, `styles`, `ancestors`, `action`, `pseudo-class` | required `snapshotId` + `nodeId` |
| `tree`, `resources`, `screenshot`, `input` | optional `snapshotId` + `nodeId` |

`search` gains `automationId`, and node key properties expose it across Avalonia, WPF, WinUI, and
MAUI.

OPEN-1 is closed in favor of one structured `target` object. Seven flat locator parameters across
ten tools add 70 top-level parameters. The chosen object accepts either the exact pair or
locator keys. This keeps each top-level tool signature small and makes the union visible, but it does
not deduplicate schema across tools: MCP publishes a separate input schema per tool. Capture the
the pinned SDK emits the DTO as a nested object schema. Keep flat `snapshotId`/`nodeId` working,
deprecated, for one release.

OPEN-2 is closed as a v1-compatible additive change for FD1, FD7, FD8, and FD11. New DTO members
remain optional and existing wire shapes retain their meaning, so agents and servers can roll
forward together without a major-version fork.

M24 exits when every listed tool accepts both target forms on all four frameworks, ambiguous
locators return bounded candidates, automation-id search and exposure work live, and a real MCP
client completes a multi-step flow without an intervening discovery call.

### M25 — Deterministic waiting, hit-testing, and screenshot maps

`wait-for` implements FD3. `hit-test` accepts an optional root target plus `x` and `y` in the root's
logical coordinate space; omitting root is valid only when the app has one root. It returns the
deepest-first stack, node references, and logical-to-physical scale. Coordinates outside the root
return an empty stack; root omission in a multi-root app returns `ambiguous-target`. The change
digest proves the tool mutates nothing.

`screenshot` gains `includeNodeMap` and partial-capture metadata under FD7. The map round-trips to
working `props` and `action` calls without a separate tree walk.

M25 exits with deterministic satisfy/timeout tests against asynchronous UI on both Avalonia lines
and WPF, complete ordered hit stacks, same-capture node maps, typed partial-render results, and typed
capability errors for unsupported framework or coordinate cases.

## 7. Phase 2 — XAML diagnostic depth

### M26 — Binding, DataContext, and template diagnostics

M26 implements FD4 as one `bindings` tool unless OPEN-4 finds a real capability-gating reason to
split it. Task one classifies the Avalonia path against the reference/runtime split. WPF uses public
APIs; WinUI and MAUI return typed gaps where necessary.

Exit requires wrong paths, missing sources, and converter exceptions to produce distinct actionable
results through a real MCP client on Avalonia and WPF. Every framework either implements the
capability or reports the gap, and the feature matrix describes the outcome.

## 8. Phase 3 — workflows and trust

### M29 — Typed action sequences

M29 implements FD8 using M24 locators, M25 waiting semantics, and M7 change digests. A sequence and
the equivalent individual calls must produce equivalent cumulative evidence. Mid-sequence failure
preserves completed outcomes and stops by default; continue mode records every later outcome.
Unresolvable or ambiguous steps return the same typed errors as standalone calls.

### M30 — Secure-value discipline

M30 implements FD12. A password-bearing control is unreadable in a default screenshot on every
framework that supports capture and is reported as redacted. The explicit opt-out is tested.
`set-prop`, `input`, and `action` against secure nodes carry the mutation flag. Existing masked-read
assertions remain green. M25's node map can supply redaction geometry but does not gate this work.

## 9. Phase 4 — UI coverage and accessibility

### M31 — Foreign top-level windows as typed roots

M31 implements FD9 and closes OPEN-3. A same-process native dialog appears as a typed foreign root,
resolves through the target union, and returns typed capability errors for unsupported operations.
The opt-in foreign walk has no measurable cost on a bare tree call. Existing Driver trust and live
choreography tests remain green.

Retaining `window-list` leaves 24 tools. Retiring it leaves 23; release docs and conformance tests
consume M31's decision instead of hard-coding a count.

### M32 — Focus and tab-order inspection

M32 implements FD10. Reported traversal order must match observed Tab behavior on live Avalonia and
WPF forms, identify focus traps, remain stable across an unchanged re-query, and return typed gaps
for unsupported frameworks or scopes.

## 10. Phase 5 — contract closure

### M33 — Capability reasons and conformance expansion

M33 implements FD11 after M24–M32 stabilize. It preserves the boolean attach map, adds framework/app
reasons, and uses typed error metadata for control-specific gaps. The M23.5 harness expands across
the final 23- or 24-tool schema and verb surface.

Exit requires every unavailable path to carry the correct reason, a deliberately introduced schema
or verb divergence to fail the suite, and the feature matrix to be generated from or checked against
the same source as conformance.

## 11. Phase 6 — release foundation

### M28 — Release readiness and public scenario runner

After M33 closes the primary feature contract, add GitHub Actions for both Avalonia lines and the
WPF, WinUI, and MAUI legs; tag-driven publishing for the stable package set; `xamlmcp doctor` for
runtime, versions, reachability, protocol, Driver, and ADB diagnosis; `xamlmcp init` for MCP client
configuration; and `xamlmcp run` for authored M29 sequences.

The runner launches or connects according to explicit caller configuration, then exercises the
packaged public protocol. Its result contains per-step outcomes, the cumulative M7 digest,
screenshots requested by the scenario, typed failures, and a process exit status suitable for CI.
It does not depend on recording or a future journal.

Exit requires green pull-request and `master` CI, tag artifacts matching the final local release,
`doctor` diagnosing a deliberately broken host with actionable output, `init` configuring a real
client that attaches successfully, and `run` executing the same sequence successfully through both
the CLI and a real MCP client.

## 12. Phase 7 — session continuity

### M34 — Rebuild-aware attachment

M34 implements FD15 without adding an MCP tool. After the attached process exits, `attach` can wait
boundedly for a replacement of the most recently attached application, authenticate it with its new
per-launch token, and return its new capabilities and attachment generation. It never reuses the old
instance id, token, snapshots, node references, or future journal cursors.

Matching uses server-retained sanitized discovery metadata. Zero candidates continue waiting;
multiple candidates return typed ambiguity; timeout reports bounded last-observed candidates.
Readiness means the replacement has completed authentication and can satisfy a bounded probe—not
that a particular application screen exists, which remains `wait-for`'s job.

Exit requires a real build/restart loop for Avalonia and WPF: attach, capture an exact reference,
replace the process, reject the old reference and credentials, attach the intended replacement,
then resolve a durable locator and complete a sequence. WinUI and MAUI either pass the same contract
or report a documented lifecycle limitation through capabilities.

## 13. Phase 8 — usage-gated selection

### M27 — Feedback-selected diagnostic depth

M27 remains unscoped until the M28 release and M34 continuity path produce real usage. At that gate,
select a bounded diagnostic slice and decide whether evidence justifies any new workflow milestone.
Candidates are:

- resource resolution origin and override chains;
- active visual states and trigger state;
- logical/visual tree correlation;
- runtime node to source XAML file/line where debug metadata permits;
- before/after diffs for bindings and styles;
- schema-described, app-defined Debug-only diagnostics;
- XAML-specific performance evidence: measure/arrange counts per subtree, binding re-evaluation
  storms, and template re-instantiation churn;
- one coherent observable-reproduction phase: an FD13 journal plus optional FD14 semantic
  recording, with replay and CI execution remaining M29/M28 surfaces;
- FD17 reversible temporary resource overrides;
- a developer-facing highlight overlay, ranked after machine-readable M25 screenshot node maps and
  required to prove that it does not contaminate trees, digests, hit-tests, or verification images.

This list is not a commitment to implement every candidate. The selection records user evidence,
chooses the smallest useful slice, and adds separate milestone rows for any scope outside M27. This
is not a general sampling profiler, log platform, video recorder, or browser-automation program.

## 14. Existing tools that otherwise stay stable

- `props` already returns owner-typed identity, value, priority, read-only state, automation
  patterns, and command slots. `bindings` is its diagnostic companion, not an overlap.
- `action` retains nine verbs plus `command`.
- `list-apps`, `assets`, and `open-asset` do not change. `attach` changes only through M33 and M34.
- `resources` and `styles` change only by accepting the FD1 target union unless post-M34 feedback
  selects FD17 under a new milestone.
- `dialog-wait`, `dialog-act`, and `window-act` stay stable unless OPEN-3 changes `window-act`'s
  accepted identity.

## 15. Explicit exclusions

The committed program does not add network inspection, general logs, storage, preferences, sensors,
geolocation, BLE, arbitrary files, platform jobs, WebView/DOM inspection, browser inspection, video
recording, gestures, or a general profiler. FD16 permits only feedback-selected, bounded diagnostic
events—not a general log service. FD14 permits semantic interaction recording—not video.

It also does not add a large one-tool-per-operation catalog, replace the authenticated transport
with a local HTTP broker, or claim Apple MAUI support without hardware and automated verification.
These features widen security, platform, or maintenance scope without improving the core XAML
inspection contract. M27's XAML-specific performance evidence is the only profiler-adjacent work.

Chrome DevTools domain emulation remains outside this program because DOM/CSS projection loses XAML
semantics and would create a second protocol contract. A future exporter may serialize an M29
sequence into a Playwright- or Appium-shaped script without adding CDP domains or changing the
authenticated transport; semantic gaps must remain explicit in that output.

## 16. Open decisions

| # | Question | Recommendation | Owner |
|---|---|---|---|
| OPEN-1 | Structured `target` object or flat locator parameters | Object; verify emitted SDK schema and client behavior | M24, before code |
| OPEN-2 | v1-compatible addition or v2 bump for FD1, FD7, FD8, and FD11 | Decide once for all four | M24, before code |
| OPEN-3 | Retire `window-list` or keep it as the physical-geometry path | Either; define one relationship between discovery and actuation | M31 |
| OPEN-4 | Keep binding/DataContext/template diagnostics in one tool | One tool unless capability gates require a split | M26 |

## 17. Risks and mitigations

- **Avalonia binding diagnostics require Tier S.** Classify first; preserve a documented capability
  gap rather than depending on an unavailable runtime member.
- **Locator walks cost too much on large trees.** Resolve against a retained snapshot where valid;
  walk only when necessary; benchmark worst-case trees.
- **Protocol decisions fragment.** Close OPEN-2 once for all related contracts before M24 code.
- **Foreign roots regress bare-tree latency.** Keep the UI-Automation walk opt-in or safely cached and
  measure the disabled path.
- **Cross-agent extraction erases real framework behavior.** Share policy only after one canonical
  test proves it; retain rendering, property-system, traversal, and dispatch adapters.
- **Snapshot retention revives invalid nodes.** Store weak references, retain only four maps, and run
  framework metadata/root validation on every resolve.
- **Sequence waiting blocks UI progress.** Yield between probes while holding serialized operation
  ownership; test asynchronous dialog creation and cancellation.
- **Replacement matching attaches to the wrong process.** Retain only sanitized metadata from the
  most recent attachment, fail on ambiguity, authenticate the new instance independently, and never
  carry credentials or snapshot identities across attachment generations.
- **A future journal competes with M7.** Keep M7 mutation-scoped and attributable; make journal
  cursors attachment-scoped, asynchronous, bounded, and structurally compatible with M7 changes.
- **Recording is mistaken for cheap input capture.** Treat semantic inference, locator synthesis,
  assertions, and four-framework interception as separate proof obligations; add the milestone only
  after usage demonstrates the workflow.
- **Highlighting contaminates its own evidence.** Keep it feedback-gated and require exclusion from
  trees, fingerprints, hit-tests, and screenshots before it can ship.
