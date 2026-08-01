# M26 Binding Diagnostics Review Fixes Design

**Date:** 2026-08-01
**Scope:** Correct the five actionable findings from the final M26 code review without adding WinUI or MAUI binding diagnostics.

## Contract normalization

All adapters emit the stable protocol vocabulary from the approved M26 design. Binding kinds are
`binding`, `multi-binding`, `priority-binding`, `template-binding`, or `unknown`. Unknown framework
statuses map to `unknown`; framework enum names and runtime type names remain supporting evidence,
not normalized fields.

## Complete and honest projections

WPF composite parents expose public declaration facts, including a `MultiBinding` converter and
mode. Facts without one meaningful parent value receive binding-level gaps. Child gaps contribute to
the result-level gap list. Avalonia reports a child-detail gap for composite expressions whose public
surface cannot enumerate children and does not treat a non-path framework description as a path.

When DataContext diagnostics do not apply to the target type, the result uses the stable `unknown`
origin, adds a `dataContext` gap, and sets `Degraded`.

## Safe, bounded inspection

Avalonia encodes the value already captured by the binding expression compatibility reader. It does
not invoke the target property getter a second time.

Binding paths, framework descriptions, and error messages use a shared surrogate-safe text bound.
Each result caps binding rows and validation errors. Truncation adds an explicit gap so clients can
distinguish a complete result from a bounded one. Framework `ToString()` calls remain exception-safe.

## Tests and verification

Focused tests cover stable kinds, unknown status fallback, WPF composite facts and gaps, Avalonia
captured-value use and composite degradation, unsupported DataContext degradation, and bounded hostile
text/error collections. Each regression test must fail against the reviewed implementation before
production code changes. Verification runs only the Avalonia and WPF binding-diagnostics test filters;
no full solution build or unrelated test suite is required.

## Non-goals

- Do not enable binding diagnostics for WinUI or MAUI.
- Do not use private framework fields or non-public reflection.
- Do not add request pagination or redesign the protocol DTOs.
