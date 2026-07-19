# M15 MAUI Logical Agent and Windows Backend Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use
> checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship a Windows-first `XamlMcp.Maui` package that exposes MAUI logical inspection,
bindable-property mutation, resources, and command actions through the existing authenticated MCP
stack.

**Architecture:** The package registers only `IVisualTreeElement` objects; handler `PlatformView`
objects remain outside node identity. Framework services mirror the proven WPF boundaries but use
MAUI public APIs, and `MauiInspectorEndpoint` capability-gates every unimplemented native feature.
`MauiAppBuilder.UseXamlMcp()` starts the shared desktop host after the first Windows window exists.

**Tech Stack:** .NET SDK 10.0.301+, .NET MAUI 10.0.80, neutral `net10.0` logical core plus
`net10.0-windows10.0.19041.0` backend, C# 14, `IVisualTreeElement`, `BindableObject`, `ResourceDictionary`,
`ICommand`, `IDispatcher`, `XamlMcp.Agent.Hosting`, protocol v1, xUnit, and ModelContextProtocol 1.4.1.

## Global Constraints

- Follow [Amendment A1](../specs/2026-07-19-m15-maui-investigation-design.md): production Windows
  logical slice now replaces the standalone spike.
- Preserve every concurrent M17/M18/M16 change. Run `git status --short` before staging and stage
  only the exact M15 paths named in each task.
- Pin `Microsoft.Maui.Controls` 10.0.80 even though the installed workload manifest is 10.0.20.
- Keep protocol version 1. `tree` accepts only `scope: "logical"`; all node refs identify logical
  MAUI objects within the current snapshot.
- Never register or return `IElementHandler.PlatformView`; native nodes require a future protocol
  version with an explicit layer discriminator.
- Enable only `tree`, `search`, `ancestors`, `props`, `set-prop`, `resources`, `action`, and
  `action.command`. Disable styles, pseudo-classes, screenshot, input/raw input, assets/open-asset,
  observation, and non-command action verbs with typed `unsupported-capability` errors.
- Property enumeration uses public static `BindableProperty` fields and reports
  `props.complete=false`; it never reads MAUI private value-store state.
- `set-prop` supports protocol null, Boolean, Number, String, Enum, Color, Thickness, Rect, Point,
  and Unset where the target type permits them. Read-only and binding/template/control/collection/
  complex writes fail with existing typed errors.
- Consumer code decides debug gating. The sample wraps `UseXamlMcp()` in `#if DEBUG`; the package
  does not infer the consumer's configuration.
- Every code behavior follows red-green-refactor. Never commit a red build.

---

## File Structure

### Package

- `src/XamlMcp.Maui/XamlMcp.Maui.csproj` — packable logical/Windows MAUI library pinned to 10.0.80.
- `src/XamlMcp.Maui/Dispatch/MauiDispatcher.cs` — timeout/cancellation-aware `IDispatcher` wrapper.
- `src/XamlMcp.Maui/Nodes/` — roots provider, weak snapshot registry, logical traversal, text, and
  search.
- `src/XamlMcp.Maui/Values/` — value codec, public bindable-property catalog/service, resources,
  and command-slot discovery/execution.
- `src/XamlMcp.Maui/MauiInspectorEndpoint.cs` — capability map and authenticated RPC dispatch seam.
- `src/XamlMcp.Maui/MauiAgentBuilderExtensions.cs` and `MauiAgentRuntime.cs` — public builder attach,
  first-window startup, title refresh, idempotence, and process cleanup.

### Tests and sample

- `tests/XamlMcp.Maui.Tests/` — unit and endpoint tests with fake roots/dispatcher plus Windows MAUI
  controls; live tests launch the sample through the real server.
- `samples/MauiSampleApp/` — unpackaged Windows MAUI app with named controls, resources, bindable
  values, and one command.
- `XamlMcp.slnx` — package, tests, and sample project entries.

### Documentation

- `docs/specs/2026-07-19-m15-maui-agent-design.md` — landed architecture and capability contract.
- `docs/specs/2026-07-19-m15-maui-platform-matrix.md` — explicit Windows/Android/iOS/Catalyst state.
- `docs/specs/2026-07-19-m15-maui-transport-security.md` — desktop decision and later device gates.
- Existing roadmap, feature matrix, authoritative design, and M15 charter — final status.

---

### Task 1: Pin the support baseline and approve direct implementation

