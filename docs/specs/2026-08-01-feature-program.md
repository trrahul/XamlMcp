# Reliable XAML agent feature program

**Date:** 2026-08-02
**Baseline:** `1.0.0-preview.2`
**Status:** approved feature program; amended 2026-08-03 after post-M34 triage
**Roadmap:** [milestones and task governance](../roadmap.md)
**Governs:** M23.5, M24–M28, M34, M36–M39

## 1. Purpose

This program makes XamlMcp easier to target and deeper to diagnose while an AI agent helps develop
Avalonia, WPF, WinUI 3, and MAUI applications. It is not a test-automation program.

The program has ten committed outcomes:

1. A client can name and act on elements without refreshing snapshot references before every call.
2. Multi-step development assistance can wait, inspect coordinates, and return evidence in bounded
   calls.
3. XAML-specific diagnostics explain bindings, templates, value origins, and later layout/binding
   churn.
4. Framework capability gaps and partial captures are explicit rather than silent.
5. One cross-agent conformance harness prevents framework-local implementations from drifting.
6. A client can follow the same application across a rebuild without reusing process identity,
   credentials, snapshots, or node references from the previous launch.
7. Screenshots can ground visible controls directly, and tool results teach agents the cheapest
   reliable path through locators, semantic trees, digests, waits, and recovery actions.
8. WinUI and MAUI close the wait, capture-map, and mutation-evidence gaps that force agents back to
   sleeps or screenshots alone.
9. An agent can retrieve bounded binding-failure and exception evidence correlated to its actions.
10. Local measurements defend the latency, allocation, and payload cost of interactive inspection
    and mutation paths.

The primary product contract remains precise and capability-aware: one authenticated, local,
Debug-gated interface across four XAML frameworks, with exact feature and platform limits. Framework
breadth is useful only when shared behavior is enforced and differences are reported honestly.

## 2. Baseline and committed surface

`1.0.0-preview.2` ships 20 MCP tools:

| Group | Tools |
|---|---|
| [AppTools](../../src/XamlMcp.Server/Tools/AppTools.cs) | `list-apps`, `attach`, `detach` |
| [InspectionTools](../../src/XamlMcp.Server/Tools/InspectionTools.cs) | `tree`, `search`, `ancestors`, `props`, `styles`, `resources`, `assets`, `screenshot`, `open-asset` |
| [InteractionTools](../../src/XamlMcp.Server/Tools/InteractionTools.cs) | `set-prop`, `pseudo-class`, `input`, `action` |
| [DriverTools](../../src/XamlMcp.Server/Tools/DriverTools.cs) | `dialog-wait`, `dialog-act`, `window-list`, `window-act` |

The completed feature program added `wait-for`, `hit-test`, `bindings`, and M27's attachment-scoped
`failures` tool, producing the current 24-tool surface. Tool count is a recurring schema cost for
AI clients; the remaining committed milestones add no tools.

## 3. Phases and milestones

| Phase | Milestones | Outcome |
|---|---|---|
| 0 — Converge the foundation | M23.5 | Fix shipped cross-agent drift; share mutation and registry policy; establish conformance |
| 1 — Reliable identity and observation | M24, M25 | Durable targets, ambiguity errors, waiting, hit-testing, screenshot node maps |
| 2 — XAML diagnostic depth | M26 | Binding, DataContext, and template diagnostics |
| 3 — Release foundation | M28 | Local release proof, publishing, onboarding CLI, and public-protocol scenario execution |
| 4 — Session continuity | M34 | Wait for and authenticate a replacement application after rebuild |
| 5 — XAML failure evidence | M27 | Correlate bounded binding failures and exceptions to agent actions on Avalonia and WPF |
| 6 — Efficient agent operation | M37 | Teach the efficient inspection, diagnosis, and recovery grammar |
| 7 — Visual grounding | M36 | Connect screenshot regions directly to durable XAML targets |
| 8 — Framework parity | M38 | Carry proven development-assistance contracts to WinUI and MAUI |
| 9 — Measured performance | M39 | Shorten interactive operations and defend local workload budgets |

