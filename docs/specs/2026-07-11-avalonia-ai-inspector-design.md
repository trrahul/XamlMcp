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
  operations over a named pipe. It carries **zero package dependencies beyond Avalonia** — the
  JSON-RPC layer is hand-rolled over inbox `System.Text.Json` so nothing leaks into user apps.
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
- **Pipe name** encodes the pid: `avalonia-ai-inspector.<pid>`.
- **Discovery:** on attach the agent writes
  `%LOCALAPPDATA%\AvaloniaAiInspector\instances\<pid>.json` containing
  `{ pid, processStartedUtc, pipeName, token, processName, mainWindowTitle, startedUtc, avaloniaVersion }`.
  The file is deleted on graceful shutdown. The MCP server's `list-apps` tool enumerates these
  files and prunes any whose pid is dead **or whose live process start time does not match
  `processStartedUtc`** (pid-reuse guard), then returns human-readable choices.
- **Threading:** every operation touching Avalonia objects is marshalled through
  `Dispatcher.UIThread.InvokeAsync` **with a per-call timeout** (default 5 s; screenshot and
  input sequences may use a higher one). On expiry the agent returns a typed `app-unresponsive`
  error; the pipe/RPC layer runs on threadpool threads and never blocks on the UI thread, so the
  connection stays healthy even when the app hangs.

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

### 5.5 `samples/SampleApp`
A tiny Avalonia app wired with `.AttachAiInspector()` for manual and end-to-end testing.

### 5.6 `tests/AvaloniaAiInspector.Tests`
xUnit + `Avalonia.Headless` for the agent; contract/translation tests for the MCP server; one
loopback end-to-end test. Runs against **both** an Avalonia 11.3.x and a 12.x reference (§11).

## 6. Node identity model

Nodes are referenced by an integer `nodeId` assigned per snapshot. Two structures back it:

- `ConditionalWeakTable<AvaloniaObject, int>` for object→id (stable ids without rooting objects);
- a per-snapshot `Dictionary<int, WeakReference<AvaloniaObject>>` for id→object resolution.

No strong references to tree nodes are held between calls. Each `tree`/`search` response carries a
`snapshotId`; ids remain valid until the next snapshot-producing call — `tree`, `search`, or an
interaction tool that returned a scoped snapshot (§8.5) — matching the paid tool's documented
"re-query to refresh" behavior. Passing an id from a previous snapshot, or one whose
`WeakReference` has died, returns a typed `stale-node` error so the assistant knows to re-query
rather than acting on a wrong node.

## 7. RPC surface (agent) → MCP tools

The agent exposes these JSON-RPC methods; MCP tool names in parentheses. Full parity.

| RPC method | MCP tool | Purpose |
|---|---|---|
| `GetCapabilities()` | (implicit in `list-apps`/`attach`) | product info, Avalonia version, per-tool capability flags (§5.3) |
| `GetTree(scope, rootId?, depth?)` | `tree` | visual or logical tree; node id, type, name, key props, child count |
| `Search(query, by)` | `search` | find nodes by type / name / text / selector |
| `GetAncestors(nodeId)` | `ancestors` | ancestor chain of a node |
| `GetProps(nodeId, filter?)` | `props` | properties: name, type, value, **source/priority**, read-only flag |
| `SetProp(nodeId, name, value, observe?)` | `set-prop` | set with type conversion; returns effective value + new source + change digest (§8.5) |
| `GetStyles(nodeId)` | `styles` | applied style selectors, setters, active state (§8.2) |
| `GetResources(nodeId? / scope)` | `resources` | resolved resources at app or node scope |
| `SetPseudoClass(nodeId, name, on, observe?)` | `pseudo-class` | toggle `:pointerover`, `:pressed`, etc.; returns change digest (§8.5) |
| `Screenshot(nodeId?, options)` | `screenshot` | render a node or window to PNG (`byte[]`) (§8.4) |
| `Input(nodeId?, spec, observe?)` | `input` | synthesized pointer/key input; returns change digest + optional scoped snapshot (§8.5) |
| `InvokeAction(nodeId, pattern, args?, observe?)` | `action` | invoke an automation-peer pattern; returns change digest + optional scoped snapshot (§8.5) |
| `GetAssets()` / `OpenAsset(key)` | `assets` / `open-asset` | enumerate and read embedded/AvaloniaResource assets |