**Files:**
- Existing: `docs/specs/2026-07-19-m15-maui-support-baseline.md`
- Existing: `docs/specs/2026-07-19-m15-maui-investigation-design.md`
- Existing: `docs/specs/2026-07-11-avalonia-ai-inspector-design.md`
- Existing: `docs/roadmap.md`

- [x] Pin MAUI 10.0.80 at source commit
  `f9b311be07682fbe1714a18eba44d85ef24180fe` and record host/workload/platform floors.
- [x] Commit the user-approved Amendment A1 that replaces the spike with a production Windows
  logical slice and preserves protocol v1.

### Task 2: Scaffold the package and write the first failing tests

**Files:**
- Create: `src/XamlMcp.Maui/XamlMcp.Maui.csproj`
- Create: `tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj`
- Create: `tests/XamlMcp.Maui.Tests/MauiNodeRegistryTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/MauiDispatcherTests.cs`
- Create: `src/XamlMcp.Maui/Nodes/MauiNodeRegistry.cs`
- Create: `src/XamlMcp.Maui/Dispatch/MauiDispatcher.cs`
- Modify: `XamlMcp.slnx`
- Delete: `research/M15.Maui.Spikes/` — generated, uncommitted superseded template only.

**Interfaces:**
- Produces `MauiNodeRegistry.BeginSnapshot()`, `Record(IVisualTreeElement)`,
  `Resolve(NodeRef)`, and `MauiDispatcher.RunAsync<T>(Func<T>, TimeSpan?, CancellationToken)`.

- [x] **Step 1: Remove only the superseded generated template**

Resolve `research/M15.Maui.Spikes`, verify it starts with the repository's `research` directory,
then remove that exact untracked directory. Do not touch any other research project.

- [x] **Step 2: Write registry and dispatcher tests before package code**

Tests must prove stable object ids across snapshots, stale snapshot/node errors, `Record` before
`BeginSnapshot` rejection, inline dispatcher execution, dispatched execution, timeout, cancellation,
and exception propagation. Run:

```powershell
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj --no-restore
```

Expected red: missing `XamlMcp.Maui.Nodes` and `.Dispatch` types.

- [x] **Step 3: Add minimal package and implementations**

The package references Protocol and Agent.Hosting and pins `Microsoft.Maui.Controls` 10.0.80.
`MauiNodeRegistry` copies WPF's weak/snapshot semantics for `IVisualTreeElement`.
`MauiDispatcher` runs inline when `IsDispatchRequired` is false; otherwise it dispatches a guarded
callback and races it against a 5-second default timeout and caller cancellation. Dispatch refusal
or a timeout before callback entry throws `AppUnresponsive`; a timeout after callback entry throws
`OutcomeIndeterminate`.

- [x] **Step 4: Run green tests and commit**

```powershell
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj
git add src/XamlMcp.Maui tests/XamlMcp.Maui.Tests XamlMcp.slnx
git diff --cached --check
git commit -m "feat(m15): scaffold MAUI agent and dispatcher"
```

### Task 3: Implement logical tree, search, and ancestors

**Files:**
- Create: `src/XamlMcp.Maui/Nodes/IMauiRootsProvider.cs`
- Create: `src/XamlMcp.Maui/Nodes/MauiRootsProvider.cs`
- Create: `src/XamlMcp.Maui/Nodes/MauiNodeText.cs`
- Create: `src/XamlMcp.Maui/Nodes/MauiTreeService.cs`
- Create: `tests/XamlMcp.Maui.Tests/Nodes/MauiTreeServiceTests.cs`

**Interfaces:**
- `IMauiRootsProvider.GetRoots()` returns `IReadOnlyList<IVisualTreeElement>`.
- `MauiTreeService.GetTree(TreeRequest)`, `Search(SearchRequest)`, and
  `GetAncestors(NodeRef)` return existing protocol DTOs.

- [x] **Step 1: Write failing logical traversal tests**

Use real MAUI `Grid`, `Label`, `Button`, and `ContentView` controls behind a fake roots provider.
Prove logical-only scope, depth/node caps, cycle defense, snapshot staleness, exact/substring type,
name/text search, paging, disabled style/pseudo predicates, nearest-first ancestors, `AutomationId`
name, and bounded key text. Run the class and confirm missing service types cause red.

- [x] **Step 2: Implement the bounded logical service**

