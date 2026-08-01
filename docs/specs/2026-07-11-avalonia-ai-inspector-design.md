# AvaloniaAiInspector — Design

**Date:** 2026-07-11 (amended 2026-07-16 per [stress-test findings](2026-07-16-stress-test-findings.md))
**Status:** Approved design, pending implementation plan

## 1. Problem & goal

Avalonia's F12 DevTools (`Avalonia.Diagnostics`) is free and open source, but AI-driven
inspection of a running Avalonia app is only offered through **Avalonia Accelerate** — the
commercial `AvaloniaUI.DiagnosticsSupport` pipe protocol, the `DeveloperTools.exe` inspector,
and its MCP server. That requires a paid subscription.

**Goal:** a free, reusable, license-clean equivalent that gives an AI assistant the same
inspection powers over *any Avalonia app the developer builds* — the visual/logical tree,
property read/write, styles, resources, screenshots, synthesized input, and command invocation —
using only open-source Avalonia APIs.

**Scope:** same-machine, developer-instrumented **desktop** apps running **net8.0 or later** on
Avalonia **11.3+ or 12.x**. Out of reach by construction: apps pinned to net6/net7 (out-of-support
TFMs the agent does not target), browser/mobile lifetimes, and remote or device processes. This is
a deliberate trade against the paid tool's broader reach, not an accident of implementation.

## 2. Non-goals

- Not inspecting apps the developer cannot recompile. Attaching to an arbitrary running Avalonia
  process without cooperation would require either the proprietary Accelerate pipe or fragile CLR
  injection. Out of scope.
- Not reimplementing or interoperating with the proprietary `AvaloniaUI.DiagnosticsProtocol`
  wire format.
- Not a replacement for `decriptor/AvaloniaUI.MCP` (a docs/codegen MCP). This project is runtime
  inspection only; the two are complementary.
- No permanent mutation of the target beyond what the tools explicitly do (set-prop, input,
  pseudo-class, action).

## 3. Approach

A **cooperative in-process agent** plus a **separate MCP server**, both owned by us:

- **`AvaloniaAiInspector.Agent`** — a NuGet package added to any Avalonia app with one line,
  `.AttachAiInspector()`, alongside the app's existing builder configuration. It runs inside the
  app process, reads and mutates the live UI through Avalonia's public API, and serves those
  operations over a named pipe. It carries **zero third-party dependencies** — it references only
  Avalonia and our own `Protocol` assembly; the JSON-RPC layer is hand-rolled over inbox
  `System.Text.Json` so nothing foreign leaks into user apps.
- **`AvaloniaAiInspector.Mcp`** — a stdio MCP server (C#, `ModelContextProtocol` SDK) launched by
  the AI client. It discovers running instrumented apps, connects to an agent's pipe, and exposes
  the tool surface to the assistant.

This was chosen over reverse-engineering the paid pipe (brittle, undocumented, circumvents
Accelerate licensing) and over forking `Avalonia.Diagnostics` (internal, UI-coupled code). Per-app
integration cost is one package + one line — identical to the paid option — while remaining free,
robust across Avalonia versions, and fully ours.

### 3.1 The ref/lib split — the central API-access fact

Avalonia's NuGet packages ship **patched reference assemblies** (`nukebuild/RefAssemblyGenerator.cs`):
in `ref/`, every member of a `[PrivateApi]` type and of any `*Impl`-named interface is rewritten to
`internal`, and `[Unstable]` members gain `[Obsolete]` (a suppressible warning). The `lib/` runtime
assemblies are untouched — those members are **public at runtime**.

Design consequence: the diagnostics surface splits into three tiers, and every capability below is
tagged with its tier:

- **Tier P (public):** compiles against the package. Preferred everywhere it suffices.
- **Tier U (unstable-public):** compiles with an `Obsolete`-warning suppression. Acceptable with a
  version-compat note.
- **Tier S (shim):** hidden in `ref/` but public in `lib/` — accessed via the `Compat` shim
  (§5.3) using cached reflection delegates. Low fragility (real public members at runtime, no
  access checks), but signatures are re-verified per Avalonia version and gated by capability flags.

## 4. Architecture & data flow

```
AI client ──stdio(MCP)──► AvaloniaAiInspector.Mcp ──named pipe (JSON-RPC 2.0)──► Agent (in target app)
                                 │                                                     │
                          reads discovery files                              Dispatcher.UIThread
                          %LOCALAPPDATA%\AvaloniaAiInspector\                 walks VisualTree / LogicalTree
                                instances\<pid>.json                          reads/writes AvaloniaProperties
                                                                             renders bitmaps, synthesizes input
```

- **Transport:** named pipe carrying **JSON-RPC 2.0** with LSP-style `Content-Length` framing.
  The agent implements this directly on `System.Text.Json` (no StreamJsonRpc — its dependency
  tree of Newtonsoft.Json, MessagePack, and VS.Threading would be injected into every consumer
  app and create version-unification pressure). The MCP server side may use any client it likes;
  the wire format is plain JSON-RPC 2.0 either way, and its bidirectional nature keeps a clean
  seam for server→client push events (tree-changed, log tail) in a later version. Named pipe
  chosen over localhost HTTP to avoid TCP port binding (no Windows Firewall prompt when attaching
  to many apps) and to get what OS-level protection is available (§9).
- **Framing limits** — the frame reader runs inside the target app, so it is hardened:
  pre-authentication frames are capped small (8 KB) with a short read deadline, enough for the
  handshake only; post-auth requests are capped (default 1 MB); responses are bounded per tool
  (screenshots/assets have explicit size caps and return a typed `too-large` error rather than an
  unbounded payload); one authenticated session at a time with a small pending-connection backlog;
  a malformed or oversized frame closes the connection. Malformed-frame handling is unit-tested
  (§11).
- **Pipe name** encodes the pid: `avalonia-ai-inspector.<pid>`.
- **Discovery:** on attach the agent writes
  `%LOCALAPPDATA%\AvaloniaAiInspector\instances\<pid>.json` containing
  `{ pid, processStartedUtc, pipeName, token, processName, mainWindowTitle, startedUtc, avaloniaVersion }`.
  The file is deleted on graceful shutdown. The MCP server's `list-apps` tool enumerates these
  files and prunes any whose pid is dead **or whose live process start time does not match
  `processStartedUtc`** (pid-reuse guard), then returns human-readable choices.
- **Threading:** every operation touching Avalonia objects is marshalled through
  `Dispatcher.UIThread.InvokeAsync` **with a per-call timeout** (default 5 s; screenshot and
  input sequences may use a higher one). The pipe/RPC layer runs on threadpool threads and never
  blocks on the UI thread, so the connection stays healthy even when the app hangs.
  **Operations are serialized** — one UI-touching operation in flight at a time; later requests
  queue behind it. A timed-out wait does **not** mean the queued work vanished: on expiry the
  agent calls `DispatcherOperation.Abort()`. If the abort succeeds (the operation never started),
  the typed error is `app-unresponsive` — nothing mutated. If the operation had already started,
  the typed error is `outcome-indeterminate` — the mutation may still apply after the timeout, and
  the assistant must re-query before trusting any state. No fire-and-forget dispatches exist.

## 5. Components

### 5.1 `AvaloniaAiInspector.Protocol`
Shared library referenced by both agent and MCP server. Holds the JSON-RPC **service interface**
and all DTOs (tree nodes, property info, style info, input specs, screenshot options, results,
typed errors). Single source of truth for the contract; no Avalonia dependency.

### 5.2 `AvaloniaAiInspector.Agent`
Targets **`net8.0`** — the floor is set by reach into consumer apps: net8 is the oldest in-support
LTS, matches Avalonia 12's own minimum, and net8 libraries are consumable by net10 apps.
(netstandard2.0/net6.0 would add no supported consumers.) Supports **Avalonia 11.3+ and 12.x**
from the one package. Responsibilities:

- Entry points, dev-gated (see §9):
  - `void AttachAiInspector(this Application app)` marked `[Conditional("DEBUG")]` — the call is
    compiled out of the **consumer's** Release builds (`[Conditional]` is why this overload must
    return void).
  - `AppBuilder AttachAiInspector(this AppBuilder builder)` for fluent chaining — cannot be
    `[Conditional]`, so it no-ops unless `AVALONIA_AI_INSPECTOR=1` is set at launch.
