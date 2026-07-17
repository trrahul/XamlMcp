# XamlMcp.Driver — native dialogs & window management (design)

Status: approved in brainstorming 2026-07-17 (v2, post-Codex review). Timing: **spec now,
milestone slot decided at M9 close** (recommendation: M11, after the WPF agent). No roadmap
row yet — one is added at the decision checkpoint; adding it now would collide with the
in-flight M5.5 roadmap edits.

Names in this spec assume the M5.5 rename (`XamlMcp.*`) has landed.

## Purpose

The in-process agent goes blind the moment the app opens a **native dialog** (file picker,
message box): the dialog is not in the visual tree, and if it is modal it blocks the UI
thread — and with it the agent's dispatcher. `XamlMcp.Driver` is the out-of-process
complement that handles exactly that gap, plus basic window management, for **instrumented
apps only**. It is a Windows-only library consumed by `XamlMcp.Server`; its tools appear in
the same MCP toolbox as the pipe tools.

## Explicitly rejected: synthesized OS input

v1 contains **no `SendInput`, no `os-click`/`os-type`/`os-key`**. The 2026-07-17 Codex
review established that free-form OS input (a) cannot be scoped to the target process —
`SendInput` has no target parameter, so a prompt-injected client could type into any app —
and (b) cannot honor a "fails if focus was stolen" guarantee, because foreground
verification is not atomic with injection. M6's in-process input already covers in-app
interaction with none of those risks. Revisit condition: demonstrated user demand plus a
dedicated hardening effort (opt-in flag, ref-only targeting, custom batched input backend,
interactive-runner certification matrix — see the review findings for the full bill).

Everything the driver does works through **UIA patterns** (`InvokePattern`,
`ValuePattern`, window patterns), which target specific automation elements and need no
synthesized input.

## Zero protocol changes

Without OS input there is no screen-coordinate targeting, so the pipe protocol is
untouched: no geometry RPC, no new capability flags on the agent, nothing for M10's
protocol-stability review. Dialog and window discovery need only the target's **pid and
process start time — both already in the discovery file** (`DiscoveryInstanceDto`).
Driver tools return **no M7 change digest** in v1; their results state what the driver
observed via UIA (window appeared/closed, action invoked), and the tool descriptions say
digests come only from agent tools.

## The canonical choreography (modal dialogs)

When an M6 in-process click opens a modal dialog, `ShowDialog` blocks the UI thread, so
the click RPC itself cannot complete — it returns `outcome-indeterminate` by the existing
§4 dispatch rules. That is the designed handoff, not a failure:

1. AI calls the agent's `input`/`action` tool → app opens a modal dialog → tool returns
   `outcome-indeterminate` (UI thread blocked).
2. AI calls `dialog-wait` (driver, out-of-process — unaffected by the blocked UI thread)
   → gets a dialog ref + structural description.
3. AI calls `dialog-act` (e.g. `set-file-name` + `accept`) → dialog closes, UI thread
   unblocks, the agent is responsive again.

The MCP tool descriptions teach this sequence explicitly (the §8.4-style caveat pattern):
`outcome-indeterminate` after a click that plausibly opened a dialog → try `dialog-wait`.

## Tool surface

All driver tools: Windows-only, present only when the server is started with
`--enable-driver` (off by default), and scoped to the attached app's process — the driver
never touches windows outside it.

### `dialog-wait`
Waits (default 5 s, max 30 s, caller-tunable within that) for a native dialog owned by the
attached process to appear, then returns an opaque dialog ref plus **bounded structural
metadata**: control types, AutomationIds, names, patterns available — **no control values**
(no filenames, no recent-file lists, no text-box contents; password controls are never
described). Matching is baseline-then-delta:

- While the driver is enabled, the server snapshots the process's top-level HWNDs before
  forwarding every mutating agent call (the baseline).
- A dialog is a top-level HWND that (a) appeared after the baseline, (b) belongs to the
  pid **and** process start time from the discovery file (pid-reuse guard), (c) has
  `GW_OWNER` ancestry into the app's windows or is modal to them, and (d) matches a known
  adapter (below) or is returned as `unsupported-dialog` with read-only structure.

Dialog refs are **attachment-generation-scoped**: they go stale (typed `stale-dialog`
error) on agent detach, process exit, or dialog close, and every subsequent act
revalidates HWND → pid → start time before touching anything. The server holds a process
handle for the attachment's lifetime so pid recycling cannot alias a new process.

### `dialog-act`
Semantic actions only — no free-form clicking or typing:

- `accept` / `cancel` — invoke the dialog's affirmative/negative button via
  `InvokePattern`, located by adapter knowledge (AutomationId/control type), never by
  localized title text.
- `set-file-name <path>` — `ValuePattern` on the file-name edit. The path is validated
  against **configured filesystem roots** (server option `--driver-file-roots`, default:
  the user profile directory); outside → typed `path-not-allowed` error.
- `select-button <automationId>` — for message boxes with several choices.

Ambiguity (two candidate buttons, none matching) is a typed error, never a guess.
`accept` on a save dialog overwrites files — the tool description marks it destructive,
and the result reports the final state (dialog closed / still open / validation error
surfaced by the dialog).

