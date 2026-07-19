# WPF raw-input proof findings

**Date:** 2026-07-19

**Milestone:** M13

**Decision:** Keep `input-raw` false for WPF.

## Question

Can the WPF agent use the public `InputManager.ProcessInput(InputEventArgs)` API to provide the
protocol's raw click, move, key, and type operations without overstating their fidelity?

M13 requires every operation to preserve the requested event order, focus, hit target, modifiers,
coordinates, capture, and state change. A paper mapping or an event merely reaching a handler does
not pass.

## Probe

The disposable probe ran on .NET SDK 10.0.301 against the repository's WPF test target. It hosted a
40-by-20 `Button` in a real hidden `HwndSource` on an STA dispatcher. The probe constructed only
public WPF event arguments and submitted them through `InputManager.Current.ProcessInput`:

- left mouse down and up;
- mouse move;
- Enter key down and up; and
- a text composition containing `probe`.

The probe assigned the button as each event's `Source`. It recorded routed handlers with
`handledEventsToo`, the button's `Click` event, focus and capture state, `Mouse.DirectlyOver`, the
positions reported by the mouse event arguments, mouse-button state, keyboard modifiers, and the
observed order. The probe file was removed after the run; only these findings remain.

Command:

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj `
  --no-restore `
  --filter FullyQualifiedName~WpfRawInputExperimentTests `
  --logger "console;verbosity=detailed" `
  --nologo
```

## Results

| Cell | Result | Evidence |
| --- | --- | --- |
| Routed delivery | Pass | One down, up, move, key-down, key-up, and text event reached the assigned source. |
| Hit target | Partial | `OriginalSource` was the button only because the probe assigned `Source`; `Mouse.DirectlyOver` remained false. |
| Click state change | Pass | The button raised one `Click` event and gained keyboard focus. |
| Requested coordinates | Fail | Both pointer events reported the physical cursor position relative to the button (`-186.4,-209.6` in the recorded run). Public constructors provide no synthetic position field. |
| Mouse-button state | Fail | The mouse-down handler reported `ButtonState=Released`; the public argument reflects the physical mouse device. |
| Requested modifiers | Fail | The key handler reported `Keyboard.Modifiers=None`; public key arguments cannot inject requested modifier state. |
| Capture | Partial | Capture was false after the sequence. The public arguments provide no way to reproduce an intermediate requested capture state. |
| Order | Fail | The observed order was `mouse-down, mouse-up, mouse-move, click, key-down, key-up, text`; the semantic click occurred after the later move. |
| Key and text target | Pass for this source-assigned case | Key-down, key-up, and text each reached the button. |

Pointer coordinates varied with the machine's physical cursor position. Their exact recorded values
are evidence of the mismatch, not stable expected values.

## Decision

The probe fails four minimum cells: coordinates, mouse-button state, modifiers, and semantic event
order. Assigning `Source` can force delivery, but it does not turn public WPF input arguments into
an independent raw input device. Shipping this path as `raw` would misrepresent physical state.

M13 therefore keeps `CapabilitiesDto.Tools["input-raw"]` false. A raw request fails with
`unsupported-capability` before request-shape validation. The WPF agent ships the separate
`routed` mechanism and documents its limits: it raises public routed events, performs agent-side
hit testing, and does not claim OS-input equivalence.

Future work may reconsider raw input if a public API can inject coordinates, button state, and
modifiers coherently through WPF's input pipeline. Win32 `SendInput` is outside this proof and would
require its own safety, targeting, DPI, desktop-session, and test design.