- Named-pipe server hosting the JSON-RPC service; mandatory per-launch token handshake; pipe
  hardening per §9; discovery-file lifecycle.
- The implementation of every RPC method against the live Avalonia tree (§6–§8).

### 5.3 `Compat` shim layer (inside Agent)
The project's one genuinely novel component: a small layer of cached reflection delegates over the
Tier-S surface (§3.1), built once at attach time against the **loaded** Avalonia version. Known
version forks it absorbs:

- Input root for raw events: in 11.x `TopLevel` itself publicly implements `IInputRoot` (direct
  cast); in 12.x the root is the internal `PresentationSource` reached through the internal
  `TopLevel.InputRoot` property (one true-internal reflection read).
- Pointer-event constructors: `[Unstable]` in 11.x, plain public in 12.x.
- Applied-style diagnostics types (`GetValueStoreDiagnostic`, `ValueStoreDiagnostic`,
  `IValueFrameDiagnostic`) — `[PrivateApi]`, so Tier S on both lines.

Every shim member resolves to either a working delegate or a cleared **capability flag**;
`GetCapabilities` reports per-tool availability, and tools degrade explicitly (§8) instead of
throwing `MissingMethodException` at call time.

### 5.4 `AvaloniaAiInspector.Mcp`
Targets **`net10.0`** (current LTS; standalone exe, no reach constraint). Stdio MCP server on the
official `ModelContextProtocol` SDK. Each MCP tool is a thin translation onto a single agent RPC
call, plus `list-apps`/`attach` which operate on discovery files. Holds the currently attached app
handle for the session.

One translation is **not** thin and is called out explicitly: the SDK's fallback for unrecognized
result types JSON-serializes them into a `TextContentBlock` — a screenshot returned as raw bytes
would reach the AI client as base64 *text*, not an image. The `screenshot` tool therefore returns
`ImageContentBlock` (`png`, `image/png`) plus a small text block with metadata (node, pixel size,
DPI, `renderChanged`-style caveats); `open-asset` does the same for image assets and falls back
to text/base64 blocks for other content types.

### 5.5 `samples/SampleApp`
A tiny Avalonia app wired with `.AttachAiInspector()` for manual and end-to-end testing.

### 5.6 `tests/AvaloniaAiInspector.Tests`
xUnit + `Avalonia.Headless` for the agent; contract/translation tests for the MCP server; one
loopback end-to-end test. Runs against **both** an Avalonia 11.3.x and a 12.x reference (§11).

## 6. Node identity model

Nodes are referenced by `{ snapshotId, nodeId }`. Two structures back it:

- `ConditionalWeakTable<AvaloniaObject, NodeIdBox>` for object→id, where `NodeIdBox` is a small
  class holding the `int` id (`ConditionalWeakTable` requires a reference-type value — a bare
  `int` is CS0452). Ids are stable per object without rooting it.
- a per-snapshot `Dictionary<int, WeakReference<AvaloniaObject>>` for id→object resolution.

No strong references to tree nodes are held between calls. Each snapshot-producing call — `tree`,
`search`, or an interaction tool that returned a scoped snapshot (§8.5) — carries a monotonically
increasing `snapshotId` in its response, and **every node-scoped request passes `snapshotId`
back** alongside `nodeId`. Because per-object ids are stable, a bare `nodeId` from an old snapshot
would be indistinguishable from a current one — the explicit `snapshotId` is what makes staleness
*enforceable*, not just documented:

- `snapshotId` ≠ the agent's current snapshot → typed `stale-snapshot` error (re-query).
- current snapshot but dead `WeakReference` → typed `stale-node` error (re-query).

Amendment A10 supersedes these two resolution bullets with a bounded four-snapshot window and
framework-specific live-node validation.

Operations are serialized (§4), so "current snapshot" is unambiguous — a snapshot-producing call
and a node-scoped call cannot interleave. This matches the paid tool's documented "re-query to
refresh" behavior, with the check made mechanical.

## 7. RPC surface (agent) → MCP tools

The agent exposes these JSON-RPC methods; MCP tool names in parentheses. `ref` below is the
`{ snapshotId, nodeId }` pair from §6 — every node-scoped method takes it, and staleness is
checked before anything else.

