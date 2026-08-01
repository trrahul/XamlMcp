# Roadmap & task governance

**Source of truth for progress.** The [design](specs/2026-07-11-avalonia-ai-inspector-design.md)
says *what* we build; this file says *in what order, how work is tracked, and when a milestone is
done*. Update the status table in the same commit that completes the work it describes.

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
| M9 | SampleApp, end-to-end, packaging, docs | mixed | done (2026-07-18) — "e2e in CI" satisfied by the local both-leg matrix; CI lands with the future GitHub remote (see plan) |
| M10 | WPF contract validation + architecture design | inline | done (2026-07-19) |
| M11 | XamlMcp.Driver: native dialogs & window management | mixed | done (2026-07-19) — pulled ahead of M10; verified live against DedupAI (folder picker → scan) and via opt-in desktop choreography tests; spike Win10/locale cells remain open validation items |
| M12 | Control-interaction matrix over SampleApp | mixed | done (2026-07-19) — every applicable (control × pattern) cell passes or is a documented typed gap ([findings ledger](specs/2026-07-19-control-matrix-findings.md)); two silent no-op product bugs found and fixed (stale-scene pointer hit-testing, dead ItemsControl scroll provider); tree-depth untyped error resolved in M13 |
| M13 | WPF agent implementation + desktop protocol stabilization | inline | done (2026-07-19) |
| M14 | WinUI agent investigation + design | inline | done (2026-07-19) |
| M15 | MAUI logical agent + Windows backend | inline | done (2026-07-19) |
| M16 | WPF control-interaction matrix | inline | done (2026-07-19) — 27 live MCP control cells plus provider/state, Driver, solution, and both-Avalonia-line gates pass; see the [findings ledger](specs/2026-07-19-wpf-control-matrix-findings.md) |
| M17 | WinUI agent implementation | inline | done (2026-07-19) |
| M18 | Packaging, release & distribution | mixed | gates — lean local 1.0.0-preview.1 runner ready; final full run pending; no CI or publication |
| M19 | MAUI multiplatform backbone + Windows/Android completion | inline | done (2026-07-20) |
| M20 | MAUI iOS attach and logical backend | — | not started |
| M21 | MAUI Mac Catalyst attach and logical backend | — | not started |
| M22 | WinUI guarded raw input backend | inline | done (2026-07-20) |
| M23 | SOLID/DRY/YAGNI consolidation ([findings r2](specs/2026-07-23-solid-dry-yagni-review-findings.md)) | mixed | done (2026-08-01) |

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
platform transport/security proof; they may follow M18 packaging work.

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
Per [the rename spec](specs/2026-07-17-xamlmcp-rename-design.md): three green commits —
design amendment, pure mechanical rename (unchanged test counts), neutrality/versioning
implementation. Close: pack `0.1.0-preview.1` of Protocol + Avalonia, publish to claim the
NuGet IDs, request `XamlMcp.*` prefix reservation.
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

**Documents:** [design](specs/2026-07-19-m16-wpf-control-matrix-design.md),
[implementation plan](plans/M16-wpf-control-matrix.md), and
[verified findings](specs/2026-07-19-wpf-control-matrix-findings.md).

**Exit:** every applicable WPF control × interaction cell passes or is asserted as a documented
typed capability gap; no silent no-ops; the sample remains public-facing rather than a test rig.

### M17 — WinUI agent implementation

Implements the approved [M14 architecture](specs/2026-07-19-m14-winui-agent-design.md) as
`XamlMcp.WinUI` over unchanged Protocol and desktop Hosting. Targets Windows App SDK 2.3.1,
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

Builds on M15's immutable Windows logical-slice evidence through the approved
[M19 design](specs/2026-07-19-m19-maui-multiplatform-backbone-design.md). One multi-target
`XamlMcp.Maui` package keeps a shared logical core, completes the Windows render/input/action/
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

Implements the approved [WinUI input design](specs/2026-07-20-winui-input-backend-design.md) through
the [M22 plan](plans/M22-winui-input-backend.md). A packable Windows input core shares planning,
exact-HWND foreground/destination guards, and `SendInput` marshalling between WinUI and MAUI
Windows. Each framework retains target resolution, coordinate transforms, focus, and observation.

**Dependencies:** M17's WinUI agent and M19's shipped MAUI Windows raw-input backend.

**Exit:** click, move, wheel, key, and type pass live over WinUI MCP with `mechanism=raw`; routed
input remains a typed gap; focus, sibling/foreign-window rejection, cancellation, partial-send,
package-consumer, solution, Release, and documentation gates pass. The residual non-atomic
foreground/z-order race remains documented as a dev-time raw-input limitation.
