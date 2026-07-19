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
| M10 | WPF agent (XamlMcp.Wpf, net8.0-windows) | — | not started |
| M11 | XamlMcp.Driver: native dialogs & window management | mixed | done (2026-07-19) — pulled ahead of M10; verified live against DedupAI (folder picker → scan) and via opt-in desktop choreography tests; spike Win10/locale cells remain open validation items |
| M12 | Control-interaction matrix over SampleApp | mixed | plan written (2026-07-19) — scoped at M11 close: M11's gates proved the tool surface, not per-control interaction semantics |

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

Dependencies are strictly linear — each milestone builds on the previous one. (M5's exit gate
verifies pseudo-classes through `props`, so it depends on M4 like everything else depends on its
predecessor.)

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

### M10 — WPF agent
`XamlMcp.Wpf` (net8.0-windows) speaking the existing protocol; spec written when M9 closes,
against the [WPF contract spike](specs/2026-07-17-wpf-contract-spike.md). Protocol is
provisional until this milestone validates it.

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