| RPC method | MCP tool | Purpose |
|---|---|---|
| `GetCapabilities()` | (implicit in `list-apps`/`attach`) | product info, Avalonia version, per-tool capability flags (§5.3) |
| `GetTree(scope, rootRef?, depth?)` | `tree` | visual or logical tree; node id, type, name, key props, child count |
| `Search(query)` | `search` | find nodes by a defined query subset: type, name, style class, pseudo-class, text content — combinable, **not** full Avalonia selector syntax (parser and matcher are true-internal; see §8.1) |
| `GetAncestors(ref)` | `ancestors` | ancestor chain of a node |
| `GetProps(ref, filter?)` | `props` | properties: owner type + name, type, value (§7.1), **source/priority**, read-only flag |
| `SetProp(ref, owner?, name, value, observe?)` | `set-prop` | set with type conversion, or **clear** a local value to restore style precedence (§7.1); returns effective value + new source + change digest (§8.5) |
| `GetStyles(ref)` | `styles` | applied style selectors, setters, active state (§8.2) |
| `GetResources(ref? / scope)` | `resources` | resolved resources at app or node scope |
| `SetPseudoClass(ref, name, on, observe?)` | `pseudo-class` | toggle `:pointerover`, `:pressed`, etc.; returns change digest (§8.5) |
| `Screenshot(ref?, options)` | `screenshot` | render a node or window to PNG (`byte[]`, size-capped §4) (§8.4) |
| `Input(ref?, spec, observe?)` | `input` | synthesized pointer/key input; returns change digest + optional scoped snapshot (§8.5) |
| `InvokeAction(ref, pattern, args?, observe?)` | `action` | invoke an automation-peer pattern **or the node's bound `ICommand`** (§8.3, mechanism C); returns change digest + optional scoped snapshot (§8.5) |
| `GetAssets()` / `OpenAsset(key)` | `assets` / `open-asset` | enumerate and read embedded/AvaloniaResource assets (size-capped §4) |

`list-apps` and `attach` are MCP-server-side, backed by discovery files (§4).

### 7.1 Value wire contract

Avalonia property, setter, and resource values include brushes, bindings, templates, controls,
collections, and cyclic object graphs — none of which can cross a generic `System.Text.Json`
boundary as arbitrary `object`s, and the `Protocol` library deliberately has no Avalonia types.
All values therefore cross the pipe as a bounded **`ValueDto`**:

- `kind`: `null | boolean | number | string | enum | color | brush | thickness | rect | point |
  binding | template | control-ref | collection | complex | unset`.
- `text`: the invariant-culture string form (via the property's `TypeConverter` /
  `ICollection`-aware summarization), truncated at a fixed cap with a `truncated` flag.
- `typeName`: the runtime type's short name + assembly-qualified name on request.
- `summary` for non-scalar kinds: e.g. a brush's color/opacity, a collection's count and first
  items, a control's type + name (as a `control-ref` that can be resolved to a node via `search`).
- Cycles never occur because `ValueDto` is depth-1 by construction — nested objects become
  summaries, not graphs.

**Property identity** is `{ ownerType, name }`, not name alone — `Grid.Row` and a hypothetical
`MyControl.Row` must not collide, and attached properties are only addressable this way.

**Mutation codec (`set-prop`):** input is the `text` form; the agent converts using the target
`AvaloniaProperty.PropertyType`'s `TypeConverter` (plus Avalonia's own parsers for `Brush`,
`Thickness`, `Color`, etc. — all public `Parse` methods). Kinds without a defined codec
(`binding`, `template`, `control-ref`, `complex`) are read-only; attempting to set one returns a
typed `not-settable` error naming the kind. `value = null` with `kind: unset` performs
`ClearValue`, removing the local value so style/inherited precedence is restored — without this,
a set-prop experiment permanently pins a local value over the app's styles.

## 8. Key implementations

Each capability is tagged with its API tier from §3.1.

### 8.1 Tree walking and search — Tier P
Visual tree via `Visual.GetVisualChildren()`; logical tree via `ILogical.LogicalChildren`. Roots
are the `TopLevel`s from the app lifetime **plus the open entries of the popup registry (§8.5)** —
without the registry, `PopupRoot`s and overlay-hosted popups are invisible to tree walking. Each
node reports type, `Name`/`x:Name`, and a small set of identifying properties; children are lazily
expandable via `rootRef`/`depth`.

**Bounded responses:** `tree` takes `maxNodes` (default 500) alongside `depth`; when the cap
truncates, the response carries `truncated: true` and per-node `childCount` so the assistant can
descend selectively via `rootRef`. `search` takes `maxResults` (default 50) + `offset`, and always
returns `totalMatches`. Wide trees degrade into paging — they never hit the transport's
`too-large` wall.

`search` implements its own matching over the walked tree for a defined query subset — type
(exact/substring), `Name`, style classes, pseudo-classes, and text content — because Avalonia's
selector machinery is **true-internal** (`SelectorParser` is an internal class in Avalonia.Markup;
`Selector.Match` is internal in Avalonia.Base): not the ref/lib case, so not shim-reachable
without genuine internal reflection. Full CSS-like selector syntax is out of scope; the subset
covers what an assistant actually queries by.

### 8.2 Properties and styles
- **Enumeration — Tier P:** the union of `AvaloniaPropertyRegistry.Instance.GetRegistered(obj)`
  and `GetRegisteredAttached(obj.GetType())`, deduplicated — the former alone misses attached
  properties (`Grid.Row`, `DockPanel.Dock`, …). Both methods already walk the base-type chain
  internally; each is called **once**, not per ancestor type.
- **Read with source — Tier P:** `GetValue` plus `GetDiagnostic(prop)` →
  `AvaloniaPropertyValue { Value, Priority, IsOverriddenCurrentValue }` (fully public in
  Avalonia.Base), matching what F12 shows. `SetProp` applies Avalonia type conversion and reports
  the resulting effective value and whether a local value now overrides a style.
- **Applied-style cascade — Tier S:** `GetValueStoreDiagnostic().AppliedFrames` via the Compat
  shim; each frame's `Source` is the actual `Style`/`ControlTheme`, from which selector text and
  setters are read through plain public members (`Style.Selector`, `Setter.Property/Value`).
  **Degradation:** if the shim reports unavailable, `styles` falls back to per-property
  `BindingPriority` from `GetDiagnostic` plus enumerating reachable `Styles` collections, and the
  tool result says so explicitly.
- **Pseudo-classes — Tier P, with a naming hazard:** the guard-free explicit `IPseudoClasses`
  implementation on `Classes` (the same route F12 uses), called **directly** via
  `((IPseudoClasses)control.Classes).Add/Remove`. The `Set` extension method's holder class is
  spelled `PseudolassesExtensions` (sic) on the 11.x line and was renamed
  `PseudoClassesExtensions` on 12.x
  (`_reference/Avalonia-11/src/Avalonia.Base/Controls/PseudoClassesExtensions.cs:5` vs. master) —
  a compiled call to the extension binds to the holder class name and throws
  `TypeLoadException` on the other line, so the extension must not be used.

