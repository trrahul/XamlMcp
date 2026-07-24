# XamlMcp.Driver — native dialogs & window management (design)

Status: **implemented as M11** (tag `m11`; pulled ahead of M10 by user decision 2026-07-18).
Approved in brainstorming 2026-07-17 (v2, post-Codex review). Packaging amended at T1
(Contracts seam + ALC-loaded payload — see §Packaging); the spike's selector table gained
the folder-picker template (edit aid 1152) during the M11 verify.

Names in this spec assume the M5.5 rename (`XamlMcp.*`) has landed.

## Purpose

The in-process agent goes blind the moment the app opens a **native dialog** (file picker,
message box): the dialog is not in the visual tree, and the dispatcher job that opened it
is parked inside the native modal loop until the dialog closes. (Amended 2026-07-18 per
spike finding [F7](2026-07-18-driver-uia-spike-findings.md): the modal loop pumps the
thread's message queue, so the dispatcher itself stays live for *other* jobs — the agent
remains responsive; it just cannot see or finish what the dialog is blocking.)
`XamlMcp.Driver` is the out-of-process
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
synthesized input. After `ValuePattern.SetValue` on a native file-name edit, the Windows
adapter sends that exact edit's parent a targeted `EN_CHANGE` notification; current common
dialogs otherwise update the visible text without committing the absolute path.

## Zero protocol changes

Without OS input there is no screen-coordinate targeting, so the pipe protocol is
untouched: no geometry RPC, no new capability flags on the agent, nothing for M10's
protocol-stability review. Dialog and window discovery need only the target's **pid and
process start time — both already in the discovery file** (`DiscoveryInstanceDto`).
Driver tools return **no M7 change digest** in v1; their results state what the driver
observed via UIA (window appeared/closed, action invoked), and the tool descriptions say
digests come only from agent tools.

## The canonical choreography (modal dialogs)

> **Amended 2026-07-18** after the feasibility spike
> ([findings F7](2026-07-18-driver-uia-spike-findings.md)). Original wording claimed a
> native modal "blocks the UI thread — and with it the agent's dispatcher". Recorded
> reality (both Avalonia lines, heartbeat-verified): the native modal message loop pumps
> the thread's queue, so the dispatcher keeps running other jobs — timers fired
> throughout file pickers and even a synchronous `MessageBoxW`. Only the dispatcher job
> that opened the dialog is parked until it closes.

When an M6 in-process click opens a native modal dialog, the click RPC's outcome depends
on how the handler opened it:

- Handler blocks synchronously (`ShowDialog`, `MessageBoxW`): the click's dispatcher job
  cannot complete → the RPC returns `outcome-indeterminate` by the existing §4 dispatch
  rules.
- Handler awaits an async picker (`StorageProvider.SaveFilePickerAsync` etc.): the job
  yields at the first await, so the RPC may **complete normally** while the dialog is
  up. (Design inference from awaited-handler semantics; the spike verified the live
  dispatcher, not an RPC round-trip.)

Either way the dialog is invisible to the visual tree, the agent stays responsive to
subsequent calls, and `dialog-wait` is the discovery path. The designed handoff:

1. AI calls the agent's `input`/`action` tool → app opens a modal dialog → tool returns
   `outcome-indeterminate` (sync-blocking handler) or completes normally (awaited
   picker) with no dialog visible in the tree.
2. AI calls `dialog-wait` (driver, out-of-process) → gets a dialog ref + structural
   description.
3. AI calls `dialog-act` (e.g. `set-file-name` + `accept`) → dialog closes, the parked
   job (if any) resumes, and the app's flow continues.

The MCP tool descriptions teach this sequence explicitly (the §8.4-style caveat pattern):
`outcome-indeterminate` — or an in-app action that visibly did nothing — after a click
that plausibly opened a dialog → try `dialog-wait`.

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
- `set-file-name <path>` — `ValuePattern` plus the targeted native edit-change notification on
  the file-name edit. The path is validated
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

