# Design stress-test findings — verified API facts and required amendments

**Date:** 2026-07-16
**Status:** **Historical audit — superseded.** All amendments here (and later review rounds) are
folded into [the design doc](2026-07-11-avalonia-ai-inspector-design.md), which is authoritative
wherever the two differ (e.g. dispatch-timeout semantics, `action` command slots, the Protocol
reference in the dependency claim). The *API facts* recorded here remain valid ground truth.
**Ground truth:** local clones under `_reference/` — `Avalonia-11` (release/11.3.9), `Avalonia` (master, 12.1 line), `mcp-csharp-sdk`. All file references below are to those clones.

---

## F1. Avalonia ships patched reference assemblies — compile-time and runtime API surfaces differ

This fact underlies findings F2 and F3 and must be a named concept in the design.

`nukebuild/RefAssemblyGenerator.cs` rewrites the `ref/` assemblies packed into every Avalonia NuGet package:

- Every member of a type marked `[PrivateApi]` becomes `internal` (methods, property accessors, fields, nested types).
- Every member of **any interface whose name ends in `Impl`** becomes `internal` (`ITopLevelImpl`, `IWindowImpl`, …), regardless of attributes.
- `[PrivateApi]` / `[NotClientImplementable]` types get an injected internal abstract member, making them unimplementable by external code.
- `[Unstable]` members get `[Obsolete]` — a compile **warning** (suppressible), not an error.

The `lib/` (runtime) assemblies are untouched: all of these members are `public` at runtime.

**Consequences:**

- "Is it public in the source?" is the wrong question for this project. The operative questions are: *does it compile against the package* (ref assembly), and *is it invokable at runtime* (lib assembly).
- Anything public-in-lib but hidden-in-ref is reachable via reflection with **low fragility** — these are real public members at runtime, not internals, so no `InternalsVisibleTo` or access checks are involved. Fragility is limited to signature drift across Avalonia versions.
- **Amendment:** add a `Compat` shim layer to §5 (cached reflection delegates, built per detected Avalonia version, feeding the capability flags in `GetCapabilities`). It is the project's only genuinely novel component and needs its own test story: shim-resolution tests against both Avalonia 11.x and 12.x under headless.

## F2. Input synthesis (§8.3): the headless raw-event technique does not compile against the package — three viable mechanisms

The design's claim that headless-style raw input injection is directly replicable is wrong at compile time:

- `RawPointerEventArgs`, `RawKeyEventArgs`, `RawTextInputEventArgs`, `RawInputEventArgs` are all `[PrivateApi]` (`src/Avalonia.Base/Input/Raw/*.cs`) → constructors hidden in ref assemblies.
- `ITopLevelImpl.Input` is hidden (interface name ends in `Impl`).
- The headless extensions bottom out in `internal interface IHeadlessWindow` — unreachable from any external assembly.
- The `IInputRoot` needed by every raw-event constructor differs by version (see F6).

**Mechanism A — routed-event injection (recommended primary for `input`).** Fully compilable:

- Hit-test the target point: `InputExtensions.InputHitTest(this IInputElement, Point, …)` — public, stable (`Avalonia-11/src/Avalonia.Base/Input/InputExtensions.cs:45`).
- Construct events: `PointerEventArgs` / `PointerPressedEventArgs` / `PointerReleasedEventArgs` public constructors. In 11.x they are `[Unstable]` → `Obsolete` warning, suppress with `#pragma warning disable CS0618` (`Avalonia-11/src/Avalonia.Base/Input/PointerEventArgs.cs:17,163,183`). In 12.x the annotation is removed; they are plain public.
- `Pointer` is public with a public constructor (`Pointer(int id, PointerType type, bool isPrimary)`); `KeyEventArgs`/`TextInputEventArgs` are ordinary routed-event args.
- Dispatch: `target.RaiseEvent(e)` on the hit element, on the UI thread.

Semantics to encode in the implementation: this bypasses `InputManager`, gesture recognizers, and pointer-capture bookkeeping. A click is press+release raised on the same element; hover state, drag sequences, and gesture-based controls need explicit event sequences (enter/move/leave) and won't perfectly match OS input.