### 8.3 Input synthesis and actions — three mechanisms
The headless raw-event technique is **not** directly compilable (raw event args are `[PrivateApi]`;
`ITopLevelImpl.Input` is `*Impl`-hidden; `IHeadlessWindow` is internal), so:

- **Mechanism A — routed-event injection (Tier U/P) — primary for `input`.** Hit-test the target
  point with the public `InputExtensions.InputHitTest`, construct `PointerPressedEventArgs` /
  `PointerReleasedEventArgs` / `PointerEventArgs` / key & text event args (public constructors;
  `[Unstable]`-warning in 11.x, clean in 12.x; `Pointer` is public), and `RaiseEvent` on the hit
  element on the UI thread. Bypasses `InputManager`, gesture recognizers, and capture bookkeeping —
  clicks are press+release on the same element; hover/drag need explicit enter/move/leave
  sequences and won't perfectly match OS input.
- **Mechanism B — raw-event injection (Tier S) — capability-flagged fallback** for what A can't
  express faithfully (drag chains, wheel with gesture recognition, hover-dependent controls).
  Construct raw event args and invoke `topLevel.PlatformImpl.Input` through the Compat shim; input
  root per version as in §5.3. Goes through the real input pipeline — highest fidelity.
- **Mechanism C — automation peers + command invocation (Tier P) — the implementation of
  `action`.** `ControlAutomationPeer.CreatePeerForElement(control)` plus the public provider
  interfaces (`IInvokeProvider`, `IToggleProvider`, `IValueProvider`, `IRangeValueProvider`,
  `ISelectionItemProvider`, `IScrollProvider`, …). This *defines* `InvokeAction`: resolve the
  node's peer, enumerate supported patterns, invoke the requested one. One additional pattern,
  **`command`**, fulfils the §1 "command invocation" capability. Avalonia has no public common
  `ICommandSource` interface, and name-based reflection could pick an unrelated `Command` member —
  so command identity is explicit: a command slot is
  `{ ownerType, commandProperty, parameterProperty? }`, discovered by enumerating the node's
  registered `AvaloniaProperty`s whose `PropertyType` is assignable to `ICommand` (pairing
  `FooCommand`/`FooCommandParameter` by convention where present). `props` lists each node's
  command slots; the `action` request selects one (defaulting to the single slot when
  unambiguous, `ambiguous-command` typed error otherwise), checks `ICommand.CanExecute`, then
  `Execute`s — returning a typed `cannot-execute` error when `CanExecute` is false rather than
  silently skipping. `props`/`GetCapabilities` report each node's supported patterns, including
  its command slots.

`input` results state which mechanism executed, so the assistant can interpret fidelity.

### 8.4 Screenshots — Tier P with documented limits
`RenderTargetBitmap` + `control.Render(...)`, returning PNG bytes. It renders through the software
`ImmediateRenderer` (a manual tree walk), not the compositor, so:

- GPU/native-interop content (OpenGL controls, native embeds) is not captured.
- Popups/overlays are separate `TopLevel`s — excluded from a window render; captured separately.
- The visual's actual DPI/`RenderScaling` is passed to the `RenderTargetBitmap` constructor; text
  on a fully transparent background renders poorly, so a background fill option is provided.
- The visual renders at local origin — a self-contained snapshot, not a screen-region crop.

These caveats are surfaced in the MCP tool description. (The headless `CaptureRenderedFrame` path
is headless-only and does not apply to live windows.)

### 8.5 Interaction effect observation — Tier P

An AI drives the UI blind: after a click it must be told what happened, not left to re-query and
compare whole trees (expensive, id-invalidating, and blind to transient effects like popups).
Prior art: Playwright MCP echoes the *complete* page accessibility snapshot in every action
response — proof the AI needs post-action state in the same tool result, but too heavy for a
desktop visual tree. We return a **change digest** instead, with an opt-in scoped snapshot.

All mutating tools (`input`, `action`, `set-prop`, `pseudo-class`) accept an `observe` parameter
(on by default) and execute as: **fingerprint → dispatch → settle → fingerprint → diff**, entirely
in-process on the UI thread where it is nearly free.

- **Fingerprint:** one bounded walk over the app's `TopLevel`s capturing, per node: type,
  name, child identity, and a fixed set of effect-relevant properties (`IsVisible`, `IsEnabled`,
  `Bounds`, `Classes` incl. pseudo-classes, text-ish content), plus the set of open
  `TopLevel`s/popups. Optionally (per `observe` options) a per-window pixel hash from the §8.4
  render path.
- **Settle window:** a completed layout pass plus a quiet period (default 250 ms, configurable
  per call) before the second fingerprint — the same "wait until the UI settles" role that
  auto-waiting/assertion-polling plays in Playwright. The wait is **non-blocking**: the RPC task
  awaits a `DispatcherTimer`/posted continuation; the UI thread is never slept or spun, so the
  app keeps processing (that processing is exactly what we are observing).
- **Change digest** returned in the tool result: nodes added / removed (reported by path + type +
  name, never by stale ids), property and pseudo-class changes (`old → new`), windows/popups
  opened or closed, and `renderChanged` per window when pixel hashing was requested. The digest is
  size-capped (first N entries per category + total counts) so virtualized-list churn cannot
  flood the response; an `attribution` note reminds the assistant that changes are correlated by
  time window, not proven causality (a timer may fire during the settle window).
- **Scoped snapshot (opt-in):** `observe.snapshot = none | targetSubtree | window` returns a fresh
  depth-limited tree of the interacted region in the same response, carrying a **new
  `snapshotId`** under the §6 rules — one round-trip gives both "what changed" and "current state
  with usable node ids".

**Transient top-level discovery — the popup registry.** The desktop lifetime exposes `Windows`
only: `PopupRoot`s are separate top-levels it never lists, and overlay-hosted popups sit in the
**internal** `PopupOverlayLayer` (distinct from the public `OverlayLayer`), so neither endpoint
enumeration of window children nor lifetime walking can find them. The agent instead maintains a
**weak popup registry** for its whole lifetime, driven by a class-level observable (public,
Tier P, covers all instances with no prior discovery):

- On attach, seed the registry by scanning the known windows' visual trees for `Popup`s with
  `IsOpen == true`.
