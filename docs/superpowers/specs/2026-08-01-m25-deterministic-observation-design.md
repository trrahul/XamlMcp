# M25 Deterministic Observation Design

## Scope

M25 adds deterministic waiting and screenshot node maps to Avalonia and WPF, plus coordinate hit-testing to Avalonia, WPF, WinUI, and MAUI. It extends protocol v2 without compatibility aliases. WinUI and MAUI advertise waiting and screenshot maps as unavailable and reject those direct calls with `unsupported-capability`.

The implementation follows FD3 and FD7 in `docs/specs/2026-08-01-feature-program.md` and the M25 milestone in `docs/roadmap.md`.

## Protocol

Add two methods:

- `waitFor` exposed through MCP as `wait-for`.
- `hitTest` exposed through MCP as `hit-test`.

Add these capability keys:

- `wait-for`
- `hit-test`
- `screenshot.nodeMap`

### Waiting

`WaitForRequest` contains:

- `TargetDto Target`
- `WaitCondition Condition`: `exists`, `notExists`, `visible`, `enabled`, `focused`, or `property`
- optional `WaitPropertyPredicateDto Property`
- `int TimeoutMs`, default 5,000 and capped at 30,000
- `int PollIntervalMs`, default 50 and constrained to 10–1,000

`WaitPropertyPredicateDto` contains `owner`, `name`, `operator`, and `ValueDto value`. Operators are `equals`, `notEquals`, and `contains`. `contains` compares the invariant display text and accepts only string-like values. The `property` condition requires the predicate; every other condition rejects it.

Each probe returns `WaitObservedStateDto`: whether a node exists, visible/enabled/focused values when available, the current property value when requested, total matches, and up to eight closest candidates. Successful positive conditions return `{ satisfied: true, reference, observed }`. Successful `notExists` returns the same shape with `reference: null`.

Timeout raises `outcome-indeterminate` with `WaitTimeoutDetailsDto`, containing `timeoutMs`, `pollCount`, and the final observed state. Cancellation raises normal operation cancellation. Invalid conditions and predicates return `invalid-query`; unsupported properties return `unsupported-capability`.

The target may be absent during waiting. A probe therefore uses non-throwing locator matching: zero matches produces `exists: false`, one match produces a reference, and several matches preserve M24 ambiguity candidates. Positive conditions do not silently choose among several matches. `notExists` is satisfied only by zero matches; ambiguity remains unsatisfied and appears in timeout details.

The coordinator waits outside the UI thread. Every probe enters the framework dispatcher independently, reads one coherent state, exits, and then delays. Timeout and cancellation include dispatcher queue time.

### Hit testing

`HitTestRequest` contains an optional root `TargetDto` and finite logical `x` and `y`. Omitting the root requires exactly one application root. No roots returns `invalid-query`; several roots return `ambiguous-target` with bounded root candidates.

`HitTestResult` contains one fresh `snapshotId`, the root's `scaling`, and an ordered `entries` list. Each `VisualMapEntryDto` contains a `NodeRef`, type, optional name, and a `RectDto` in root-logical coordinates.

The stack is deepest-first and ends at the selected root. Coordinates outside the root return an empty list. Avalonia and WPF use native visual hit-testing and parent walks. WinUI and MAUI follow Ailoha 0.2.4's proven fallback: enumerate bounded visual descendants whose root-relative bounds contain the point, then order by depth and area. The call reads state only and returns no change digest. One call creates exactly one snapshot, and every entry uses it.

### Screenshot node maps

`ScreenshotRequest` gains `includeNodeMap`, default `false`. `ScreenshotResult` gains optional `snapshotId`, `nodeMap`, and `gaps`. Existing callers that omit the option still receive the PNG and dimensions; the MCP metadata block includes the new fields only when present.

When `includeNodeMap` is true, capture resolves one root, begins one snapshot, records each mapped visual, renders the PNG, and returns both products. Entries use root-logical clipped bounds and front-to-back order. The traversal includes visible visual descendants even when they are occluded or cannot receive input.

`CaptureGapDto` contains an optional reference, bounds when known, and a typed reason: `native-surface`, `untransformable`, or `unrenderable`. Native-host visuals produce a gap because software rendering cannot reproduce their content. A gap never discards a successfully rendered PNG or the remaining map.

Hit testing and node-map capture share framework coordinate helpers for root resolution, scale, transforms, clipping, names, and reference recording. Their traversals remain separate.

## Components

`XamlMcp.Protocol` owns the DTOs and wire names. `XamlMcp.Agent.Hosting` owns the timeout coordinator and framework-neutral observed-state comparison. Avalonia and WPF each own:

- a wait probe that reads framework state and properties;
- a coordinate service that resolves roots and builds hit stacks;
- a node-map collector used by the screenshot service.

The endpoint owns dispatcher boundaries and capability advertisement. WinUI and MAUI add coordinate services but keep waiting and screenshot maps disabled. The MCP server remains a thin typed forwarder.

## Bounds and failure behavior

- Wait timeout: 1–30,000 ms.
- Poll interval: 10–1,000 ms and no greater than the timeout.
- Hit-test and node-map traversal: at most 10,000 unique nodes.
- Ambiguity and closest-candidate payloads: at most eight entries with M24 string bounds.
- Coordinates and bounds must be finite.
- Screenshot byte and pixel ceilings remain unchanged.
- Unsupported WinUI/MAUI wait or screenshot-map calls return `unsupported-capability`; they never return empty success values.

## Verification

Protocol and MCP tests prove schemas, forwarding, image-plus-map metadata, and structured timeouts. Headless Avalonia and STA WPF tests prove async satisfaction, deterministic timeout state, property predicates, ordered hit stacks, single-snapshot references, node-map round trips, and partial native-host capture. WinUI and MAUI endpoint tests prove Ailoha-style bounded geometry hit-testing. Live MCP tests use mapped references for `props` and `action` without `tree` or `search`.

The milestone closes only after the default Avalonia line, Avalonia 12.1.0, WPF, WinUI, and both MAUI targets pass; WinUI and MAUI tests assert typed capability gaps.