`list-apps` and `attach` are MCP-server-side, backed by discovery files (§4).

## 8. Key implementations

Each capability is tagged with its API tier from §3.1.

### 8.1 Tree walking — Tier P
Visual tree via `Visual.GetVisualChildren()`; logical tree via `ILogical.LogicalChildren`. Roots are
the `TopLevel`s from the app lifetime. Each node reports type, `Name`/`x:Name`, and a small set of
identifying properties; children are lazily expandable via `rootId`/`depth`.

### 8.2 Properties and styles
- **Enumeration — Tier P:** `AvaloniaPropertyRegistry.Instance.GetRegistered(obj)` for regular
  properties **plus** `GetRegisteredAttached(type)` walked up the type chain — the former alone
  misses attached properties (`Grid.Row`, `DockPanel.Dock`, …).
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
- **Pseudo-classes — Tier P:** `control.Classes.Set(":name", bool)` via the public
  `PseudoClassesExtensions.Set` (dispatches to the guard-free explicit `IPseudoClasses`
  implementation — the same route F12 uses).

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
- **Mechanism C — automation peers (Tier P) — the implementation of `action`.**
  `ControlAutomationPeer.CreatePeerForElement(control)` plus the public provider interfaces
  (`IInvokeProvider`, `IToggleProvider`, `IValueProvider`, `IRangeValueProvider`,
  `ISelectionItemProvider`, `IScrollProvider`, …). This *defines* `InvokeAction`: resolve the
  node's peer, enumerate supported patterns, invoke the requested one. `props`/`GetCapabilities`
  report each node's supported patterns.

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
- **Settle window:** wait for a completed layout pass plus a quiet period (default 250 ms,
  configurable per call) before the second fingerprint — the same "wait until the UI settles"
  role that auto-waiting/assertion-polling plays in Playwright.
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

Transient `TopLevel`s that open *and close* within the settle window are still reported (opened +
closed), since the fingerprint hooks `TopLevel` open/close during the window rather than only
comparing endpoints. A standalone `observe(durationMs)` tool for non-interaction changes (timers,
async loads) is a natural later addition on the same machinery; event push over the pipe remains
the deferred v2 (§4).

## 9. Security & lifecycle

- **Dev-gated by default** via the split entry points in §5.2: the void `Application` overload is
  `[Conditional("DEBUG")]` (compiled out of consumer Release builds at *their* call site); the
  fluent `AppBuilder` overload is inert unless `AVALONIA_AI_INSPECTOR=1` is set. A plain `#if DEBUG`
  inside the package would gate on *our* pack-time configuration and ship enabled — the README
  documents the difference.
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
  samples/SampleApp/                  # tiny Avalonia app for manual/e2e testing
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
- **Protocol/MCP:** unit-test DTO serialization and each tool→RPC translation against a fake agent.
- **End-to-end:** one test booting `SampleApp` + agent + MCP over a loopback pipe, exercising a full
  inspect → set-prop → screenshot → verify loop.

## 12. Licensing / sourcing rule

All reverse-engineering knowledge comes exclusively from **open-source Avalonia** (`Avalonia.Headless`,
`Avalonia.Diagnostics`, `InputManager`, the property registry, `RefAssemblyGenerator`). The commercial
`AvaloniaUI.DiagnosticsSupport` / `DeveloperTools.exe` binaries are **not** decompiled or referenced.
This keeps the project fully license-clean.

## 13. Milestones (rough)

1. Repo + solution scaffold; `Protocol` DTOs + RPC interface; minimal STJ JSON-RPC framing with
   loopback tests.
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