- Subscribe once to `Popup.IsOpenProperty.Changed` (fires for every popup app-wide — flyouts,
  tooltips, context menus are all `Popup`-backed, whether they materialize as a `PopupRoot` or an
  overlay host). On open, record weak references to the `Popup`, its public `Popup.Child`, and
  `TopLevel.GetTopLevel(child)` (the `PopupRoot`, or the host window for overlay popups). On
  close, mark the entry closed; dead weak references are pruned lazily.
- `WindowBase.IsVisibleProperty.Changed` covers windows shown/hidden without lifetime changes.

The registry is not observation-only: **`tree`, `search`, `input`, `screenshot`, and §8.5 all use
it** — open popups appear as additional roots in `tree` (§8.1), are hit-testable and capturable,
and their opening/closing during a settle window is reported (opened + closed) even when both
happen inside the window.
A standalone `observe(durationMs)` tool for non-interaction changes (timers, async loads) is a
natural later addition on the same machinery; event push over the pipe remains the deferred
v2 (§4).

## 9. Security & lifecycle

- **Dev-gated by default** via the split entry points in §5.2: the void `Application` overload is
  `[Conditional("DEBUG")]` (compiled out of consumer Release builds at *their* call site); the
  fluent `AppBuilder` overload is inert unless `AVALONIA_AI_INSPECTOR=1` is set. A plain `#if DEBUG`
  inside the package would gate on *our* pack-time configuration — it could never see the
  consumer's build configuration at all (fact correction, M9 review: a Release-packed guard would
  ship *disabled*, not enabled; either polarity is wrong because it is the wrong party's flag) —
  the README documents the difference.
- **Token is mandatory, not defense-in-depth.** OS-level pipe protection is asymmetric on .NET 8:
  Windows gets a real current-user ACL via `PipeOptions.CurrentUserOnly`; on Linux/macOS the pipe
  is a Unix socket at `/tmp/CoreFxPipe_<name>` whose file mode follows the umask, with
  `CurrentUserOnly` enforcing only a connect-time peer-UID check (the filesystem gap closes in
  .NET 11+). Therefore every RPC connection must authenticate with the per-launch token from the
  discovery file before any other method is dispatched; unauthenticated calls get a typed error
  and the connection is closed. `CurrentUserOnly` is still always set, as best-effort hardening.
- **Discovery files** are written on attach with owner-only permissions on Unix (0700 directory,
  owner read/write files) and deleted on graceful shutdown; the MCP server prunes entries by dead
  pid or mismatched process start time (§4).

## 10. Repo layout

```
AvaloniaAiInspector/
  src/AvaloniaAiInspector.Protocol/   # shared DTOs + RPC interface; no Avalonia dep
  src/AvaloniaAiInspector.Agent/      # net8.0; NuGet package; includes Compat shim layer
  src/AvaloniaAiInspector.Mcp/        # net10.0 stdio MCP server exe
  samples/SampleApp/                  # public-facing sample app (M9)
  tests/TestHost/                     # minimal Avalonia exe for live out-of-process tests (M3+)
  tests/AvaloniaAiInspector.Tests/    # xUnit + Avalonia.Headless
  docs/specs/                         # this design + findings + future specs
  _reference/                         # gitignored shallow clones (Avalonia 11.x, 12.x, MCP SDK)
```

## 11. Testing strategy

- **Agent:** drive a real control tree under `Avalonia.Headless`, asserting tree/search/ancestors,
  property read + source reporting, `SetProp`, `SetPseudoClass`, `Screenshot`, and `Input`/`Action`
  behavior without a visible window. TDD (RED→GREEN) per capability. The §8.5 digest is asserted
  end-to-end: e.g. a button click that collapses a panel must report the `IsVisible` change and
  the removed subtree; a click that opens-and-closes a flyout within the settle window must still
  report it.
- **Compat shim:** dedicated shim-resolution tests asserting every Tier-S delegate resolves (or
  cleanly flags off) on each supported Avalonia line.
- **Version matrix:** the headless suite runs against both Avalonia 11.3.x and 12.x package
  references in CI.
- **Protocol/MCP:** unit-test DTO serialization (incl. `ValueDto` truncation/round-trip and the
  `set-prop` codec per kind) and each tool→RPC translation against a fake agent.
- **Transport hardening:** malformed-frame tests — oversized pre-auth frame, bad `Content-Length`,
  truncated frame, unauthenticated method call — each must close the connection without
  allocating the declared size or crashing the host app.
- **End-to-end:** one test booting `SampleApp` + agent + MCP over a loopback pipe, exercising a full
  inspect → set-prop → screenshot → verify loop.

## 12. Licensing / sourcing rule

All reverse-engineering knowledge comes exclusively from **open-source Avalonia** (`Avalonia.Headless`,
`Avalonia.Diagnostics`, `InputManager`, the property registry, `RefAssemblyGenerator`). The commercial
`AvaloniaUI.DiagnosticsSupport` / `DeveloperTools.exe` binaries are **not** decompiled or referenced.
This keeps the project fully license-clean.

## 13. Milestones (rough)

1. Repo + solution scaffold; `Protocol` DTOs + RPC interface (incl. `ValueDto` §7.1); minimal STJ
   JSON-RPC framing with limits (§4) under loopback + malformed-frame tests.
2. **Compat shim skeleton** + capability flags, resolved against Avalonia 11.3.x and 12.x under
   headless tests.
3. Agent: pipe host + token handshake + discovery (with pid-reuse guard) + UI-thread dispatch with
   timeouts; `GetTree`/`Search`/`Ancestors` (read-only) under headless tests.
4. Agent: `GetProps`/`SetProp` with source reporting (incl. attached properties); `GetStyles`
   (shim + degradation path); `GetResources`.
5. Agent: `Screenshot`; `SetPseudoClass`.
6. Agent: `Input` mechanism A; `InvokeAction` via automation peers; mechanism B behind capability
   flags; `Assets`/`OpenAsset`.
7. Agent: interaction effect observation (§8.5) — fingerprint/diff engine, settle window, change
   digest on all mutating tools, scoped snapshot option.
8. MCP server: SDK host, `list-apps`/`attach`, all tools mapped; contract tests.
9. SampleApp + end-to-end loopback test; README + usage docs; NuGet packaging.

## Amendment A1 (M5.5, 2026-07-17): XamlMcp rename & protocol neutrality

Authoritative spec: [2026-07-17-xamlmcp-rename-design.md](2026-07-17-xamlmcp-rename-design.md);
WPF mapping: [2026-07-17-wpf-contract-spike.md](2026-07-17-wpf-contract-spike.md).

