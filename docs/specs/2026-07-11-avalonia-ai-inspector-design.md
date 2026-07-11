# AvaloniaAiInspector — Design

**Date:** 2026-07-11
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
  operations over a named pipe.
- **`AvaloniaAiInspector.Mcp`** — a stdio MCP server (C#, `ModelContextProtocol` SDK) launched by
  the AI client. It discovers running instrumented apps, connects to an agent's pipe, and exposes
  the tool surface to the assistant.

This was chosen over reverse-engineering the paid pipe (brittle, undocumented, circumvents
Accelerate licensing) and over forking `Avalonia.Diagnostics` (internal, UI-coupled code). Per-app
integration cost is one package + one line — identical to the paid option — while remaining free,
robust across Avalonia versions, and fully ours.

## 4. Architecture & data flow

```
AI client ──stdio(MCP)──► AvaloniaAiInspector.Mcp ──named pipe (JSON-RPC 2.0)──► Agent (in target app)
                                 │                                                     │
                          reads discovery files                              Dispatcher.UIThread
                          %LOCALAPPDATA%\AvaloniaAiInspector\                 walks VisualTree / LogicalTree
                                instances\<pid>.json                          reads/writes AvaloniaProperties
                                                                             renders bitmaps, synthesizes input
```

- **Transport:** named pipe, framed as **JSON-RPC 2.0 via `StreamJsonRpc`** (Nerdbank). Chosen over
  localhost HTTP to avoid TCP port binding (no Windows Firewall prompt when attaching to many apps),
  to get OS-level pipe ACLs restricted to the current user, and because its bidirectional nature
  leaves a clean seam for server→client push events (tree-changed, log tail) in a later version.
- **Pipe name** encodes the pid: `avalonia-ai-inspector.<pid>`.
- **Discovery:** on attach the agent writes
  `%LOCALAPPDATA%\AvaloniaAiInspector\instances\<pid>.json` containing
  `{ pid, pipeName, token, processName, mainWindowTitle, startedUtc, avaloniaVersion }`. The file is
  deleted on graceful shutdown. The MCP server's `list-apps` tool enumerates these files, prunes any
  whose pid is dead, and returns human-readable choices.
- **Threading:** every operation touching Avalonia objects is marshalled through
  `Dispatcher.UIThread.InvokeAsync`. Only the pipe/RPC layer runs on threadpool threads.

## 5. Components

### 5.1 `AvaloniaAiInspector.Protocol`
Shared library referenced by both agent and MCP server. Holds the JSON-RPC **service interface**
and all DTOs (tree nodes, property info, style info, input specs, screenshot options, results,
typed errors). Single source of truth for the contract; no Avalonia dependency.

### 5.2 `AvaloniaAiInspector.Agent`
Targets `netstandard2.0` + `net8.0` for broad app compatibility. Responsibilities:

- `AttachAiInspector(this AppBuilder)` / `AttachAiInspector(this Application)` extension entry point,
  dev-gated (see §9).
- Named-pipe server hosting the JSON-RPC service; per-launch token handshake; pipe ACL to current user.
- Discovery-file lifecycle.
- The implementation of every RPC method against the live Avalonia tree (§6–§8).

### 5.3 `AvaloniaAiInspector.Mcp`
Targets `net8.0`, stdio MCP server on the official `ModelContextProtocol` SDK. Each MCP tool is a thin
translation onto a single agent RPC call, plus `list-apps`/`attach` which operate on discovery files.
Holds the currently attached app handle for the session.

### 5.4 `samples/SampleApp`
A tiny Avalonia app wired with `.AttachAiInspector()` for manual and end-to-end testing.

### 5.5 `tests/AvaloniaAiInspector.Tests`
xUnit + `Avalonia.Headless` for the agent; contract/translation tests for the MCP server; one
loopback end-to-end test.

## 6. Node identity model

Nodes are referenced by an integer `nodeId` assigned per snapshot, backed by a
`ConditionalWeakTable<AvaloniaObject,int>` so held ids never leak or dangle. Each `tree`/`search`
response carries a `snapshotId`. Ids remain valid until the next `tree`/`search` call — matching the
paid tool's documented "re-query to refresh" behavior. Passing a stale id to any node-scoped method
returns a typed `stale-node` error so the assistant knows to re-query rather than acting on a wrong node.

## 7. RPC surface (agent) → MCP tools

The agent exposes these JSON-RPC methods; MCP tool names in parentheses. Full parity.

| RPC method | MCP tool | Purpose |
|---|---|---|
| `GetCapabilities()` | (implicit in `list-apps`/`attach`) | product info, Avalonia version, capability flags |
| `GetTree(scope, rootId?, depth?)` | `tree` | visual or logical tree; node id, type, name, key props, child count |
| `Search(query, by)` | `search` | find nodes by type / name / text / selector |
| `GetAncestors(nodeId)` | `ancestors` | ancestor chain of a node |
| `GetProps(nodeId, filter?)` | `props` | properties: name, type, value, **source/priority**, read-only flag |
| `SetProp(nodeId, name, value)` | `set-prop` | set with type conversion; returns effective value + new source |
| `GetStyles(nodeId)` | `styles` | applied style selectors, setters, active state |
| `GetResources(nodeId? / scope)` | `resources` | resolved resources at app or node scope |
| `SetPseudoClass(nodeId, name, on)` | `pseudo-class` | toggle `:pointerover`, `:pressed`, etc. for visual-state testing |
| `Screenshot(nodeId?, options)` | `screenshot` | render a node or window to PNG (`byte[]`) |
| `Input(nodeId?, spec)` | `input` | synthesized pointer (down/up/move/wheel) and key (press/release/text) |
| `InvokeAction(nodeId, action)` | `action` | invoke a bound `ICommand` / action on a node |
| `GetAssets()` / `OpenAsset(key)` | `assets` / `open-asset` | enumerate and read embedded/AvaloniaResource assets |

`list-apps` and `attach` are MCP-server-side, backed by discovery files (§4).

## 8. Key implementations

### 8.1 Tree walking
Visual tree via `Visual.GetVisualChildren()`; logical tree via `ILogical.LogicalChildren`. Roots are
the `TopLevel`s from the app lifetime. Each node reports type, `Name`/`x:Name`, and a small set of
identifying properties; children are lazily expandable via `rootId`/`depth`.

### 8.2 Property read/write with source
Enumerate with `AvaloniaPropertyRegistry.Instance.GetRegistered(obj)`; read with `GetValue`. Report the
**value source/priority** via `GetDiagnostic(prop)` (local / animation / style / inherited / default),
matching what F12 shows. `SetProp` applies Avalonia type conversion and reports the resulting effective
value and whether a local value now overrides a style.

### 8.3 Input synthesis — sourced from open-source Avalonia
The technique is taken from **`Avalonia.Headless.HeadlessWindowExtensions`** (MIT):
`MouseDown`/`MouseUp`/`MouseMove`/`MouseWheel`/`KeyPress`/`KeyRelease`/`KeyTextInput`/`DragDrop`
construct `RawPointerEventArgs`/`RawKeyEventArgs` and dispatch them to the window's input root. Those
extensions target the *headless* top-level; the agent replicates the same raw-event construction and
dispatches to a **live** `TopLevel`'s input root. This was the only real technical unknown; it is now a
known approach with a reference implementation, not a spike. (DedupAI already uses the pattern in
`FindingsKeyboardHeadlessTests.cs`.)

### 8.4 Screenshots
Two proven paths from open-source Avalonia: `RenderTargetBitmap` + `control.Render(...)`, and the
headless `CaptureRenderedFrame`. Use whichever reliably captures a live in-tree control; return PNG bytes.

## 9. Security & lifecycle

- **Dev-gated by default:** `AttachAiInspector()` no-ops unless built `#if DEBUG` **or** the environment
  variable `AVALONIA_AI_INSPECTOR=1` is set. It cannot silently ship enabled in release builds.
- **Named pipe** ACL restricted to the current user; every RPC session authenticates with the
  per-launch **token** from the discovery file on first call.
- Discovery file written on attach, deleted on graceful shutdown; MCP prunes dead-pid files.

## 10. Repo layout

```
AvaloniaAiInspector/
  src/AvaloniaAiInspector.Protocol/   # shared DTOs + RPC interface; no Avalonia dep
  src/AvaloniaAiInspector.Agent/      # netstandard2.0 + net8.0; NuGet package
  src/AvaloniaAiInspector.Mcp/        # net8.0 stdio MCP server exe
  samples/SampleApp/                  # tiny Avalonia app for manual/e2e testing
  tests/AvaloniaAiInspector.Tests/    # xUnit + Avalonia.Headless
  docs/specs/                         # this design + future specs
```

## 11. Testing strategy

- **Agent:** drive a real control tree under `Avalonia.Headless`, asserting tree/search/ancestors,
  property read + source reporting, `SetProp`, `SetPseudoClass`, `Screenshot`, and `Input`/`Action`
  behavior without a visible window. TDD (RED→GREEN) per capability.
- **Protocol/MCP:** unit-test DTO serialization and each tool→RPC translation against a fake agent.
- **End-to-end:** one test booting `SampleApp` + agent + MCP over a loopback pipe, exercising a full
  inspect → set-prop → screenshot → verify loop.

## 12. Licensing / sourcing rule

All reverse-engineering knowledge comes exclusively from **open-source Avalonia** (`Avalonia.Headless`,
`Avalonia.Diagnostics`, `InputManager`, the property registry). The commercial
`AvaloniaUI.DiagnosticsSupport` / `DeveloperTools.exe` binaries are **not** decompiled or referenced.
This keeps the project fully license-clean.

## 13. Milestones (rough)

1. Repo + solution scaffold; `Protocol` DTOs + RPC interface.
2. Agent: pipe host + JSON-RPC + discovery + token; `GetTree`/`Search`/`Ancestors` (read-only) under
   headless tests.
3. Agent: `GetProps`/`SetProp` with source reporting; `GetStyles`/`GetResources`.
4. Agent: `Screenshot`; `SetPseudoClass`.
5. Agent: `Input` (pointer + key) and `InvokeAction`; `Assets`/`OpenAsset`.
6. MCP server: SDK host, `list-apps`/`attach`, all tools mapped; contract tests.
7. SampleApp + end-to-end loopback test; README + usage docs; NuGet packaging.
