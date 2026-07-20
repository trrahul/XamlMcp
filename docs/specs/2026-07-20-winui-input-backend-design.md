# WinUI input backend design

**Date:** 2026-07-20

**Status:** approved design; implementation milestone to be slotted in the roadmap (expected M22).

## Problem

The WinUI 3 agent is the only shipped framework without any `input` support.
`WinUiInspectorEndpoint` hard-disables the method and advertises `input-raw = false`. The M14
verdict ([spike findings](2026-07-19-m14-winui-spike-findings.md), Finding I1) rested on two
facts: WinUI routed-event args have no public constructors, and bare `SendInput` is
foreground-dependent and can deliver input to an unrelated process.

M19 changed the second fact's context. The MAUI Windows backend
(`src/XamlMcp.Maui/Platforms/Windows/WindowsMauiInputBackend.cs`) ships a guarded `SendInput`
pipeline that targets live WinUI `FrameworkElement`s: it refuses with a typed error unless the
process owns the foreground at send time, after one `AttachThreadInput`-assisted acquisition
attempt. The WinUI implementation strengthens that precedent by requiring the request's owning
top-level window, rather than any window in the process, to own the foreground. The mechanism the
WinUI agent needs already exists in this repository; only its resolution layer is MAUI-specific.

## Decision

Ship `input` (click, move, wheel, key, type) on the WinUI agent through the shared guarded
`SendInput` raw mechanism. `mechanism: "routed"` remains a typed `unsupported-capability` — the
first M14 fact still stands. The capability map advertises `input-raw = true`; the framework
feature matrix moves the WinUI `input` cell from **U** to **C** (raw-only, foreground-dependent).

Protocol version stays 1. `InputRequest`/`InputResult` already carry everything required; no DTO
changes.

## Main-design amendment

Amendment A7 in the main design supersedes Amendment A4's input conclusion for WinUI. It records
these constraints:

- Injection proceeds only when `GetForegroundWindow()` is the request's owning top-level HWND,
  checked immediately before `SendInput`; otherwise the shared core makes one acquisition attempt
  for that HWND and throws typed `cannot-execute` if exact ownership still fails. Process-wide
  foreground ownership is insufficient because another window in the same application could
  receive the input. For pointer kinds, the shared core additionally verifies that the root HWND
  returned by `WindowFromPoint` at the planned screen coordinates equals the request's owning
  top-level HWND. It rejects foreign windows, same-process sibling windows, and topmost no-activate
  overlays with `cannot-execute`. These checks
  **narrow** the M14 "input lands in an unrelated process" objection to a documented residual
  race — neither check is atomic with `SendInput`, so a foreground or z-order change in the
  microseconds between check and send can still divert input. Amendment A7 states this residual
  risk explicitly, applies it equally to the shipped M19 MAUI backend, and accepts it as a
  dev-time-tool limitation attributed by the `raw` mechanism tag. It does not claim that the
  objection is closed.
- The mechanism is attributed as `raw` in every `InputResult`; no routed-input fidelity is
  claimed.
- Precedent: the same pipeline shipped for MAUI-on-Windows in M19, whose windows are WinUI
  windows.

## Components

| Component | Responsibility |
|---|---|
| `XamlMcp.Windows.Input` (new project) | Pure input planning and Win32 send/foreground interop shared by MAUI-Windows and WinUI |
| `WindowsInputPlanner` (moved) | Validates an `InputRequest` and plans Win32 input records; today's `WindowsMauiInputPlanner`, renamed MAUI-neutral |
| Win32 interop (moved + extended) | `SendInput` marshalling, exact-HWND foreground acquisition/verification, virtual-screen metrics, `ClientToScreen`, and exact root-HWND `WindowFromPoint` verification for pointer kinds |
| `WindowsMauiInputBackend` (refactored) | Keeps lease resolution and `XamlRoot` coordinate transform; delegates planning and sending to the shared core |
| `WinUiInputService` (new) | Resolves the node, transforms coordinates, runs the guard-plan-send pipeline, observes the outcome |

### XamlMcp.Windows.Input

- `net8.0` class library, `AllowUnsafeBlocks`, `[SupportedOSPlatform("windows")]` on the surface.
- Depends only on `XamlMcp.Protocol`. Packs as its own NuGet package (the Protocol precedent),
  versioned in lockstep with the rest of the solution; M18 adds it to the release surface.
- Types stay `internal`; `InternalsVisibleTo` grants access to `XamlMcp.Maui`, `XamlMcp.WinUI`,
  and their test assemblies.
- `XamlMcp.WinUI` references it unconditionally; `XamlMcp.Maui` references it only on the
  Windows target framework.

### MAUI refactor

Behavior-preserving. The backend keeps everything that touches MAUI abstractions
(`MauiPlatformViewLease`, owner/HWND resolution, dispatcher-affinity check, journal) and the
coordinate transform; record planning, native structs, and the foreground guard move out
unchanged. Lands as its own commit before any WinUI code, gated on the existing M19 Windows
tests, so in-flight M19 work continues on an unchanged mechanism.