- Names in the body of this document predate the rename: read `AvaloniaAiInspector.Protocol`
  as `XamlMcp.Protocol`, `AvaloniaAiInspector.Agent` as `XamlMcp.Avalonia`,
  `AvaloniaAiInspector.Mcp` as `XamlMcp.Server`, `AttachAiInspector()` as `AttachXamlMcp()`,
  `AVALONIA_AI_INSPECTOR(_DIR)` as `XAML_MCP(_DIR)`, pipe `avalonia-ai-inspector.<pid>` as
  `xamlmcp.<pid>`, discovery dir `%LOCALAPPDATA%/AvaloniaAiInspector/instances/` as
  `%LOCALAPPDATA%/XamlMcp/instances/`.
- §5.3/§7 contract changes: `CapabilitiesDto` drops `AvaloniaVersion` for
  `FrameworkId`/`FrameworkVersion` and gains `ProtocolVersion` (int, starts at 1; exact-match
  lockstep — both ends ship from this repo; mismatch is a typed error naming both versions and
  the side to update). The discovery file gains `SchemaVersion` (int, starts at 1) read via
  JsonDocument probe before DTO mapping; unknown-version or malformed files are skipped and
  pruned. The `KeyProps["classes"]` tree key and the search StyleClass/PseudoClass predicates
  are framework extensions gated by `search.styleClass`/`search.pseudoClass` capability flags;
  an unsupported predicate fails with `unsupported-capability` (1012).
- §12 scope at M5.5: Avalonia is the reference implementation; WPF (modern .NET only,
  net8.0-windows+) was assigned to M10, and WinUI/MAUI were non-goals. Amendment A3 supersedes
  this milestone assignment and future-framework scope.
- `XamlMcp.Server` ships as a .NET global tool, command `xamlmcp` (M8/M9).

## Amendment A2 (2026-07-18): props advertises invokable action verbs

- §8.3 mechanism C: the `props` `patterns` list is defined as **exactly the strings `action`
  accepts** — discovery must round-trip into dispatch. The UIA family names `expandCollapse`
  and `selectionItem` (M6 plan) are replaced by their verbs: an `IExpandCollapseProvider` peer
  advertises `expand` and `collapse`; an `ISelectionItemProvider` peer advertises `select`,
  `addToSelection`, `removeFromSelection`. All other patterns were already verb-named.
- The provider→verb mapping is single-sourced in the Agent (`ActionPatterns`), and dispatch
  uses the same constants. Rationale: the 2026-07-18 principles-scan (F3) found two hand-synced
  string vocabularies with 2 of 8 families not invokable as advertised.

## Amendment A3 (adopted 2026-07-19): second-framework design and future XAML frameworks

This amendment supersedes A1's milestone number for WPF and its permanent WinUI/MAUI non-goal. The
approved documents are:

- [M10 WPF contract and architecture design](2026-07-19-m10-wpf-contract-and-architecture-design.md);
- [M10 complete contract ledger](2026-07-19-m10-contract-ledger.md);
- [M10 protocol-version recommendation](2026-07-19-m10-protocol-recommendation.md);
- [M13 WPF agent design](2026-07-19-m13-wpf-agent-design.md);
- [M14 WinUI investigation charter](2026-07-19-m14-winui-investigation-design.md);
- [M15 MAUI investigation charter](2026-07-19-m15-maui-investigation-design.md).

The revised direction is:

- **M10** validates the complete contract against WPF and approves the WPF architecture. It makes
  documentation changes only and performs a shallow WinUI/MAUI contract sanity check. The result
  retains version 1 for M13, widens asset `Uri` semantics to an opaque round-tripped identifier,
  and preserves all 223 Avalonia key names as the normalized vocabulary.
- **M13** implements `XamlMcp.Wpf` for modern .NET WPF, extracts only desktop hosting into
  `XamlMcp.Agent.Hosting`, and stabilizes the protocol for desktop in-process agents after live
  validation. M14 or M15 may still require a version bump for other execution models.
- **M14** investigates and designs a WinUI 3 agent. It does not ship production agent code.
- **M15** investigates and designs a logical-tree-first, cross-platform MAUI agent. It does not
  ship production agent code.
- **M16** validates WPF control-by-control interaction semantics after M13 proves the tool surface.

WinUI and MAUI are planned investigations, not promised supported frameworks. Their milestones
must establish feasibility, capability fidelity, package boundaries, tests, and implementation
scope before the roadmap adds production-agent milestones.

The protocol remains the UI-framework boundary. `XamlMcp.Agent.Hosting` shares only desktop pipe,
authentication, discovery, framing, and generic request dispatch. Framework packages retain their
own node, property, render, input, action, and observation implementations. Future MAUI device
transport does not have to use desktop discovery files or named pipes.

## Amendment A4 (adopted 2026-07-19): WinUI investigation conclusion

M14 approved a future self-contained unpackaged WinUI 3 agent on Windows App SDK 2.3.1 while
retaining protocol version 1. The authoritative WinUI outputs are the
[support baseline](2026-07-19-m14-winui-support-baseline.md),
[spike findings](2026-07-19-m14-winui-spike-findings.md),
[contract ledger](2026-07-19-m14-winui-contract-ledger.md), and
[agent architecture](2026-07-19-m14-winui-agent-design.md).

The cross-framework decisions are:

- desktop Hosting remains the complete shared runtime seam; no generic framework UI model is added;
- WinUI explicitly registers multiple Windows on one DispatcherQueue and discovers popups per XamlRoot;
- protocol v1 remains stable, with additive `tree.logical=false` and `props.complete=false` detail keys;
- visual states are not pseudo-classes and targeted input remains disabled when no honest public path exists;
- opaque asset IDs do not depend on package identity; initial development and shipping proof are unpackaged;
- M17 owns production implementation and must keep Avalonia, WPF, Server, Protocol, and Driver green.

## Amendment A5 (adopted 2026-07-19): direct MAUI Windows implementation

The user approved replacing M15's standalone investigation spike with a production Windows-first
vertical slice. The amended [M15 design](2026-07-19-m15-maui-investigation-design.md) supersedes
Amendment A3's statement that M15 cannot ship production code.

M15 ships `XamlMcp.Maui` on .NET MAUI 10.0.80 for Windows. The initial agent registers only MAUI
logical objects and retains protocol version 1: `tree` requires logical scope, and native handler
`PlatformView` objects remain outside node identity. The enabled surface is desktop attach,
tree/search/ancestors, bindable-property read/write/clear, resources, and command actions. Native
inspection, screenshots, platform input, non-command automation actions, assets, and observation
remain typed capability gaps.