Walk only `IVisualTreeElement.GetVisualChildren()` and `GetVisualParent()`. Root from
`Application.Windows`. Treat `Element.AutomationId` as `Name`; extract text from `Label.Text`,
`Button.Text`, `Entry.Text`, `Editor.Text`, `SearchBar.Text`, and `FormattedString` spans. Apply
`TreeRequest.MaximumDepth`, a 10,000 traversal ceiling, reference-equality cycle defense, and the
same typed query/size errors as WPF.

- [x] **Step 3: Run focused tests and commit**

```powershell
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj --filter "FullyQualifiedName~MauiTreeServiceTests"
git add src/XamlMcp.Maui/Nodes tests/XamlMcp.Maui.Tests/Nodes
git diff --cached --check
git commit -m "feat(m15): add MAUI logical tree inspection"
```

**Recorded deviation:** A plain Windows xUnit host selects MAUI's Windows assembly, whose
`ViewHandler` initializes WinUI before an application and fails with `REGDB_E_CLASSNOTREG`. MAUI's
own logical unit tests use its neutral target. The package now multi-targets neutral `net10.0` plus
Windows; logical tests run against neutral MAUI, while Task 6 owns real Windows activation.

### Task 4: Implement bindable properties, resources, and command actions

**Files:**
- Create: `src/XamlMcp.Maui/Values/MauiValueCodec.cs`
- Create: `src/XamlMcp.Maui/Values/MauiPropertyCatalog.cs`
- Create: `src/XamlMcp.Maui/Values/MauiCommandSlots.cs`
- Create: `src/XamlMcp.Maui/Values/MauiPropertyService.cs`
- Create: `src/XamlMcp.Maui/Values/MauiResourceService.cs`
- Create: `src/XamlMcp.Maui/Values/MauiCommandService.cs`
- Create: `tests/XamlMcp.Maui.Tests/Values/MauiValueCodecTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/Values/MauiPropertyServiceTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/Values/MauiResourceServiceTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/Values/MauiCommandServiceTests.cs`

**Interfaces:**
- `MauiValueCodec.Encode(object?)` and `ConvertForSet(ValueDto, Type)`.
- Services consume one shared `MauiNodeRegistry` and return existing property/resource/action DTOs.

- [x] **Step 1: Write failing codec and property tests**

Cover every supported value kind, invariant numeric/enum/color conversion, bounded complex values,
public inherited `BindableProperty` discovery, filter/owner ambiguity, default/local priority,
read-only rejection and set/clear round trips. The final capability documentation records public
catalog incompleteness because protocol v1 has no structured property-completeness field.

- [x] **Step 2: Implement codec, catalog, and property service**

Enumerate public static `BindableProperty` fields from the node type hierarchy, deduplicate by
property reference, and sort by owner/name. Use `IsSet` for `Local` versus `Default`; encode binding
objects read-only. Resolve writes by exact name and optional owner, convert through the codec, call
`SetValue` or `ClearValue`, and map MAUI rejection to existing typed errors.

- [x] **Step 3: Write failing resource and command tests**

Prove nearest-first element/page/application resources, merged dictionaries, duplicate precedence,
caps, stable key formatting, command-slot discovery on public bindable `ICommand` properties,
optional `*Parameter` pairing, ambiguous slot selection, `CanExecute=false`, explicit argument
override, and exact `command` pattern dispatch.

- [x] **Step 4: Implement resources and commands**

Walk `Element.Parent` to collect `VisualElement.Resources`, then application resources; recurse
merged dictionaries with reference-cycle defense. Discover public instance `ICommand` properties
and matching parameter properties. Advertise only `command`, execute only after `CanExecute`, and
return `ActionResult("command", null)`.

- [x] **Step 5: Run value tests and commit**

```powershell
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj --filter "FullyQualifiedName~Values"
git add src/XamlMcp.Maui/Values tests/XamlMcp.Maui.Tests/Values
git diff --cached --check
git commit -m "feat(m15): add MAUI values resources and commands"
```

### Task 5: Implement the endpoint and builder attachment

**Files:**
- Create: `src/XamlMcp.Maui/MauiInspectorEndpoint.cs`
- Create: `src/XamlMcp.Maui/MauiAgentBuilderExtensions.cs`
- Create: `src/XamlMcp.Maui/MauiAgentRuntime.cs`
- Create: `tests/XamlMcp.Maui.Tests/Endpoint/MauiInspectorEndpointTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/Attach/MauiAgentBuilderExtensionsTests.cs`