M23.5 blocks M24–M26, and M25 depends on M24. M28 releases the completed M24–M26 surface and
supplies local proof infrastructure. M34 adds continuity across rebuilds. Post-M34 triage selects
the next sequence: M27 establishes the narrow XAML failure journal on Avalonia and WPF; M37 teaches
agents to use it and the existing contracts efficiently; M36 improves visual grounding; M38 carries
the proven contracts to WinUI and MAUI; and M39 measures and shortens interactive development
workloads. M35 is retired because extending scripted assertions and artifact capture would move the
product toward test automation.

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

Local release proof, `check`, `init`, and a public-protocol scenario runner follow M26's stable committed contract
and land before feedback-selected depth. They make installation, failure diagnosis, reproducible
use, and feedback possible. Automated publishing still waits until the package identities and
release set are stable. Local verification remains mandatory throughout feature implementation;
M28 exposes reproducible public-protocol proof without waiting on M27.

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

FD8–FD12 are retired with M29–M33. Their numbers remain reserved so historical plans and review
records keep their meaning. Existing M11 Driver tools continue to own native dialogs and windows;
existing masked-read behavior remains; and M23.5 conformance remains part of every milestone's
definition of done. None justifies a separate future milestone or MCP tool without usage evidence.

### FD13 — The M27 journal is M7's asynchronous sibling

M7 remains the authoritative observation for one mutating call: fingerprint before, settle, diff,
and attribute the bounded result to that call. M27 covers asynchronous failures between cursor
positions and reuses M7's normalized structural change shapes where they fit; it does not introduce
a competing diff model.

A cursor is independent of snapshot lifetime and scoped to one authenticated attachment generation.
Detach, process exit, or rebuild invalidates it. A cursor never resumes against a replacement
process, and journal entries never carry snapshot-scoped node references.

### FD14 — Scenarios remain authored

`xamlmcp run` consumes authored lists of existing public tool names and arguments, using M24
locators, M25 waits, and existing typed failures. XamlMcp does not passively record interactions or
export automation scripts; those workflows belong to test-automation products.

### FD15 — Application continuity does not preserve process identity

M34 extends `attach` so a client can wait boundedly for a replacement of the most recently attached
application, including when the old process is still shutting down. The server matches only stable
fields from retained, sanitized application metadata and excludes every instance observed with the
original attachment; it exposes no new durable identity or credential. Every replacement gets a new
process identity, instance id, transport endpoint, authentication token, internal attachment
generation, snapshot namespace, and node references. Multiple candidates return typed ambiguity,
and timeout returns the last observed candidates.

### FD16 — Diagnostic evidence remains bounded and opt-in

General log aggregation remains out of scope. M27 selects binding failures and framework-exposed
exceptions only. The caller opts into retrieval by invoking `failures`, may select exact
categories, and always receives a bounded page. Capture starts only before the first mutation or
`failures` query. Secure values, credentials, private paths, and unrestricted exception payloads
remain redacted.

### FD17 — Resource experiments mean reversible temporary overrides

Existing property observation already reports old/new transitions, and `props` reports value origin
and priority. The feedback-gated resource candidate is narrower: typed temporary overrides at app or
theme scope, with the replaced value and origin recorded so the override can be removed exactly.

### FD18 — Scenario execution uses the public protocol

M28 adds a CLI runner that consumes scenarios expressed as existing public tool names and arguments.
It drives those calls through the packaged public protocol and cannot call framework internals or a
privileged test-only path. Later failure evidence or artifact work may enrich the same runner, but
does not create a separate execution engine.

### FD19 — Scripted verified-edit expansion is retired

M35 does not proceed. M28's `xamlmcp run` remains local proof and reproduction infrastructure, but
the product does not add rebuild-spanning assertion workflows, passive recording, replay, or test
artifact export. Interactive MCP clients use M34 replacement attach and M24 locators directly.

### FD20 — Screenshot marks are a projection of one capture

M36 builds set-of-marks annotations from M25's same-capture map. One bounded response contains the
annotated image, badge-to-target mapping, and omission count. Marks prioritize interactive, named,
focused, and state-bearing nodes. They do not create another selector language.