The package reuses desktop Hosting and its authenticated named-pipe discovery. Android, iOS, and
Mac Catalyst require later platform stages with device transport, security, simulator/emulator,
physical-device, package, and live MCP gates before they can ship.

## Amendment A6 (adopted 2026-07-19): MAUI Windows architecture landed

M15 retained protocol version 1 and shipped the logical-only boundary described by A5. The
authoritative outputs are the [landed architecture](2026-07-19-m15-maui-agent-design.md),
[four-platform matrix](2026-07-19-m15-maui-platform-matrix.md), and
[transport/security decision](2026-07-19-m15-maui-transport-security.md).

Windows uses `MauiAppBuilder.UseXamlMcp()`, one MAUI dispatcher, `Application.Windows`, and the
shared authenticated named-pipe host. Public `BindableProperty` discovery is explicitly degraded;
only command actions are enabled. Android M19, iOS M20, and Mac Catalyst M21 own later transport,
package, emulator/simulator, physical-device, and live MCP gates. Native node exposure remains a
separate protocol-v2 design decision.

## Amendment A7 (adopted 2026-07-20): guarded WinUI raw input

The approved [WinUI input backend design](2026-07-20-winui-input-backend-design.md) supersedes
A4's disabled-input conclusion. WinUI enables protocol-v1 `input` for click, move, wheel, key,
and type through a shared Windows `SendInput` core. Every result identifies the mechanism as
`raw`; routed WinUI input remains unsupported.

The shared core sends records only after it has acquired and verified the request's exact owning
top-level HWND as the foreground window. Process ownership alone is insufficient in a multi-window
application. Before pointer input, the core also requires the root HWND at the planned screen
coordinate to equal that owning HWND, rejecting foreign windows, same-process sibling windows,
and topmost no-activate overlays. Neither check is atomic with `SendInput`; a foreground or z-order
change between verification and injection can still divert input. Protocol attribution and the
documentation identify this residual race as a dev-time limitation of the `raw` mechanism.

The same shared core replaces MAUI Windows' existing process-wide guard. WinUI and MAUI focus an
explicit key or type target and verify the focused element before injection. A failed foreground,
destination, or focus postcondition returns a typed error instead of sending input blind.

## Amendment A8 (adopted 2026-07-20): WinUI raw-input compatibility corrections

This amendment refines A7 after implementation review. Protocol version 1 and the `raw` result
mechanism remain unchanged. The capability map gains the additive `input-routed` flag described
below. The correction applies to WinUI and the shared Windows input core; it does not absorb the
concurrent M19 Android catalog work.

### Pointer and foreground ownership

A7's exact-HWND rule becomes a bounded ownership predicate. A candidate is acceptable when it is
the registered owning HWND or a same-process top-level popup whose Win32 owner chain reaches that
exact HWND. This permits WinUI popups rendered in independent HWNDs, including unconstrained
`Popup`, flyout, and drop-down surfaces. Same-process sibling windows, unowned overlays, foreign
windows, and owner chains that reach another registered window still fail with `cannot-execute`
before `SendInput`.

The sender reuses this predicate for both guards. `EnsureForeground` succeeds when the foreground
root is acceptable; otherwise it tries to foreground the registered owner and verifies again. The
destination guard evaluates the top-level HWND at the planned screen point immediately before
injection. The predicate verifies process identity and walks at most 32 popup owners while
rejecting cycles. The foreground, ownership, and injection operations remain non-atomic; A7's
documented residual race still applies.

### Windows XAML targeting

WinUI and MAUI Windows compile one shared WinUI-XAML-aware source helper. The MAUI project includes
the linked file only when the target platform is Windows. The helper owns raster-scale validation,
element-to-screen translation, and keyboard focus validation; the bare `XamlMcp.Windows.Input`
assembly retains no `Microsoft.UI.Xaml` dependency.

For an explicit `key` or `type` target, focus succeeds when `Control.Focus` succeeds and
`FocusManager` reports either the target or one of its visual descendants. The helper tests this by
walking `VisualTreeHelper.GetParent` from the focused element toward the requested control. This
admits composite controls that delegate focus to a template child while still rejecting detached,
unfocusable, or unrelated targets. Both framework adapters use the same helper and neutral
Windows-XAML error semantics.

### Keyboard and text records

The Windows input plan marks enhanced-key records explicitly. Navigation keys and the Windows-logo
modifier produce `KEYEVENTF_EXTENDEDKEY`; ordinary alphanumeric, function, and left-side modifier
records do not. Unicode records continue to use `KEYEVENTF_UNICODE` and never combine it with the
extended-key flag.

Text planning validates UTF-16. A BMP code unit produces down/up records. A supplementary scalar
produces high-surrogate down, low-surrogate down, high-surrogate up, and low-surrogate up records.
An unpaired surrogate fails with `invalid-query` before injection. The existing 4,096 UTF-16-unit
limit remains.

### MCP defaults and primary-window order

Every agent capability map adds `input-routed`. An agent sets it when its `input` implementation
accepts the `routed` mechanism: WPF and Avalonia set it to `true`, WinUI and MAUI Windows set it to
`false`, and MAUI derives it from the active platform input backend so Android remains routed. The
existing `input-raw` flag continues to report raw support independently.

The MCP `input` tool treats an omitted mechanism as capability-selected: it sends `routed` when the
attached agent advertises `input-routed=true`, and sends `raw` otherwise. This preserves Avalonia's
routed default even when its compatibility shim also enables raw input, including routed-only
wheel behavior. An explicit mechanism always wins. This is a server-tool default only; it does not
change the protocol DTO or any agent's supported mechanisms.

`WinUiWindowRegistry` advances its primary-window activation sequence only for `CodeActivated` or
`PointerActivated`. A `Deactivated` notification may update root subscriptions but cannot make that
window primary.

### Verification and ownership

The WinUI test assembly owns the canonical unit tests for the shared Windows planner and sender.
Before deleting duplicate MAUI planner tests, the canonical suite absorbs every distinct assertion,
including invalid button and unsupported key coverage. MAUI Windows tests then cover adapter
behavior only. WinUI test helpers use one `IWindowsInputNative` fake.