**Interfaces:**
- `MauiInspectorEndpoint : IAgentEndpoint`.
- `public static MauiAppBuilder UseXamlMcp(this MauiAppBuilder builder)`.

- [x] **Step 1: Write failing endpoint contract tests**

Assert framework/product/version fields, exact capability keys, `getCapabilities`, enabled method
dispatch, malformed params, unknown method, logical-scope enforcement, and typed errors for every
disabled RPC. Assert advertised `props` patterns equal executable verbs.

- [x] **Step 2: Implement the capability-gated endpoint**

Dispatch enabled services through `MauiDispatcher`. Register disabled method entries for
`getStyles`, `screenshot`, `pseudoClass`, `input`, `getAssets`, and `openAsset`; reject non-command
`invokeAction` patterns inside the enabled action service. Keep parsing/error text framework-specific
and use current protocol error codes.

- [x] **Step 3: Write failing builder/lifetime tests**

Prove null checks, fluent builder return, idempotent first-window startup, one desktop server,
process cleanup registration, and main-window title refresh. Introduce internal seams for server
creation and application lookup; do not add test-only public API.

- [x] **Step 4: Implement builder and runtime lifecycle**

Register a Windows `OnWindowCreated` lifecycle callback. On the first callback, resolve
`Application.Current`, its dispatcher, and windows roots; create the endpoint and start
`DesktopAgentServer`. Refresh title after the logical window exists. Dispose at process exit.

- [x] **Step 5: Run endpoint/attach tests and commit**

```powershell
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj --filter "FullyQualifiedName~Endpoint|FullyQualifiedName~Attach"
git add src/XamlMcp.Maui tests/XamlMcp.Maui.Tests
git diff --cached --check
git commit -m "feat(m15): expose the MAUI agent endpoint"
```

### Task 6: Add the Windows MAUI sample and real MCP workflow

**Files:**
- Create: `samples/MauiSampleApp/` — current Windows-only MAUI template reduced to named fixture UI.
- Create: `tests/XamlMcp.Maui.Tests/Live/MauiProcessFixture.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/MauiDesktopFactAttribute.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/LiveMauiAgentTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/LiveMauiMcpTests.cs`
- Modify: `XamlMcp.slnx`

- [x] **Step 1: Create the sample with a debug-gated attach**

The sample contains `statusLabel`, `nameEntry`, and `runButton`; page/application resources; a
bindable value; and a command that changes the label. `MauiProgram` calls `UseXamlMcp()` inside
`#if DEBUG`. Keep `WindowsPackageType=None` and package references at 10.0.80.

- [x] **Step 2: Write the failing live Agent test**

Launch the unpackaged sample with isolated discovery, attach through `AgentClient`, request
`tree(scope=logical)`, search `nameEntry`, set/clear its `Text`, read resources, invoke the button's
command slot, and assert `statusLabel` changes. Confirm red before completing any missing sample or
lifecycle behavior.

- [x] **Step 3: Write the failing real MCP test**

Start `XamlMcp.Server` against the same discovery directory and drive list/attach/tree/search/props/
set-prop/resources/action through the SDK `McpClient`. Assert screenshot returns the documented
typed unsupported-capability error.

- [x] **Step 4: Make both live workflows green and commit**

```powershell
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj --filter "FullyQualifiedName~LiveMaui"
dotnet pack src/XamlMcp.Maui/XamlMcp.Maui.csproj -c Release
git add samples/MauiSampleApp tests/XamlMcp.Maui.Tests/Live XamlMcp.slnx
git diff --cached --check
git commit -m "test(m15): prove the live MAUI MCP workflow"
```

**Recorded deviation:** The neutral MAUI test assembly uses the protocol framing types directly for
the agent proof so it does not take a build-time dependency on the server executable. The real MCP
proof still launches `XamlMcp.Server` and uses the SDK `McpClient`. Both live tests share a
non-parallel collection because concurrent WinUI process startup can break a newly opened pipe in
the desktop test environment.

### Task 7: Publish platform, security, architecture, and user documentation

**Files:**
- Create: `docs/specs/2026-07-19-m15-maui-agent-design.md`
- Create: `docs/specs/2026-07-19-m15-maui-platform-matrix.md`
- Create: `docs/specs/2026-07-19-m15-maui-transport-security.md`
- Modify: `docs/specs/2026-07-19-m15-maui-investigation-design.md`
- Modify: `docs/specs/2026-07-11-avalonia-ai-inspector-design.md`
- Modify: `docs/framework-feature-matrix.md`
- Modify: `docs/roadmap.md`
- Modify: `README.md`

