# Roadmap & task governance

**Source of truth for progress.** This file records what we build, in what order, how work is
tracked, and when a milestone is done. Update the status table in the same commit that completes
the work it describes.

## Status

| # | Milestone | Execution | Status |
|---|---|---|---|
| M1 | Scaffold, Protocol, JSON-RPC framing | mixed | done (2026-07-16) |
| M2 | Compat shim + capability flags | inline | done (2026-07-16) |
| M3 | Pipe host, auth, discovery, dispatch; tree/search/ancestors | mixed | done (2026-07-16) |
| M4 | Properties, styles, resources | subagent | done (2026-07-16) |
| M5 | Screenshot, pseudo-classes | subagent | done (2026-07-17) |
| M5.5 | Rename to XamlMcp, protocol neutrality, versioning | inline | done (2026-07-18) |
| M6 | Input, actions, assets | mixed | done (2026-07-18) |
| M7 | Interaction effect observation | inline | done (2026-07-18) |
| M8 | MCP server | subagent | done (2026-07-18) |
| M9 | SampleApp, end-to-end, packaging, docs | mixed | done (2026-07-18) — end-to-end behavior is covered by the local both-line matrix |
| M10 | WPF contract validation + architecture design | inline | done (2026-07-19) |
| M11 | XamlMcp.Driver: native dialogs & window management | mixed | done (2026-07-19) — pulled ahead of M10; verified live against DedupAI (folder picker → scan) and via opt-in desktop choreography tests; spike Win10/locale cells remain open validation items |
| M12 | Control-interaction matrix over SampleApp | mixed | done (2026-07-19) — every applicable (control × pattern) cell passes or is a documented typed gap; two silent no-op product bugs found and fixed (stale-scene pointer hit-testing, dead ItemsControl scroll provider); tree-depth untyped error resolved in M13 |
| M13 | WPF agent implementation + desktop protocol stabilization | inline | done (2026-07-19) |
| M14 | WinUI agent investigation + design | inline | done (2026-07-19) |
| M15 | MAUI logical agent + Windows backend | inline | done (2026-07-19) |
| M16 | WPF control-interaction matrix | inline | done (2026-07-19) — 27 live MCP control cells plus provider/state, Driver, solution, and both-Avalonia-line gates pass |
| M17 | WinUI agent implementation | inline | done (2026-07-19) |
| M18 | Packaging, release & distribution | mixed | gates — lean local 1.0.0-preview.1 runner ready; final full run pending |
| M19 | MAUI multiplatform backbone + Windows/Android completion | inline | done (2026-07-20) |
| M20 | MAUI iOS attach and logical backend | — | not started |
| M21 | MAUI Mac Catalyst attach and logical backend | — | not started |
| M22 | WinUI guarded raw input backend | inline | done (2026-07-20) |
| M23 | SOLID/DRY/YAGNI consolidation | mixed | done (2026-08-01) |
| M23.5 | Cross-agent behavioral convergence and shared hosting ([feature program](specs/2026-08-01-feature-program.md#5-phase-0--m235-cross-agent-convergence)) | mixed | done (2026-08-01) |
| M24 | Durable targeting: locators, automation IDs, typed ambiguity | inline | done (2026-08-01) |
| M25 | Deterministic `wait-for`, ordered hit-test, screenshot node map | mixed | done (2026-08-02) |
| M26 | Binding, data-context, and template diagnostics | inline | done (2026-08-02) |
| M28 | Release readiness: local release proof, publishing, onboarding and scenario CLI | mixed | done (2026-08-02) — 8-package/7-consumer proof accepted; API 24/API 35 Android gates, check/init/run, source mapping, semantic tree, benchmarks, local publish dry run, and NuGet availability verified |
| M34 | Rebuild-aware attachment and session continuity | inline | done (2026-08-03) — bounded replacement attach, stable matching, typed remediation, snapshot isolation, race coverage, and real Avalonia/WPF restart gates verified |
| M27 | Action-correlated XAML failure evidence (Avalonia/WPF first) | inline | done (2026-08-03) — corrected paging, privacy, lazy capture, retention, capability pins, and replacement-cursor gates; aggregate suites green (784 Avalonia/shared, 154 WinUI, 174 WPF) |
| M37 | Agent operating contract | mixed | not started |
| M36 | Grounded set-of-marks screenshots | mixed | not started |
| M38 | WinUI/MAUI development-assistance parity | mixed | not started |
| M39 | Adaptive settle and measured local budgets | inline | not started |

Status values: `not started` → `plan written` → `in progress` → `gates` → `done (YYYY-MM-DD)`.

## Governance

### Tracking

- One implementation plan per milestone in `docs/plans/M<N>-<slug>.md`, written with the
  writing-plans skill immediately before that milestone starts (never earlier — each plan folds
  in what previous milestones actually built).
- Plans contain checkbox tasks; the checkboxes in the plan file are the task-level tracking.
  This roadmap tracks only milestone-level status. No external tracker until the repo has a
  GitHub remote; if/when it does, milestones map to GitHub milestones and open plan tasks to
  issues, with this file remaining authoritative until the migration commit says otherwise.
- The [framework feature matrix](framework-feature-matrix.md) tracks shipped, capability-gated,
  planned, and investigated tool support. Milestone closeout updates it with the roadmap and user
  documentation; paper mappings never count as shipped support.

### Execution model (per the Status table)

- **subagent** — dispatched fresh per task with review between tasks
  (subagent-driven-development). For well-specified, mechanical work.
- **inline** — implemented directly in-session (executing-plans). For work with real unknowns.
- **mixed** — the milestone plan marks each task `[subagent]` or `[inline]`; the novel parts of
  M1 (framing hardening), M3 (dispatch/abort semantics), M6 (input mechanisms A/B) default to
  inline, their scaffolding/DTO/test-fixture tasks to subagents.

### Branching & commits

- **Direct to master.** No milestone branches. The compensating rules:
  - Every commit compiles and its tests pass, with one exception: the bug-fix pattern
    (failing-test commit immediately followed by the fix commit — never leave HEAD red at the
    end of a session).
  - Tasks are committed as they complete (TDD cadence from
    [coding-guidelines](coding-guidelines.md)), so a bad direction is cheap to revert.
  - Anything experimental that would break master for more than one task runs in a scratch
    branch or worktree and lands squashed.

### Definition of done (per milestone)

A milestone moves to `done` only when all of the following hold, in order:

1. All plan tasks checked; tests green on **both** Avalonia lines (11.3.x and 12.x) from M2 on.
2. **verify gate:** the change is exercised end-to-end for real — from M3 on that means driving
   the live loop (SampleApp or headless host + agent + pipe), not just unit tests.
3. **Review gates:** `/code-review` and `/codex-review` run on the milestone's cumulative diff
   (`git diff <last-milestone-tag>..HEAD`); findings triaged — fixed, or explicitly rejected
   with a reason in the plan file.
4. Milestone tagged `m<N>` on the closing commit; status table updated in that same commit.

### Change control

- Design changes discovered mid-milestone are amended in the design doc **first** (same rules as
  the review-findings cycle: verified facts, then amendment), then the plan, then the code.
- Scope additions get a new milestone row, not a silent widening of an existing one.
- The findings doc pattern continues: verified API facts land in
  `docs/specs/` with file references into `_reference/`.

## Milestones

Dependencies are explicit rather than strictly numeric. Each milestone or plan names its
prerequisites; independent work may be pulled ahead. M12 is independent of M10, while the
future-framework investigations follow M10 → M13 → M14 → M15. M16 depends on M13. M17 depends
on completed M13 and M14, and is independent of M15/M16. M19–M21 depend on M15 and the relevant
platform transport/security proof; they may follow M18 packaging work. M23.5 follows M23 and blocks
M24–M26 so those milestones build on one mutation policy, registry lifecycle, and conformance
harness. M25 depends on M24; M26 is independent technically but releases with M24 and M25. M28
follows M26 and supplies local release proof, onboarding, and the public scenario runner. M34
follows M28 and extends `attach` without adding a tool.

Post-M34 triage commits the next product sequence. M27 first adds bounded, action-correlated
binding-failure and exception evidence on Avalonia and WPF. M37 teaches agents to use that evidence
and the existing inspection contracts efficiently. M36 then improves visual grounding, M38 carries
the proven contracts to WinUI and MAUI, and M39 measures and shortens interactive operations. M35 is retired: extending
`run` into rebuild-spanning assertions and artifact capture would serve test automation rather than
development assistance.
Reduced-capability UIA attachment, resource overrides, network evidence, and additional platforms
remain demand-gated explorations.

The committed sequence is M23.5, M24–M26, M28, M34, M27, M37, M36, M38, and M39; numbering is not
execution order. M29–M33 were removed before implementation because they added limited reach
relative to their tool, platform, and conformance cost. The
[feature program](specs/2026-08-01-feature-program.md#3-phases-and-milestones) is authoritative for
phase order.

### M1 — Scaffold, Protocol, JSON-RPC framing
Solution + `Directory.Build.props` (guidelines settings), `Protocol` project with the full DTO
set (tree nodes, `ValueDto` §7.1, typed errors, `{snapshotId, nodeId}` refs), and the STJ
`Content-Length` framing layer with §4 limits (8 KB pre-auth, 1 MB post-auth, per-tool response
caps).
**Exit:** loopback round-trip tests + the §11 malformed-frame suite green; `dotnet pack` produces
the three package skeletons.

### M2 — Compat shim + capability flags
The Tier-S reflection-delegate layer (§5.3): input root per version fork, raw-event constructors,
`GetValueStoreDiagnostic` types. Every member resolves to a delegate or a cleared capability flag.
**Exit:** shim-resolution tests green against Avalonia 11.3.x **and** 12.x package references;
`GetCapabilities` reports accurate flags on both.

### M3 — Pipe host, auth, discovery, dispatch; tree/search/ancestors
Named-pipe server, mandatory token handshake, discovery file lifecycle (pid-reuse guard, Unix
permissions), serialized UI dispatch with timeout/abort/`outcome-indeterminate` (§4), the
**popup registry** (§8.5 — needed here because open popups are `tree` roots), and the first three
read-only tools with the §6 identity model, §8.1 search subset, and `maxNodes`/`maxResults`
pagination.
M3 also introduces **`tests/TestHost`** — a minimal Avalonia exe (a window with a few named
controls and a flyout) used from here on for live, out-of-process verification. It is a permanent
test fixture, not a draft of SampleApp: M9's SampleApp is the separate, public-facing sample, and
TestHost stays in `tests/` after M9.
**Exit:** headless suite covers snapshot/staleness semantics (`stale-snapshot`, `stale-node`),
search paging, and popup roots appearing in `tree` while a flyout is open; a real client can
attach to TestHost and walk the tree.

### M4 — Properties, styles, resources
`GetProps`/`SetProp` with owner-typed identity, source/priority, `ValueDto` codecs, `unset`;
`GetStyles` via shim with the degradation path; `GetResources`.
**Exit:** headless tests for read/write/clear round-trips per value kind; styles degradation
asserted with the shim force-disabled.

### M5 — Screenshot, pseudo-classes
`RenderTargetBitmap` path with DPI/background options and size caps; `pseudo-class` tool.
**Exit:** headless render assertions (non-empty PNG, expected dimensions); pseudo-class toggles
visible in `props` output.

### M5.5 — Rename to XamlMcp + protocol neutrality
Completed in three green commits: design amendment, pure mechanical rename with unchanged test
counts, then neutrality/versioning implementation. Close: pack `0.1.0-preview.1` of Protocol +
Avalonia, publish to claim the NuGet IDs, request `XamlMcp.*` prefix reservation.
**Exit:** both-line suites green; repo-wide search shows old identifiers only in historical
docs; version-mismatch/skip tests green; packages packed.

### M6 — Input, actions, assets
Mechanism A (routed-event injection incl. hit-testing), mechanism C (`action` with automation
patterns + `command`), mechanism B behind capability flags, `assets`/`open-asset`.
**Exit:** headless click/type/toggle tests through the public RPC surface; command slots are
discovered per node, honor `CanExecute`, and reject ambiguous selection; mechanism attribution
present in results.

### M7 — Interaction effect observation
The §8.5 fingerprint/diff engine, non-blocking settle window, and change digest on all mutating
tools, with the scoped snapshot option. Transient top-level tracking consumes the **M3 popup
registry** — M7 adds event journaling over the registry's existing subscriptions during the
settle window (open/close entries timestamped into the digest); it creates no subscriptions of
its own, so lifecycle ownership stays in one place.
**Exit:** the §11 digest scenarios green (collapse-a-panel; transient flyout within settle
window; digest size caps under a churning list).

### M8 — MCP server
`ModelContextProtocol` SDK host on net10.0, `list-apps`/`attach`, every tool mapped 1:1 onto
agent RPCs, tool descriptions carrying the §8.4/§8.5 caveats.
**Exit:** contract tests against a fake agent, including that `screenshot`/`open-asset` return
`ImageContentBlock` (the SDK's fallback would base64-text-serialize raw bytes); a real MCP client
(Claude Code) lists and calls every tool against a live instrumented app and renders a screenshot
as an image.

### M9 — SampleApp, end-to-end, packaging, docs
SampleApp wired with `.AttachXamlMcp()`, the full inspect → set-prop → screenshot → input →
digest loopback e2e test, README (install, dev-gating semantics, security model), NuGet packaging
with correct metadata.
**Exit:** e2e green in CI; packages install into a fresh Avalonia template app and work by
following only the README.

### M10 — WPF contract validation and architecture design
Documentation-only validation of the complete post-M9 contract against WPF, including assets and
interaction-effect observation that the M5.5 paper spike predates. Produces a complete contract
ledger, a definite protocol-version recommendation, the narrow `XamlMcp.Agent.Hosting` boundary,
and the approved M13 design. A shallow WinUI/MAUI sanity check catches obvious framework leaks;
M14 and M15 own the full investigations.
**Exit:** every contract member has a concrete WPF path, degradation rule, or unsupported
classification; the future-framework sanity check finds no obvious contradiction; the M13–M15
documents have bounded scope, evidence rules, deliverables, and exit gates. No production code
changes in this milestone.

### M11 — XamlMcp.Driver: native dialogs and window management
Opt-in Windows Driver using Win32 and UI Automation for app-owned native dialogs and top-level
windows: `dialog-wait`, `dialog-act`, `window-list`, and `window-act`. It remains outside the
in-process framework agent and scopes every operation to the attached process.
**Exit:** live DedupAI folder-picker-to-scan choreography and opt-in desktop tests pass; README and
tool descriptions document trust, path, ownership, and destructive-action boundaries. Completed
2026-07-19; Win10 and locale validation cells remain open follow-up evidence.

### M12 — Control-interaction matrix over SampleApp
M11's gates verified every *tool* end-to-end but only against a handful of control types;
interaction semantics across the Avalonia control library are unproven — a control whose
automation peer maps patterns differently surfaces as a runtime typed error or a silent no-op,
never a test failure. M12 extends **SampleApp** (keeping it a presentable public sample —
controls organized per page) with the missing control families and drives a
(control × interaction) matrix through the real MCP stack on **both** Avalonia lines:

- **Selection** — ListBox/ComboBox/TabControl items via `action` select/addToSelection/
  removeFromSelection, including a multi-select model.
- **Expand/collapse** — TreeView (nested), Expander, ComboBox dropdown open/close.
- **Range** — Slider and NumericUpDown via `rangeValue`; ProgressBar read-only via `props`.
- **Scroll** — ScrollViewer and a virtualized ItemsControl via `action` scroll; node identity
  across realization/virtualization.
- **Popup-hosted** — Menu/MenuItem, ContextMenu, DatePicker/TimePicker flyouts,
  AutoCompleteBox suggestions: targets living in separate popup TopLevels (the historically
  fragile path — popup registry + digest interplay).
- **Text editing** — multi-line TextBox, watermark, password (masked read discipline),
  `input type` vs `set-prop` Text equivalence.
- **Toggle family** — ToggleSwitch, RadioButton groups, three-state CheckBox via
  `action` toggle and pseudo-class assertions.
- **DataGrid** (decide at plan time — separate `Avalonia.Controls.DataGrid` package; include
  only if it doesn't bloat SampleApp's dependency story).

Out of scope: drag-drop (unsupported by the agent — remains a documented non-goal),
third-party control libraries (FluentAvalonia et al.), native dialogs (M11).
**Exit:** every applicable (control × pattern) cell either passes or is a *documented*
capability gap asserted as a typed error — no silent no-ops; suites green on both Avalonia
lines; SampleApp still reads as a sample, not a test rig.
**Resolved by M13:** a bare `tree` call (no depth scoping) formerly failed
server-side as an *untyped* -32603 once a real visual tree nests past System.Text.Json's
default `MaxDepth` of 64 (a two-level TreeView expansion suffices, and realized containers are
never un-mounted). The current wire shape is pinned by the matrix suite
(`Bare_Tree_On_A_Deepened_Visual_Tree_Should_Succeed_Within_The_Wire_Depth_Bound`). M13 added a
wire-safe default/maximum depth of 24 and a typed `invalid-query` response above that bound.

### M13 — WPF agent implementation and desktop protocol stabilization
Implements the approved M10 design: framework-neutral desktop hosting extracted to
`XamlMcp.Agent.Hosting`; `XamlMcp.Wpf` targeting `net8.0-windows`; WPF STA/hidden-HWND tests;
live test host; public sample; package and MCP gates. WPF uses native tree, dependency-property,
resource, render, input, command, and automation-provider APIs. Pseudo-classes and style-class
search remain explicit capability gaps.
**Exit:** every enabled tool passes unit and live WPF tests; disabled tools return typed capability
errors; Avalonia remains green after hosting/protocol migration; a real MCP client completes the
full WPF workflow; a fresh WPF template passes the package gate. The protocol becomes stable for
desktop in-process agents; M14/M15 may still require a version bump for other execution models.

### M14 — WinUI agent investigation and design
Evidence-backed investigation of a future `XamlMcp.WinUI` agent over WinUI 3 and the Windows App
SDK. Covers the complete stable contract, unpackaged lifecycle, dispatcher queues,
windows/popups, dependency properties, rendering, input, automation, resources, assets, testing,
and desktop hosting. Disposable spikes may prove risky mappings; no production agent ships.
**Exit:** every contract member has a WinUI path or explicit capability classification; risky
mappings have executable evidence; support floor, package shape, test strategy, protocol impact,
and a bounded implementation milestone are approved.

### M15 — MAUI logical agent and Windows backend
Implements a Windows-first `XamlMcp.Maui` package on MAUI 10.0.80. The production slice reuses
desktop Hosting and exposes logical tree/search/ancestors, bindable properties, resources, and
command actions over protocol v1. Native nodes, screenshots, platform input/actions, assets,
observation, and mobile transports remain typed gaps assigned to bounded follow-on stages.
**Exit:** package and sample build/pack; focused and live real-MCP tests prove attach, inspect,
mutate, resource, and command workflows; every disabled method returns `unsupported-capability`;
all existing test legs stay green; the complete platform matrix and transport/security design name
the Android and Apple implementation gates.

### M16 — WPF control-interaction matrix
Extends `WpfSampleApp` with a presentable matrix of WPF control families and drives every applicable
automation-provider verb, routed-input kind, popup path, virtualization case, and text/toggle/range
interaction through the real MCP stack. This is the WPF counterpart to M12: M13 proves the tool
surface and representative controls; M16 proves per-control semantics.

**Exit:** every applicable WPF control × interaction cell passes or is asserted as a documented
typed capability gap; no silent no-ops; the sample remains public-facing rather than a test rig.

### M17 — WinUI agent implementation

Implements the approved M14 architecture as `XamlMcp.WinUI` over unchanged Protocol and desktop
Hosting. Targets Windows App SDK 2.3.1,
protocol v1, one DispatcherQueue per session, explicit Window registration, and self-contained
unpackaged `win-x64` publishing. Input, raw input, pseudo-classes, style-class predicates, and
logical-tree scope remain typed capability gaps.

**Dependencies:** M13 desktop hosting/protocol stabilization and M14 evidence/design must both be
complete before implementation starts.

**Exit:** every enabled capability passes its named unit and live WinUI proof; every disabled method
or predicate returns typed `unsupported-capability`; a public sample completes the real MCP
inspect/mutate/render/action/asset/observe workflow; a fresh template consumes the NuGet package,
publishes self-contained unpackaged output, and launches outside `bin`; the WinUI native-dialog and
window Driver smoke passes; all Avalonia 11.3/12.x and WPF suites remain green. MSIX, certificates,
Store distribution, multiple UI threads, XAML Islands, and exhaustive control certification remain
out of scope.

### M19 — MAUI multiplatform backbone and Windows/Android completion

Builds on M15's immutable Windows logical-slice evidence. One multi-target `XamlMcp.Maui` package
keeps a shared logical core, completes the Windows render/input/action/
asset/observe backend, and adds an Android lifecycle plus authenticated loopback transport reached
through explicit `adb forward`. Platform views remain internal to protocol v1. The shared adapter
seams admit a later iOS backend without claiming unverified Apple support.

**Dependencies:** M15's shipped logical core and desktop hosting baseline.

**Exit:** every enabled Windows and Android capability passes its named unit, live-agent, real-MCP,
fresh-package, and security gate; the Android workflow passes on an API-26-or-later emulator; all
disabled modes return typed errors; default tests remain device-independent; the complete
repository regression matrix stays green; M15's tag remains fixed and M19 receives a new tag. The
physical Android suite remains an optional follow-up validation lane.

### M20 — MAUI iOS attach and logical backend

Reuses the logical services only after an encrypted trusted forwarding path is proven on macOS.
Native UIKit nodes remain out of protocol v1.
**Exit:** simulator and physical-device lifecycle, credential, package, reconnect, and real MCP
gates pass without tokens entering logs, commands, discovery output, or MCP responses.

### M21 — MAUI Mac Catalyst attach and logical backend

Adds the Mac Catalyst lifecycle and transport after M20's Apple trust design is proven. Native
UIKit/AppKit-boundary inspection remains deferred.
**Exit:** a packaged and unpackaged decision is recorded, the desktop lifecycle and transport pass
on macOS, and a real MCP logical workflow plus fresh-template consumption gate is green.

### M22 — WinUI guarded raw input backend

Implements the approved WinUI input design. A packable Windows input core shares planning,
exact-HWND foreground/destination guards, and `SendInput` marshalling between WinUI and MAUI
Windows. Each framework retains target resolution, coordinate transforms, focus, and observation.

**Dependencies:** M17's WinUI agent and M19's shipped MAUI Windows raw-input backend.

**Exit:** click, move, wheel, key, and type pass live over WinUI MCP with `mechanism=raw`; routed
input remains a typed gap; focus, sibling/foreign-window rejection, cancellation, partial-send,
package-consumer, solution, Release, and documentation gates pass. The residual non-atomic
foreground/z-order race remains documented as a dev-time raw-input limitation.

---

### M23.5 — Cross-agent behavioral convergence and shared hosting

Implements Phase 0 of the
[feature program](specs/2026-08-01-feature-program.md#5-phase-0--m235-cross-agent-convergence) before
the next contracts widen four framework agents again. Two shipped divergences enter through the
repository's bug-fix pattern: Avalonia currently accepts `ValueKind.Collection` for mutation while
the other agents return `NotSettable`, and MAUI rejects empty text for a nullable target while the
other agents return `null`.

After those behaviors converge, one cross-agent value-codec matrix becomes the executable contract.
Framework-neutral mutation guards and primitive conversion move behind one shared implementation;
framework codecs retain their Color, Brush, geometry, and property-system conversions. The shared
node registry gains validation/metadata hooks so WinUI can reuse it without losing dispatcher,
XamlRoot, or top-root checks. It also retains weak reverse maps for the current and previous three
snapshots, reducing stale-reference failures without changing the wire format or replacing M24's
locator work.

M23 already extracted the canonical change-digest algorithm and serialized dispatch gate. M23.5
does not redo those changes or attempt to merge whole tree, property, resource, or observation
services. Residual adapters move only when a shared record yields a measured net simplification.

**Dependencies:** M23's shared protocol and hosting foundation.

**Exit:** the two divergence tests fail before their fixes and pass after them; all four codecs run
one canonical value-conformance matrix; one shared implementation owns common mutation guards and
primitive conversion; WinUI uses the shared registry with all three live-node validations intact;
valid references resolve across four retained snapshots and expire on eviction while dead or
re-rooted nodes remain stale; both Avalonia lines plus WPF, WinUI, MAUI, protocol, hosting, solution,
and Release gates pass. No MCP tool or pipe DTO changes.

**Gate note (2026-08-01):** implementation and Debug solution coverage were complete, including both
Avalonia lines. Release compilation completed without code errors. At this milestone's closeout,
sample-based live coverage used Debug because those samples conditionally attach diagnostics;
Release validation used build/package gates. Attachment follows each framework's opt-in rules:
Avalonia also has a launch-time opt-in, and WinUI and MAUI callers own their diagnostic
gate. The current [CI test matrix](../eng/ci/README.md) includes Release-compatible full
suites and package consumers, with WPF's full live suite in Debug and its no-attachment Release
contract checked by the package proof.

---

M23.5–M28 and M34 implement the completed phases of the
[feature program](specs/2026-08-01-feature-program.md), which governs feature scope, tool contracts,
exclusions, and open decisions where these milestones disagree with older planning notes. Its
feature-decision IDs (FD1–FD24, with FD8–FD12 and M35 retired) are cited below. M36–M39 and the
selected M27 turn that foundation into visually grounded, diagnosable development assistance.

The completed program added four tools and changed `attach` through M34. M27 added the only
post-M34 tool, `failures`.
Each milestone below names the tools it owns; a milestone plan that disagrees with the program
amends it first.

### M24 — Durable targeting: locators, automation IDs, typed ambiguity

Implements FD1 and FD2. Introduces a `target` union — `{snapshotId, nodeId}` *or* a
locator — accepted everywhere a node reference is accepted today (`props`, `set-prop`, `styles`,
`ancestors`, `tree`, `resources`, `screenshot`, `input`, `action`, `pseudo-class`). Locator keys are
`automationId`, `name`, `type`, `text`, and `styleClass`, with optional `within` ancestor scoping
and `nth`. Resolution happens inside the same UI-thread dispatch as the operation it targets.

Adds the missing `automationId` predicate to `search` and the automation id to node key properties
across all four agents (`AutomationProperties.AutomationIdProperty` on Avalonia/WPF/WinUI,
`AutomationId` on MAUI). Adds a typed `ambiguous-target` error carrying bounded candidates and
per-candidate disambiguators; a locator never silently resolves to the first match.

The feature program closes both protocol questions: one structured `target` object replaces the
flat pair, and M24 takes the single protocol-v2 bump for the FD1 target and FD7 coordinate
contracts.

**Tools:** changes `props`, `set-prop`, `styles`, `ancestors`, `tree`, `resources`, `screenshot`, `input`,
`action`, `pseudo-class`, `search`. Adds none.
**Dependencies:** M23.5's shared mutation policy, registry lifecycle, and conformance harness.
**Exit:** every listed tool accepts both target forms on all four frameworks; ambiguous locators
return `ambiguous-target` with candidates rather than acting; automation-id search and key-property
exposure verified live per framework; a real MCP client completes a multi-step flow without an
intervening `tree`/`search` call; both Avalonia lines and all framework suites green.

### M25 — Deterministic `wait-for`, ordered hit-test, screenshot node map

Implements FD3 and FD7. `wait-for` supplies the deterministic synchronization that decides whether
a multi-step agent flow is reliable. `hit-test` exposes the read-only half of coordinate resolution
that `input` already performs internally. `wait-for` accepts a locator plus a condition
(`exists`, `notExists`, `visible`, `enabled`, `focused`, property predicate), polls on the UI thread
within a bounded timeout, and returns a discriminated success: positive conditions include the
resolved reference, while `notExists` includes a null reference. On timeout it returns structured
last-observed state including closest candidates. `hit-test` accepts an optional root target plus
logical `x`/`y`, reports the root's logical-to-physical scale, and returns the ordered element stack,
deepest first, with a node reference per entry. Omitting the root is valid only for a single-root
app; a multi-root omission returns `ambiguous-target`.

FD7 adds the third piece from the same coordinate work: `screenshot` gains an option to return the
ordered node map — bounds plus node reference per entry — alongside the image, from one capture and
one snapshot, so a vision-driven client never has to correlate a picture with a separate tree walk
or guess a coordinate. The same option sets the failure contract: when the capture cannot render
something the tree reports, the response carries the image it has plus a typed account of what is
missing, rather than failing whole.

`hit-test` and the screenshot node map share root resolution, coordinate transforms, clipping rules,
and node identity. Their traversals remain distinct: one returns the stack at a point, while the
other enumerates captured nodes and clipped bounds, including occluded or non-hit-testable nodes.

**Tools:** adds `wait-for`, `hit-test`. Changes `screenshot`.
**Dependencies:** M24's locator.
**Framework support:** Avalonia and WPF provide all three observation features. WinUI and MAUI
provide ordered hit-testing and advertise typed `unsupported-capability` gaps for waiting and
screenshot node maps.
**Exit:** `wait-for` satisfies and times out deterministically against real asynchronous UI on both
Avalonia lines and on WPF; timeout payloads carry last-observed state; `hit-test` returns the full
ordered stack and mutates nothing (asserted against the change digest); the screenshot node map
round-trips to working `props`/`action` calls without an intervening tree walk, and a deliberately
unrenderable region produces a partial image plus a typed account rather than a failure; unsupported
framework or coordinate-space cases return typed capability errors.

### M26 — Binding, data-context, and template diagnostics

Implements FD4. Exposes the XAML binding graph a framework-neutral element model
cannot carry: binding path, source, mode, converter, current value, status, and errors; DataContext
type and the inheritance origin that supplied it; templated parent and control/data template
identity.

Task one is Tier classification of the Avalonia path against the ref/lib split — the binding entry
types reachable through `GetStoreDiagnostic` and `UntypedBindingExpressionBase`'s public surface —
before any implementation depends on it. WPF uses fully public
`BindingOperations.GetBindingExpression`. WinUI and MAUI degrade explicitly. The milestone is scoped
to survive an Avalonia degradation as a documented capability gap, following the `styles` precedent.

Ships as **one** `bindings` tool rather than separate binding, data-context, and template tools
([feature program](specs/2026-08-01-feature-program.md#fd4--binding-datacontext-and-template-diagnostics-form-one-answer)):
the three are read together to answer one question, and one capability gate can
degrade the whole answer honestly. Splitting is **OPEN-4**, to be reopened only if M26 finds a
capability-gating reason.

**Tools:** adds `bindings`.
**Dependencies:** M23.5's conformance harness; released with M24 and M25.
**Exit:** a live binding failure is diagnosable end-to-end through a real MCP client on Avalonia and
WPF — wrong path, missing source, and converter failure each produce a distinct, actionable
result; every framework either implements the capability or reports a typed gap; the framework
feature matrix and user documentation describe the capability in developer-outcome terms.

Implemented with one combined answer on Avalonia and WPF. Avalonia reports effective modes for
recognized runtime expressions (including verified multi-binding behavior) and bounded retained
exception details with shallow typed `Data` entries, with explicit gaps for
unavailable runtime contracts or omitted details; WinUI and MAUI advertise `bindings: false` and return
`unsupported-capability`. WPF reports converter failures retained by `BindingExpression`; a converter
exception that escapes directly into application code is not retained by WPF for later inspection.

### M28 — Release readiness: local proof, publishing, onboarding and scenario CLI

Runs after M26 closes the primary feature surface and before post-M34 workflow depth. Adds a
local release matrix covering both Avalonia lines plus the WPF, WinUI, and MAUI legs; a tag-driven
local publishing workflow for the stable `eng/release-packages.json` set; `xamlmcp check` for runtime,
package versions, agent reachability, protocol version, Driver availability, and ADB state;
`xamlmcp init` for MCP client configuration; and `xamlmcp run` for authored scenarios expressed as
ordered public tool names and arguments.

`run` uses the packaged public protocol rather than framework internals. It launches or connects
from explicit caller configuration and returns per-step outcomes, the cumulative M7 digest,
requested screenshots, typed failures, and a deterministic exit status. Recording and a continuous
journal are not prerequisites.

This ordering splits FD5: local release proof, onboarding, diagnosis, scenario execution, and
publishing of the stable primary package set enable real use; post-M34 workflow and diagnostic depth
follow that foundation. Local verification remains mandatory throughout feature implementation.

**Dependencies:** M24–M26 are complete; package identities and the release set are stable. M27 is
explicitly not a dependency.
**Exit:** the local matrix is green for every supported leg; the accepted proof contains the exact
eight package artifacts selected for publishing; `check` diagnoses a deliberately broken
host with actionable output; `init` configures a real MCP client that then attaches successfully;
`run` executes one authored scenario through the same public path as a real MCP client.

### M34 — Rebuild-aware attachment and session continuity

Implements FD15 after M28. Extends `attach` so a client can wait pre-emptively and boundedly for a
replacement of the most recently attached application during a build/restart. The server matches
only stable fields from retained, sanitized discovery metadata, excludes instances observed with
the original attachment, and independently authenticates the new instance. It adds no tool and no
durable public application identity.

The replacement receives a new process identity, instance id, transport endpoint, token, attachment
generation, snapshots, and node references. Zero matches continue waiting; multiple candidates
return typed ambiguity; timeout returns bounded last-observed candidates. Readiness proves an
authenticated bounded probe, while application-screen readiness remains `wait-for`'s responsibility.

**Tools:** changes `attach`; adds none.
**Dependencies:** M28's packaged server and public verification path.
**Exit:** a real Avalonia and WPF build/restart loop attaches, captures an exact reference, starts
the replacement wait before terminating the old process, rejects the old reference and credentials,
attaches the intended replacement, resolves a durable locator, and completes a multi-call scenario.
WinUI and MAUI pass the same server-side contract or report a documented lifecycle limitation
through `check` and typed replacement results.

### M27 — Action-correlated XAML failure evidence

Implements selected FD23. Adds one bounded attachment-scoped `failures` tool for binding failures
and framework-exposed dispatcher or unhandled exceptions. Entries correlate to mutation/action
windows, redact unrestricted exception data, carry no snapshot-scoped references, and expire with
the attachment generation. This milestone does not add general logs, network capture, or profiling.

**Tools:** adds `failures`; existing mutation tools expose the correlation cursor in their result.
**Dependencies:** M7 observation, M26 binding diagnostics, and M34 attachment generations.
**Framework support:** Avalonia and WPF establish the contract first; M38 carries it to WinUI and
MAUI where their public framework APIs expose equivalent evidence.
**Exit:** after an action, an agent retrieves bounded binding/exception evidence attributed to that
attachment and action window on Avalonia and WPF; replacement invalidates the old cursor.

Completed 2026-08-03 after corrective gates. Real MCP clients invoke a live Avalonia and WPF action
that introduces a binding path error, then retrieve it using the action's cursor. The replacement
gates reject the old failure cursor after both Avalonia and WPF rebuilds. A 300-entry paging round
trip proves that `nextCursor` loses no evidence; a 513-entry case proves oldest-first eviction at
the 512-entry bound. Privacy tests remove substituted Avalonia values, quoted WPF values, paths,
and exception messages. Capture starts before the first mutation or `failures` query. The aggregate
suites pass with 784 Avalonia/shared, 154 WinUI, and 174 WPF tests and zero failures.

### M37 — Agent operating contract

Implements FD21. Session failures (`not-attached`, `agent-timeout`, and `agent-disconnected`) gain
structured recovery actions. Tree and search can return bounded ready-made durable targets through
an additive option. `init` can emit an opt-in CLAUDE.md/AGENTS.md snippet that teaches locators,
semantic trees, mutation digests, failure evidence, deterministic waits, and replacement attach.
Documentation and agent guidance recommend `profile: "semantic"` while the wire default remains
stable.

**Tools:** changes `tree`, `search`, and session error envelopes; adds none. Changes `init`.
**Dependencies:** M24 locators, M27 failure evidence, M28 onboarding, and M34 recovery.
**Exit:** a fresh agent follows one documented grammar, self-recovers from session loss without
parsing prose, and completes representative inspection and diagnosis tasks with fewer discovery
calls and payload bytes than the raw-tree path.

### M36 — Grounded set-of-marks screenshots

Implements FD20. `screenshot` gains an opt-in annotation built from its same-capture node map. It
composites bounded numbered badges over interactive, named, focused, or state-bearing nodes and
returns each badge's bounds and ready-to-use durable target. The response reports omitted marks and
preserves the original image and node map.

**Tools:** changes `screenshot`; adds none.
**Dependencies:** M24 locators and M25 same-capture maps.
**Framework support:** Avalonia and WPF first; WinUI and MAUI follow M38's node-map work.
**Exit:** an agent can inspect one annotated image and call `props` or `action` through a returned
target without a separate tree/search call; mark count, payload, and capture time remain bounded.

### M38 — WinUI and MAUI development-assistance parity

Implements FD22. WinUI and MAUI gain deterministic `wait-for`, same-capture screenshot node maps,
grounded screenshot support after maps pass, full mutation digests where sampled diffs weaken
evidence, and M27 failure evidence where public framework APIs permit it. Shared conformance cases
keep contracts identical; unsupported behavior remains a typed capability gap rather than a
substituted sleep.

**Tools:** completes framework support for `wait-for`, `screenshot`, mutation result digests, and
`failures`; adds none.
**Dependencies:** M25, M27, and M36.
**Exit:** an interactive agent can wait for application state, ground a capture, inspect full
mutation evidence, and retrieve supported XAML failures on each local lifecycle, or receive a
precise platform limitation.

### M39 — Adaptive settle and measured local budgets

Implements FD24. Mutation observation exits early after consecutive stable fingerprints while the
requested settle remains an upper bound. The existing fingerprint and serialization benchmark suite
expands to tree, search, locator resolution, properties, bindings, action-to-postcondition,
screenshot maps, and replacement attachment, recording allocations, payload bytes, and token
estimates. Avalonia search first gains the 10,000-node/cycle guard already used by the other agents.
Cases retain CDP's useful BenchmarkDotNet discipline: memory diagnostics, explicit baselines, and
unoptimized controls where meaningful. Reviewed performance budgets remain part of local release
proof; hosted tests do not replace these local performance gates.

**Tools:** changes mutation timing, not tool shape.
**Dependencies:** M38's shared conformance corpus.
**Exit:** common interactive operations meet reviewed latency, allocation, and payload budgets;
adaptive settling preserves observable postconditions; and local release proof rejects material
regressions.

### Demand-gated exploration

Reduced-capability UIA attachment may provide a zero-install trial after the instrumented loop is
demonstrably better and its security boundary is designed. Reversible resource/theme overrides,
network evidence, MAUI Apple platforms, and WebView/Blazor inspection remain demand-gated. Full CDP
emulation, passive interaction recording, test-script export, arbitrary runtime C# evaluation,
generic profiling, unauthenticated remote inspection, and silent mutation retry remain excluded.

### Cross-cutting robustness and performance rules

The competitive review changes acceptance criteria across M27 and M36–M39, not just M39. Every new
path preserves authenticated local sessions, attachment-generation isolation, typed stale and
ambiguous references, bounded traversal/work/payloads, redaction, and the rule that an indeterminate
mutation is never retried silently. Each milestone measures its affected interactive path locally
before and after the change. M36 caps and measures mark composition; M37 caps and measures returned
targets; M38 retains typed capability gaps rather than substituting sleeps; M27 uses a fixed bounded
attachment-scoped journal; and M39 owns the repeatable cross-operation benchmark suite.

CDP's measured render/screencast work informs benchmark discipline, but not product scope. XamlMcp
keeps one-shot bounded captures and does not add video, screencast, or streaming backpressure
infrastructure without demonstrated development-assistance demand.
