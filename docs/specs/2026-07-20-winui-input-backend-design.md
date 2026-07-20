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
target window's process owns the foreground at send time, after one `AttachThreadInput`-assisted
acquisition attempt. The mechanism the WinUI agent needs already exists in this repository; only
its resolution layer is MAUI-specific.

## Decision

Ship `input` (click, move, wheel, key, type) on the WinUI agent through the shared guarded
`SendInput` raw mechanism. `mechanism: "routed"` remains a typed `unsupported-capability` — the
first M14 fact still stands. The capability map advertises `input-raw = true`; the framework
feature matrix moves the WinUI `input` cell from **U** to **C** (raw-only, foreground-dependent).

Protocol version stays 1. `InputRequest`/`InputResult` already carry everything required; no DTO
changes.

## Prerequisite amendment

Before implementation code, the main design doc gains an amendment superseding Amendment A4's
input conclusion for WinUI. The verified facts it must cite:

- Injection proceeds only when `GetForegroundWindow()` resolves to this process, checked
  immediately before `SendInput`; otherwise the agent throws typed `cannot-execute`. This closes
  the M14 "input lands in an unrelated process" objection within the v1 security boundary.
- The mechanism is attributed as `raw` in every `InputResult`; no routed-input fidelity is
  claimed.
- Precedent: the same pipeline shipped for MAUI-on-Windows in M19, whose windows are WinUI
  windows.

## Components

| Component | Responsibility |
|---|---|
| `XamlMcp.Windows.Input` (new project) | Pure input planning and Win32 send/foreground interop shared by MAUI-Windows and WinUI |
| `WindowsInputPlanner` (moved) | Validates an `InputRequest` and plans Win32 input records; today's `WindowsMauiInputPlanner`, renamed MAUI-neutral |
| Win32 interop (moved) | `SendInput` marshalling, `OwnsForeground`/`TryAcquireForeground`, virtual-screen metrics, `ClientToScreen` |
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
4. Foreground guard, plan, send via the shared core.
5. Observe through `WinUiObservationService` so `InputResult` carries the same digest/snapshot
   payload as `action` and `set-prop`.

Endpoint wiring replaces `Disabled("input")` with the service route and flips
`tools["input-raw"]` to true.

## Error contract

Identical to the MAUI Windows backend, so MCP clients see one raw-input contract:

| Condition | Typed error |
|---|---|
| `mechanism: "routed"` | `unsupported-capability` |
| Foreground not granted after one acquisition attempt | `cannot-execute` |
| Partial `SendInput` acceptance; cancellation after send | `outcome-indeterminate` |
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
- New live WinUI tests in `tests/XamlMcp.WinUI.Tests` drive click, type, and wheel against
  `WinUiTestHost`, behind an opt-in fact attribute: raw input needs an interactive,
  foreground-grantable desktop (the M11 desktop-choreography discipline).
- Milestone gates per the roadmap: solution green on both Avalonia lines; live `/verify` of
  WinUI input over MCP; `/code-review` and `/codex-review` on the cumulative diff; feature
  matrix and roadmap status updated in the closing commit.