- [x] **Step 1: Record the landed Windows architecture**

Document exact package/service boundaries, public attach API, logical identity, v1 decision,
capabilities, degraded property enumeration, error mapping, unit/live tests, package floor, and
fresh-template consumption. Every enabled capability names its passing test.

- [x] **Step 2: Complete the four-platform matrix and threat model**

Classify every charter cell. Windows logical features become shipped only from live evidence;
Windows native and all mobile/Apple cells stay explicit planned/deferred/unsupported states. Select
named pipes for M15 and specify authenticated loopback behind `adb forward` as Android's next
candidate. Apple device transport remains deferred until an encrypted trusted forwarding path has
a physical-device proof.

- [x] **Step 3: Add bounded implementation stages**

Add M19 Android, M20 iOS, and M21 Mac Catalyst stages after packaging M18. Each stage requires
simulator/emulator and physical-device live proofs before enabling platform capabilities; native
node exposure separately requires protocol v2 design approval.

- [x] **Step 4: Update user-facing support claims and commit**

Document installation/attach and enabled/disabled tools in README; update the feature matrix without
claiming cross-platform MAUI support. Run placeholder/false-claim scans, stage exact docs, and commit
`docs(m15): publish MAUI Windows support`.

### Task 8: Run gates, review, and close M15

**Files:**
- Modify: `docs/plans/M15-maui-agent-investigation.md`
- Modify: `docs/roadmap.md`

- [x] **Step 1: Run focused and full verification**

```powershell
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj
dotnet pack src/XamlMcp.Maui/XamlMcp.Maui.csproj -c Release
dotnet build XamlMcp.slnx -c Release
dotnet test
dotnet test -p:AvaloniaTestVersion=12.1.0
```

- [x] **Step 2: Run a fresh-template package gate**

Create a temporary MAUI 10 Windows app outside the repository, add the packed nupkg from a local
source, call `UseXamlMcp()` in Debug, publish unpackaged `win-x64`, launch, attach, and complete one
logical tree call. Remove only the validated temporary directory afterward.

**Verification evidence (2026-07-19):** Before review fixes, MAUI unit/contract tests passed 70
with two opt-in live tests skipped; the live Agent and MCP run then passed 2/2. After review fixes,
the combined unit and live run passed 74/74. The package packed both target
frameworks, and the Release solution build completed with zero warnings and errors. The committed
tree at `1359399` passed the default and Avalonia 12.1 matrices in an isolated detached worktree:
661 passed and five opt-in desktop tests skipped on each leg. The main shared worktree could not run
the same Debug command because two pre-existing `XamlMcp.Server --enable-driver` processes locked
its output and concurrent uncommitted M17 tests were present; neither state exists in the committed
tree used by the gate. A fresh Windows-only MAUI template pinned to the documented 10.0.80 floor
consumed the three local nupkgs, published unpackaged `win-x64`, launched, authenticated, and
returned one logical root. Both temporary verification directories were removed afterward.

- [x] **Step 3: Review the cumulative M15 diff**

Run repository verification and both review workflows over `m14..HEAD` restricted to M15 paths.
Record each finding and its fix/rejection beneath this task. Re-run affected tests after fixes.

**Review findings:** The independent review found two Important issues and no Critical or Minor
issues. First, a dispatcher callback could still execute after cancellation or a pre-entry timeout;
the fix adds an atomic pending/entered/abandoned guard and regression tests that release the queued
callback after the error. Second, mutators silently ignored default/enabled observation even though
`observe=false` was advertised; `setProp` and `invokeAction` now require explicit disabled
observation and otherwise return `unsupported-capability`. Endpoint, direct live, MCP live, and
README usage were updated. Re-review confirmed both findings resolved; 19 focused tests and the
complete 74-test MAUI run passed.

- [ ] **Step 4: Close and tag**

Check every box, set M15 and its charter to `done (2026-07-19)`, record final counts, and run:

```powershell
git add docs/plans/M15-maui-agent-investigation.md docs/roadmap.md docs/specs/2026-07-19-m15-maui-investigation-design.md
git diff --cached --check
git commit -m "docs(m15): close MAUI Windows agent"
git tag -a m15 -m "M15 MAUI logical agent and Windows backend"
git status --short
```

Expected: tag `m15` points to a green closing commit; concurrent non-M15 files remain untouched.