**Mechanism B — raw-event injection via the Compat shim (fallback for what A can't express).** Everything is public at runtime: construct raw event args and invoke `topLevel.PlatformImpl.Input?.Invoke(args)` through cached reflection delegates. Input root per version:

- 11.x: `TopLevel` itself implements `IInputRoot` publicly (`Avalonia-11/src/Avalonia.Controls/TopLevel.cs:41`) — cast, no reflection.
- 12.x: the input root is the internal `PresentationSource`, exposed only through the internal `TopLevel.InputRoot` property — one true-internal reflection read.

Goes through the real input pipeline (hit-testing, gestures, capture) — highest fidelity, version-forked.

**Mechanism C — automation peers (recommended implementation of `action`).** `ControlAutomationPeer.CreatePeerForElement(control)` and the provider interfaces (`IInvokeProvider`, `IToggleProvider`, `IValueProvider`, `IRangeValueProvider`, `ISelectionItemProvider`, `IScrollProvider`, …) are public, stable, purpose-built for programmatic control interaction. This also resolves the previously undefined `InvokeAction` semantics: `action` = "resolve the control's automation peer, enumerate supported patterns, invoke the requested one". `GetCapabilities`/`props` can report each node's supported patterns.

**Amendment:** rewrite §8.3 to specify A as primary `input`, C as `action`, B as capability-flagged fallback (drag/wheel/hover fidelity). `input` tool results should state which mechanism executed.

## F3. `styles` tool (§7): applied-style cascade requires the Compat shim; per-property source does not

- `GetDiagnostic(this AvaloniaObject, AvaloniaProperty)` → `AvaloniaPropertyValue { Property, Value, Priority, Diagnostic, IsOverriddenCurrentValue }` is fully public in Avalonia.Base, no attributes (`src/Avalonia.Base/Diagnostics/AvaloniaObjectExtensions.cs`). §8.2's plan for property source reporting works as designed.
- The applied-cascade API — `GetValueStoreDiagnostic()` → `ValueStoreDiagnostic.AppliedFrames` → `IValueFrameDiagnostic { Source, Type, IsActive, Priority, Values }` — is `[PrivateApi]`, so it is compile-hidden (F1) but public at runtime. Frame `Source` is the actual `Style`/`ControlTheme` instance; `Style.Selector`, `ControlTheme.TargetType`, `Setter.Property/Value` are all plain public, so once a frame is obtained via the shim, selector text and setters are read without reflection.
- Property enumeration: `AvaloniaPropertyRegistry.Instance.GetRegistered(obj)` is public and stable but returns non-attached properties only; attached properties require the separate `GetRegisteredAttached(Type)` call (walk the type chain).

**Amendment:** §8.2 gains the `GetRegisteredAttached` requirement. `styles` is specified as: full applied-frame cascade via the Compat shim, degrading to per-property `BindingPriority` from `GetDiagnostic` (plus enumerating reachable `Styles` collections) when the shim reports unavailable — with the degradation visible in the tool result.

## F4. Dev-gating (§9): `#if DEBUG` in the agent package is non-functional

`#if DEBUG` evaluates when *the package* is compiled, not when the consumer's app is. As designed, a Release build of a user's app ships a fully active inspector.

Working options (compose 1 + 2):

1. **Caller-site compile-out:** a `void AttachAiInspector(this Application app)` entry point marked `[Conditional("DEBUG")]` — the call is removed by the *consumer's* Release compilation. `[Conditional]` requires `void`, so the fluent `AppBuilder`-returning overload cannot be conditional.
2. **Runtime gate:** the fluent `AppBuilder.AttachAiInspector()` overload no-ops unless `AVALONIA_AI_INSPECTOR=1` is set in the environment (opt-in at launch, e.g. set by the MCP server's docs/instructions or the developer's launch profile).

**Amendment:** §9 specifies both entry points with these exact semantics, and the README documents that the fluent overload is environment-gated by design.

## F5. Pipe security (§4/§9): protection is asymmetric on .NET 8 — the token is mandatory, not defense-in-depth

- Windows: `PipeOptions.CurrentUserOnly` yields a real ACL (current user, full control). `PipeSecurity`/`NamedPipeServerStreamAcl` are Windows-only APIs.
- Linux/macOS: `NamedPipeServerStream` is a Unix domain socket at `/tmp/CoreFxPipe_<pipeName>`. On .NET 8 the socket file's mode follows the process umask (commonly world-visible); `CurrentUserOnly` enforces only a connect-time peer-UID check. The filesystem gap is closed (chmod 0600) only in .NET 11+.

**Amendments to §9:**

- Every RPC connection authenticates with the per-launch token before any other method is dispatched; unauthenticated calls receive a typed error and the connection is closed. This holds on all platforms.
- The discovery directory/file is created with owner-only permissions on Unix (`UnixFileMode.UserRead | UserWrite` / 0700 directory).
- Still pass `PipeOptions.CurrentUserOnly` everywhere; treat it as best-effort hardening.

## F6. Version targeting (§5.2): support Avalonia 11.3+ and 12.x; agent targets net8.0, MCP server net10.0

Avalonia 12 is current (12.1 line; 12.0 shipped). Differences that affect this project, to be absorbed by the Compat shim and capability flags:

- Input root: `TopLevel : IInputRoot` in 11.x; internal `PresentationSource` via internal `TopLevel.InputRoot` in 12.x (F2-B).
- Pointer-event constructors: `[Unstable]`/`Obsolete`-warning in 11.x; clean public in 12.x (F2-A).
- Avalonia 12 drops netstandard2.0 and .NET Framework; real Avalonia 11 desktop apps are net6.0+ in practice.

**Amendments:**

- Agent targets `net8.0` only — the floor is set by reach into consumer apps (net8 is the oldest in-support LTS and matches Avalonia 12's own minimum; net8 libraries are consumable by net10 apps). netstandard2.0 and net6.0 buy no supported consumers.
- MCP server targets `net10.0` (current LTS; standalone exe, no reach constraint).
- One agent package supports both Avalonia major lines; the shim probes the loaded Avalonia version at attach and `GetCapabilities` reports per-tool availability.
- CI/test matrix runs the headless suite against both an 11.3.x and a 12.x Avalonia reference.

## F7. Agent-side dependency posture (§3/§5.2): do not ship StreamJsonRpc inside user apps

StreamJsonRpc (current stable 2.25.x) hard-depends on Newtonsoft.Json 13.x, System.Text.Json ≥ 8.0.6, MessagePack 2.5.x, Nerdbank.MessagePack, Microsoft.VisualStudio.Threading, and Nerdbank.Streams. Installed into an arbitrary user app, this creates version-unification pressure on Newtonsoft.Json and System.Text.Json specifically, plus meaningful dependency weight.

**Amendment:** the **agent** implements minimal JSON-RPC 2.0 framing (LSP-style `Content-Length` headers) directly over the pipe using System.Text.Json only — zero package dependencies beyond Avalonia on net8.0 (STJ is inbox). The **MCP server** is a standalone exe where dependencies don't leak; it may use StreamJsonRpc or the same minimal client. §4's "StreamJsonRpc (Nerdbank)" transport choice is replaced accordingly; the JSON-RPC 2.0 wire format itself is unchanged, preserving the push-event seam.

## F8. Screenshot (§8.4): `RenderTargetBitmap.Render(Visual)` works with documented limits

Public API, correct for live in-tree visuals, but it renders through the software `ImmediateRenderer` (a manual tree walk), not the compositor:

- GPU/native-interop content (OpenGL controls, native embeds) is not captured.
- Popups/overlays are separate `TopLevel`s and are excluded when rendering a window's content — capture them separately.
- Pass the visual's actual DPI/`RenderScaling` to the `RenderTargetBitmap` constructor; text on a fully transparent background renders poorly (fill a background first).
- The visual is rendered at local origin — a self-contained snapshot, not a screen-region crop.

The headless `CaptureRenderedFrame` path mentioned in §8.4 is not applicable to live windows (headless-only surface); remove it. **Amendment:** §8.4 specifies the `RenderTargetBitmap` path with the above caveats surfaced in the tool description, and `screenshot` results note when a captured node contained non-capturable (GPU) content if detectable.

## F9. Node identity (§6): the `ConditionalWeakTable` needs a weak reverse index

A `ConditionalWeakTable` keyed on the node provides object→id without rooting (its value must be a reference type — `ConditionalWeakTable<AvaloniaObject, int>` is CS0452; box the id in a small holder class), but every node-scoped RPC resolves id→object. **Amendment:** the snapshot holds a companion `Dictionary<int, WeakReference<AvaloniaObject>>`; node-scoped requests carry `{ snapshotId, nodeId }` so a stale snapshot is mechanically rejectable (`stale-snapshot`), and a dead `WeakReference` produces the typed `stale-node` error. No strong references to tree nodes are held between calls.

## F10. Responsiveness (§4): UI-thread dispatch needs timeouts

All operations marshal through `Dispatcher.UIThread.InvokeAsync`; a busy or deadlocked UI thread would hang every MCP tool call indefinitely. **Amendment:** the agent wraps each dispatch with a timeout (default ~5 s, screenshot/input possibly higher) and returns a typed `app-unresponsive` error on expiry. The RPC connection itself stays healthy — the pipe layer never blocks on the UI thread.

## F11. Discovery (§4): guard against pid reuse

A dead app's discovery file can point at a recycled pid owned by an unrelated process. **Amendment:** the discovery file also stores the process start time; `list-apps` prunes entries whose pid is dead *or* whose live process start time does not match. The token handshake already prevents mis-attachment; this keeps `list-apps` output truthful.

---

## Summary of design-doc amendments

| Section | Change |
|---|---|
| §3 / §4 | Agent-side transport: minimal STJ-based JSON-RPC framing instead of StreamJsonRpc (F7) |
| §5 | New component: `Compat` shim layer with per-version probing + capability flags (F1) |
| §5.2 | Agent targets `net8.0`, MCP server `net10.0`; supports Avalonia 11.3+ and 12.x (F6) |
| §6 | Weak reverse index + stale-id semantics (F9) |
| §7 | `action` defined as automation-peer pattern invocation (F2-C) |
| §8.2 | Add `GetRegisteredAttached`; `GetDiagnostic` confirmed as designed (F3) |
| §8.3 | Rewritten: routed-event injection primary, automation peers for `action`, raw-event shim fallback (F2) |
| §8.4 | `RenderTargetBitmap` only; caveats documented; drop headless capture path (F8) |
| §9 | Dev-gating via `[Conditional("DEBUG")]` void overload + env-var-gated fluent overload (F4); token mandatory on every connection; Unix file permissions (F5) |
| §11 | Test matrix across Avalonia 11.x and 12.x; shim-resolution tests (F1, F6) |
| §4 | Per-call UI-thread timeout with typed error (F10); discovery stores process start time (F11) |