Two hardenings then land as separate commits *after* the extraction, each covered by its own
tests:

- exact-window verification (the foreground root and, for button, wheel, or move, the
  `WindowFromPoint` root must equal the request's owning top-level HWND) — lives in the shared
  core's Win32 interop, so MAUI inherits it automatically; and
- the keyboard-focus precondition for `key`/`type` with an explicit target. This cannot live in
  the shared core (it needs WinUI focus APIs the `net8.0` library deliberately lacks), so it is a
  documented per-consumer obligation: the WinUI service implements it in this milestone, and the
  MAUI Windows backend — whose platform views are also WinUI `FrameworkElement`s and which lacks
  the same precondition today (its live tests mask the gap by clicking the entry before typing) —
  gets the identical fix in its own resolution layer in the same hardening commit.

### WinUiInputService

Mirrors the MAUI backend's pipeline:

1. Resolve `request.Ref` through `WinUiNodeRegistry` to a `FrameworkElement`; a null ref targets
   coordinates on the root of the most recently activated registered window — this agent's
   equivalent of the protocol's "primary root" (MAUI resolves its primary window).
2. Resolve the owning window and HWND through `WinUiWindowRegistry`; execute on the owning
   `DispatcherQueue`.
3. Transform the element rect to screen coordinates: `TransformToVisual(root)` +
   `XamlRoot.RasterizationScale` + `ClientToScreen`; reject a missing or non-finite scale as
   `invalid-query`.
4. For `key` and `type` with a non-null `request.Ref`: focus the target first. The planner routes
   keyboard records by focus, not geometry, so an unfocused ref would silently type into whatever
   control currently holds focus. The service calls `Control.Focus(FocusState.Programmatic)` and
   verifies `FocusManager.GetFocusedElement(XamlRoot)` is the target afterwards; a target that is
   not focusable or fails the postcondition is rejected with `cannot-execute` rather than
   injected blind. A null ref keeps current focus by definition and skips this step.
5. Foreground guard, plan, send via the shared core.
6. Observe through `WinUiObservationService` so `InputResult` carries the same digest/snapshot
   payload as `action` and `set-prop`. `WinUiObservationService.RunObservedAsync` currently lets
   cancellation escape from its settle delay; before input routes through it, it must adopt
   `MauiObservationService`'s mutation-started tracking so post-send cancellation surfaces as
   `outcome-indeterminate` instead of a cancellation error.

Endpoint wiring replaces `Disabled("input")` with the service route and flips
`tools["input-raw"]` to true.

## Error contract

Identical to the MAUI Windows backend, so MCP clients see one raw-input contract:

| Condition | Typed error |
|---|---|
| `mechanism: "routed"` | `unsupported-capability` |
| Owning top-level window not granted foreground after one acquisition attempt | `cannot-execute` |
| A foreign or same-process sibling window covers the planned pointer coordinates | `cannot-execute` |
| Keyboard target not focusable, or focus postcondition fails | `cannot-execute` |
| Partial `SendInput` acceptance; cancellation after send (including during observation settle) | `outcome-indeterminate` |
| Missing/invalid coordinates or rasterization scale | `invalid-query` |

## Out of scope

- Touch and pen synthesis. `InputInjector` (Windows.UI.Input.Preview.Injection) was considered
  and rejected for v1: still global and foreground-dependent, with packaged-app capability
  quirks, for no targeting benefit over guarded `SendInput`. Recorded here as the future path if
  touch/pen is ever required.
- WPF. Its raw-input verdict is unchanged
  ([proof findings](2026-07-19-wpf-raw-input-proof-findings.md)); adopting guarded `SendInput`
  for WPF is a separate future decision.
- The WinUI control-interaction evidence milestone (M12/M16 analogue); it follows this milestone
  as its own sub-project.
- Routed-input emulation of any kind on WinUI.

## Testing and gates

- Planner unit tests move with the code and run from both consumers' test suites.
- The existing M19 MAUI Windows live tests are the refactor's regression net.
- New live WinUI tests in `tests/XamlMcp.WinUI.Tests` cover **every advertised kind** — click,
  move (asserted via cursor position and a `PointerMoved` handler on the host), wheel, key
  (asserted via `KeyDown` delivery to a focused control), and type — against `WinUiTestHost`,
  behind an opt-in fact attribute: raw input needs an interactive, foreground-grantable desktop
  (the M11 desktop-choreography discipline). The capability flag flips only when all five pass
  live, plus the focus-precondition rejection and foreign-overlay rejection paths.
- Milestone gates per the roadmap: solution green on both Avalonia lines; live `/verify` of
  WinUI input over MCP; `/code-review` and `/codex-review` on the cumulative diff; feature
  matrix and roadmap status updated in the closing commit.