### FD21 — Efficient agent behavior is part of the product contract

M37 gives session failures structured recovery actions, offers bounded ready-made locators from
tree/search, and lets `init` emit opt-in agent guidance. Documentation recommends the semantic tree
profile and teaches M27 failure evidence while preserving the wire default. Local interactive
workloads measure discovery calls and payload bytes so guidance must prove its value.

### FD22 — Framework parity precedes broader diagnostics

M38 carries the proven development-assistance contracts to WinUI and MAUI: deterministic waits,
same-capture maps, full mutation evidence, grounded screenshots, and M27 failure evidence where
public APIs permit it. Shared conformance cases keep contracts equal; unsupported platform behavior
remains typed and explicit.

### FD23 — M27 selects action-correlated XAML failures

M27 adds one `failures` tool for bounded binding failures and framework-exposed dispatcher or
unhandled exceptions. Mutation results carry a correlation cursor. Cursors belong to one
attachment generation, contain no snapshot-scoped references, and expire on detach or replacement.
Avalonia and WPF establish the first contract; M38 carries it to WinUI and MAUI where their public
framework APIs permit equivalent evidence. Logs, network traffic, and profiling remain outside M27.

### FD24 — Performance gates stay local and development-workload based

M39 extends the existing fingerprint and serialization benchmarks to tree, search, locator
resolution, properties, bindings, mutation observation, screenshot maps, and replacement attachment
with reviewed local budgets. Avalonia search first gains the 10,000-node/cycle guard already used by
the other agents. Mutation delay gains bounded early exit after consecutive stable observations.
Hosted performance budgeting remains out of scope. BenchmarkDotNet cases follow CDP's useful discipline:
memory diagnostics, explicit baselines, and optimized/unoptimized controls where meaningful.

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

OPEN-2 is closed with one protocol-v2 contract for FD1's structured target and FD7's coordinate and
node-map additions. Existing exact-reference semantics remain available inside that contract.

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

## 8. Phase 3 — release foundation

### M28 — Release readiness and public-protocol proof runner

After M26 closes the committed feature contract, add a local release matrix for both Avalonia lines
and the WPF, WinUI, and MAUI legs; tag-driven local publishing for the stable package set; `xamlmcp check` for
runtime, versions, reachability, protocol, Driver, and ADB diagnosis; `xamlmcp init` for MCP client
configuration; and `xamlmcp run` for authored public-tool scenarios.

The runner launches or connects according to explicit caller configuration, then exercises the
packaged public protocol. Its result contains per-step outcomes, the cumulative M7 digest,
screenshots requested by the scenario, typed failures, and a deterministic process exit status.
It does not depend on M27 failure evidence.

Exit requires a green local matrix, package artifacts matching the accepted local release proof,
`check` diagnosing a deliberately broken host with actionable output, `init` configuring a real
client that attaches successfully, and `run` executing the same scenario successfully through both
the CLI and a real MCP client.

## 9. Phase 4 — session continuity

### M34 — Rebuild-aware attachment

M34 implements FD15 without adding an MCP tool. `attach` can wait pre-emptively and boundedly for a
replacement of the most recently attached application, authenticate it with its new per-launch
token, and return its new capabilities. It never reuses the old instance id, token, snapshot
namespace, node references, or journal cursors.

Matching uses server-retained sanitized discovery metadata. Zero candidates continue waiting;
multiple candidates return typed ambiguity; timeout reports bounded last-observed candidates.
Readiness means the replacement has completed authentication and can satisfy a bounded probe—not
that a particular application screen exists, which remains `wait-for`'s job.

Exit requires a real build/restart loop for Avalonia and WPF: attach, capture an exact reference,
start the replacement wait before terminating the old process, replace the process, reject the old
reference and credentials, attach the intended replacement, then resolve a durable locator and
complete a multi-call scenario. WinUI and MAUI either pass the same server-side contract or report
their lifecycle limitation through documentation, `check`, and typed replacement results.

## 10. Phases 5–9 — grounded development assistance and measured evidence