> **Amended 2026-07-18 (M11 T1 gate result):** the multi-TFM option is **not viable** —
> `dotnet pack` fails with `NETSDK1146` ("PackAsTool does not support
> TargetPlatformIdentifier being set") on the `net10.0-windows` inner build, and .NET 10's
> RID-specific tool packaging (`ToolPackageRuntimeIdentifiers`,
> learn.microsoft.com/dotnet/core/tools/rid-specific-tools) does not lift that
> restriction — RID-split packages still require a platform-neutral TFM. The fallback
> below is therefore the design. FlaUI on plain `net10.0` was also probed and rejected:
> it resolves only via NU1701 AssetTargetFallback to net4x assets (unsupported at
> runtime).

- `XamlMcp.Driver.Contracts`: `net10.0`, zero dependencies — `IDriverHost`, result
  records, and the driver error type. The only assembly both sides reference.
- `XamlMcp.Driver`: `net10.0-windows`, depends on `FlaUI.UIA3` (MIT) — FlaUI is used for
  **UIA only**; nothing FlaUI-shaped appears in the driver's public API, so it can be
  swapped for hand-rolled UIA3 interop later without contract changes. Implements
  `IDriverHost`.
- `XamlMcp.Server`: single-TFM `net10.0`, references only Contracts. The driver and its
  FlaUI dependencies are packed into the tool package as content under
  `tools/net10.0/any/driver/`; on Windows with `--enable-driver` the factory loads
  `XamlMcp.Driver.dll` from that folder via `AssemblyLoadContext.Default` (with a
  `Resolving` handler for the driver's dependencies) and instantiates the `IDriverHost`
  implementation; everywhere else it returns the null host. Contracts unify across the
  load because Contracts ships beside the server assembly, not in `driver/`.
- Driver unit tests live in a dedicated `tests/XamlMcp.Driver.Tests` (`net10.0-windows`)
  project so `tests/XamlMcp.Tests` keeps its platform-neutral TFM.

## Feasibility spike (gate between this spec and the implementation plan)

> **Status 2026-07-18:** recorded — see
> [2026-07-18-driver-uia-spike-findings.md](2026-07-18-driver-uia-spike-findings.md)
> (verdict: trees usable; Win11/en-US cells on both Avalonia lines; Win10 and
> second-locale passes outstanding as user actions; recipe in
> [../plans/driver-uia-spike.md](../plans/driver-uia-spike.md)).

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

## Amendment (adopted 2026-07-24, M23): slug vocabulary and typed host seam

Ratified from the SOLID/DRY/YAGNI review findings 49 and 52
(docs/specs/2026-07-23-solid-dry-yagni-review-findings.md); pre-release, so the renames are
allowed contract changes. The m10 contract ledger rows are updated in the same commit.

### D6 — domain-neutral error slugs

The dialog-domain slugs were being reused for window operations, making the machine-readable
code ambiguous. New vocabulary:

| Old slug (site) | New slug | Meaning | Recovery |
|---|---|---|---|
| `stale-dialog` (vanished window, malformed window ref, generation mismatch) | `stale-ref` | The dialog or window ref no longer resolves (close, detach, generation change, malformed ref) | Re-list (`dialog-wait` / `window-list`) |
| `stale-dialog` ("no app is attached") | `not-attached` | No attached app/driver | Re-attach |
| `unsupported-dialog` (unknown action string, dialog or window) | `unsupported-action` | The action verb is not in the tool's vocabulary | Use an advertised action |
| `unsupported-dialog` (window-act execution failure) | `act-failed` | The action was valid but the UIA operation failed | Inspect message; retry or re-list |

`unsupported-dialog` keeps only its documented adapter meaning: a dialog whose structure no
adapter handles (read-only structure still returned). `stale-dialog` disappears from the
vocabulary. This lands before the WPF driver port so the ledgered slugs do not become a
cross-framework contract in their misnamed form.

### D7 — typed IDriverHost seam

`IDriverHost` returns the typed Contracts records the assembly already defines —
`DialogWaitResult`, `DialogActResult`, `IReadOnlyList<WindowInfo>`, `WindowActResult` — instead
of pre-serialized JSON strings. Serialization happens exactly once, in `DriverTools.Call`, which
already owns the `DriverException`-to-`McpException` mapping. `DriverJson` (camelCase, string
enums) moves from `XamlMcp.Driver` to `XamlMcp.Driver.Contracts` so the wire profile is defined
beside the records it serializes; Contracts stays zero-dependency (System.Text.Json is in-box
for net10.0). Type identity across the seam is guaranteed by the existing load design (Contracts
ships beside the server; both sides load in `AssemblyLoadContext.Default`). The tool JSON output
must remain byte-identical — pinned by a golden-output test in M23.