Required regression evidence covers owned windowed popups, foreign and same-process sibling
rejection, composite-control focus, extended navigation/logo records, supplementary and malformed
UTF-16, capability-selected MCP defaults, and activation/deactivation ordering. The live WinUI gate
must prove that the helper's computed screen point maps through `WindowFromPoint` to the independent
popup HWND, prove that the popup's bounded owner chain reaches the registered window, click the
popup node, and retain the foreign-overlay rejection proof. It also exercises the foreground guard
while the owned popup holds foreground.

## Amendment A9 (adopted 2026-07-24): M23 consolidation decisions

The SOLID/DRY/YAGNI review (docs/specs/2026-07-23-solid-dry-yagni-review-findings.md, r2) found
that the four agents hand-copy framework-neutral infrastructure and that the copies have drifted
in protocol-visible ways. This amendment ratifies the ownership boundary and the drift
resolutions before the code moves (M23).

### Ownership boundary

Wire-visible rules live in **XamlMcp.Protocol** (net8.0, zero deps): the change-digest algorithm
(`ChangeDigestBuilder`), settle-time default/clamp (`ProtocolObserveRules`), MIME table and
response limits, wire method-name constants (`ProtocolMethods`), and JSON-RPC params
deserialization (`JsonRpcParams`). Runtime infrastructure lives in **XamlMcp.Agent.Hosting**
(net8.0, referenced by all four agents): the serialized dispatch gate, generic node registry,
bounded tree-fingerprint walker, and versioned lifecycle journal. Framework projects keep only
extraction and adapter code. Whether the endpoint routing skeleton also moves to Agent.Hosting
remains an open design question (findings doc, finding 18) and is explicitly NOT decided here.

### Drift resolutions (canonical behavior)

- **D1 — digest path shifts are not reported.** MAUI's change digest silently gained a `path`
  comparison the other three agents lack (finding 1). The three-framework consensus is canonical:
  a node whose path changed but whose properties did not produces no digest entry. MAUI reverts.
- **D2 — digest property comparison order is ordinal key sort.** Affects which entries survive
  `ProtocolDigestRules.MaxEntriesPerCategory`. Avalonia's fixed-field comparison order migrates.
- **D3 — dispatcher semantics.** The serialized UI-dispatch gate canonically: cancels the timeout
  delay via the linked CTS when the operation wins the race (MAUI currently leaks the 5 s timer);
  performs a late-completion recheck after a failed abandon-CAS so an operation that actually
  finished returns its result rather than `outcome-indeterminate` (WinUI has this, MAUI lacks
  it); and checks caller cancellation before timeout classification.
- **D4 — params deserialization maps `JsonException`, `InvalidOperationException`, and
  `NotSupportedException` to `invalid-query`.** This is WinUI's filter; Avalonia/WPF/MAUI
  currently let `NotSupportedException` escape the mapping.
- **D5 — a disabled capability uniformly yields `unsupported-capability` from the routing-level
  `Enabled` check**, on every endpoint; disabled routing entries are handlerless (null handler),
  with the single throw in the router. Avalonia today invokes handlers without consulting
  `Enabled`; it adopts the check.

Rationale and per-file evidence: findings 1, 2, 17, 18 in the findings doc. Digest bounds
(`MaxEntriesPerCategory`), settle clamp (0..5000 ms, default 250 ms), and the fingerprint path
grammar (`/{Type}#{Name}` else `/{Type}[{siblingIndex}]`) are protocol contracts, not
per-framework choices, and their single definitions live in XamlMcp.Protocol or the shared
walker accordingly.

## Amendment A10 (adopted 2026-08-01): M23.5 retained references and mutation convergence

Node registries retain weak reverse maps for the current snapshot and previous three snapshots.
An exact `{ snapshotId, nodeId }` resolves while its snapshot remains in that window, the weak node
is alive, and framework validation still identifies the same live node. An absent or evicted map
returns `stale-snapshot`; an absent, collected, detached, re-rooted, or otherwise invalid entry
returns `stale-node`. Object-to-id mappings remain weak and stable. This supersedes §6's
single-current-snapshot resolution rule without changing the wire shape.

Registry state is UI-thread-confined and deliberately unlocked. Every `BeginSnapshot`, `Record`, and
`Resolve` call must run inside the agent's serialized UI-dispatch boundary. WinUI additionally
enforces its owning `DispatcherQueue` inside the registry. Avalonia, WPF, and MAUI rely on their
endpoint dispatchers and state that contract on their registry types; concurrent registry access is
unsupported.

Historical references to reusable item containers must not silently retarget another data item.
Avalonia records item identity for `ListBoxItem`/`ComboBoxItem`, `TreeViewItem`, and an optional
`DataGridRow`; WPF records it for `ListBoxItem`/`ComboBoxItem`, `TreeViewItem`, and `DataGridRow`;
WinUI records it for `SelectorItem` and `TreeViewItem`. These adapters share one weak value-identity
implementation. Changing the relevant Content/Header/Item identity invalidates the historical
reference, while changing an ordinary content control does not. The MAUI registry traverses MAUI's
logical `IVisualTreeElement` nodes and does not expose the native recycled platform containers used
by `CollectionView`, so native-container recycling is outside this registry contract. Avalonia's
container preparation and clearing behavior is verified in
`_reference/Avalonia-11/src/Avalonia.Controls/ItemsControl.cs` and the corresponding 12.x source;
the container shapes are defined in `ListBoxItem.cs`, `ComboBoxItem.cs`, and `TreeViewItem.cs`.

All four mutation codecs use one shared policy. Unsupported target types return `not-settable`;
malformed text for a supported target returns `invalid-query`. Empty text remains a valid string or
object value and maps to null only for nullable value targets. Relative or absolute `Uri` conversion
is supported across all four codecs as the canonical reference-target case. Framework-native
Color, Brush, geometry, and property-system conversions remain adapter-owned.

## Amendment A11 (adopted 2026-08-01): protocol-v2 durable targeting

M24 replaces each MCP tool's flat `snapshotId`/`nodeId` parameters with one structured `target`.
The object accepts either an exact pair or a locator composed from `automationId`, `name`, `type`,
`text`, and `styleClass`, plus optional `within` and zero-based `nth`. Agents resolve locators on
their UI thread immediately before the operation. A locator with several matches returns
`ambiguous-target` and at most eight candidates with disambiguating properties.

This breaking tool and pipe DTO change raises `ProtocolVersion` to 2. M25, M29, and M33 extend v2
without further major bumps. Search and tree key properties expose framework automation ids through
Avalonia, WPF, and WinUI `AutomationProperties` and MAUI `Element.AutomationId`.