**v1 adapters:** the Win32 common file dialog (open/save — what Avalonia's
`StorageProvider` uses on Windows) and standard message-box windows. Anything else:
`unsupported-dialog` + read-only structure, so the AI can at least describe it to the user.

### `window-list` / `window-act`
`window-list` returns opaque refs for the process's top-level windows: title, control
type, state (minimized/maximized/fullscreen), bounds in **physical pixels**, and whether
resize/move are supported (`WindowPattern`/`TransformPattern` capabilities). `window-act`
performs `activate`, `move`, `resize` with work-area validation and post-verification
(report actual resulting bounds — DWM may clamp). `close` is a **separate destructive
action** requiring `confirm: true`; its result may legitimately be `target-exited` (the
app quit — agent connection drops too) or `confirmation-dialog-opened` (handled via
`dialog-wait`, completing the loop).

## Capabilities & preflight

Two computed capability flags, surfaced through the server's tool availability:
`driver.dialog` and `driver.window`. Both require: Windows, `--enable-driver`, an attached
agent, and a passing **preflight** — same session id as the target, interactive input
desktop, target not at higher integrity level. Failures are typed:
`non-interactive-session`, `different-session`, `integrity-level-blocked`. Elevated
targets and UAC prompts are **unsupported, stated in the tool descriptions** (UIA cannot
cross the integrity boundary without UIAccess signing, which we will not pursue).
Tools are statically advertised when `--enable-driver` is set and return the typed
capability error when preflight fails at call time — no MCP tool-list change
notifications (avoids a new lifecycle; revisit if clients handle list-changed well).

## Concurrency & limits

Driver mutations are serialized through a per-session named mutex (multiple `xamlmcp`
processes on one desktop cooperate; physical user input obviously cannot be excluded and
the docs say so). All waits bounded (defaults + hard maxima); `set-file-name` length and
path depth bounded; results are compact JSON (structure lists capped, deep trees
truncated with a marker).

## Packaging & the TFM seam

- `XamlMcp.Driver`: `net10.0-windows`, depends on `FlaUI.UIA3` (MIT) — FlaUI is used for
  **UIA only**; nothing FlaUI-shaped appears in the driver's public API, so it can be
  swapped for hand-rolled UIA3 interop later without contract changes.
- `XamlMcp.Server`: multi-targets `net10.0;net10.0-windows`. The windows TFM references
  the driver; the base TFM compiles a null implementation behind a thin `IDriverHost`
  seam (interface + factory — the only place the split is visible).
- **Verification gate (first plan task, before any feature code):** prove that
  `dotnet pack` produces one tool package and `dotnet tool install -g` yields a working
  `xamlmcp` with driver tools on Windows and without them on Linux/macOS. If tool TFM
  selection does not behave (this is the one unverified assumption), fallback:
  single-TFM server + driver assemblies shipped in the package's `runtimes/win-x64/`
  and loaded via `AssemblyLoadContext` on Windows.

## Feasibility spike (gate between this spec and the implementation plan)

A throwaway harness (not shipped) records, for Avalonia 11.3.x and 12.x on Windows 10 and
11 in at least two locales (one non-English): the HWND ownership chain, UIA ProcessIds,
control tree, AutomationIds, and patterns of (a) the `StorageProvider` save/open dialogs
and (b) a message-box-style modal. The v1 adapters' selectors are written from these
recordings, committed as a findings doc in `docs/specs/` (verified-facts format). If the
recordings show unusable trees, the design returns to brainstorming rather than shipping
guesswork. WPF gets the same recording pass at its own milestone.

## Testing

- **Unit:** dialog matching (baseline-delta, ownership, pid+start-time revalidation) and
  adapter selection against a faked UIA abstraction (`IUiaSurface` — the thin interface
  the driver uses instead of raw FlaUI types); path-root validation; preflight decisions.
- **Live (opt-in):** `[Trait("Category","Desktop")]`, excluded from default `dotnet test`.
  TestHost gains a button opening a real save dialog; tests drive agent-click →
  `outcome-indeterminate` → `dialog-wait` → `set-file-name`/`accept` → file exists.
  Run on a self-hosted interactive Windows runner; environment-skips are reported
  distinctly from passes (a skipped desktop test never counts as green coverage).
- Both stay green with `--enable-driver` off: driver-off is the default state and every
  tool's absence is asserted.

## Non-goals (v1)

- Synthesized OS input in any form (see "Explicitly rejected" — including drag, hover,
  scroll).
- Driving uninstrumented apps; anything outside the attached process.
- Cross-platform dialog handling (macOS/Linux native dialogs).
- M7 change digests from driver tools.
- Elevated/UAC targets; secure desktop.
- MCP tool-list change notifications.

## Decision checkpoint (recorded for M9 close)

When M9 closes, decide the milestone slot with these criteria: if early users hit the
native-dialog wall (issue reports, MCP transcripts showing stuck flows after
`outcome-indeterminate`), schedule the spike + driver next (M11 before or parallel to
WPF's M10 is acceptable **only** because the driver touches no protocol); otherwise WPF
first, driver M11. Either way the spike precedes the plan.