Post-M34 triage retires M35 and commits M27, M37, M36, M38, and M39. The roadmap owns
milestone exit criteria; FD19–FD24 own their contracts.

Execution order is:

1. M27 establishes action-correlated binding-failure and exception evidence on Avalonia and WPF.
2. M37 teaches and measures the efficient inspection, diagnosis, and recovery grammar.
3. M36 grounds screenshots with bounded badge-to-target mappings.
4. M38 carries the proven contracts to WinUI and MAUI.
5. M39 shortens interactive paths and enforces local workload budgets.

Reduced-capability UIA attachment remains an exploration until the instrumented loop proves its
advantage and the security boundary is designed. Resource overrides, network evidence, Apple
platforms, and WebView inspection remain demand-gated.

## 11. Existing tools that otherwise stay stable

- `props` already returns owner-typed identity, value, priority, read-only state, automation
  patterns, and command slots. `bindings` is its diagnostic companion, not an overlap.
- `action` retains nine verbs plus `command`.
- `list-apps`, `assets`, `open-asset`, and Driver tools stay stable. `attach` changes only through
  M34.
- `resources` and `styles` change only by accepting the FD1 target union unless a later milestone
  selects FD17.
- `dialog-wait`, `dialog-act`, `window-list`, and `window-act` stay stable.

## 12. Explicit exclusions

The committed program does not add scripted test workflows, network inspection, general logs,
storage, preferences, sensors,
geolocation, BLE, arbitrary files, platform jobs, WebView/DOM inspection, browser inspection,
passive interaction recording, test-script export, video recording, gestures, or a general profiler.
FD16 permits only bounded binding-failure and exception evidence—not a general log service.

It also does not add a large one-tool-per-operation catalog, replace the authenticated transport
with a local HTTP broker, or claim Apple MAUI support without hardware and automated verification.
These features widen security, platform, or maintenance scope without improving the core XAML
inspection contract. M39's workload timing and UI-thread occupancy are measurements, not a general
profiler.

Chrome DevTools domain emulation remains outside this program because DOM/CSS projection loses XAML
semantics and would create a second protocol contract. Playwright/Appium export also remains outside
the program because XamlMcp is a development and diagnostic tool, not a test-authoring product.

## 13. Decision register

| # | Decision | Status | Owner |
|---|---|---|---|
| OPEN-1 | Use one structured `target` union rather than flat locator parameters | closed — structured union shipped | M24 |
| OPEN-2 | Take one protocol-v2 bump for the structured target and coordinate contracts | closed — protocol v2 shipped | M24 |
| OPEN-4 | Keep binding/DataContext/template diagnostics in one tool | closed — combined `bindings` tool shipped | M26 |

## 14. Risks and mitigations

- **Avalonia binding diagnostics require Tier S.** Classify first; preserve a documented capability
  gap rather than depending on an unavailable runtime member.
- **Locator walks cost too much on large trees.** Resolve against a retained snapshot where valid;
  walk only when necessary; benchmark worst-case trees.
- **Protocol decisions fragment.** Preserve M24's one protocol-v2 contract across every framework.
- **Cross-agent extraction erases real framework behavior.** Share policy only after one canonical
  test proves it; retain rendering, property-system, traversal, and dispatch adapters.
- **Snapshot retention revives invalid nodes.** Store weak references, retain only four maps, and run
  framework metadata/root validation on every resolve.
- **Replacement matching attaches to the wrong process.** Retain only sanitized metadata from the
  most recent attachment, fail on ambiguity, authenticate the new instance independently, and never
  carry credentials or snapshot identities across attachment generations.
- **The M27 journal competes with M7.** Keep M7 mutation-scoped and attributable; make journal
  cursors attachment-scoped, asynchronous, bounded, and structurally compatible with M7 changes.
- **New features erode the defensive control plane.** Every milestone preserves authentication,
  attachment-generation isolation, typed stale references, bounded traversal and payloads, and the
  rule that indeterminate mutations are never retried silently.
- **Screenshot and locator conveniences hide expensive walks.** Cap marks and returned targets,
  measure the affected path before and after, and preserve explicit omission/truncation metadata.
