# M15 MAUI Agent Investigation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use
> checkbox (`- [ ]`) syntax for tracking.

**Goal:** Determine, with pinned official source and executable evidence, how a logical-tree-first
`XamlMcp.Maui` agent can preserve the stable XamlMcp contract, then publish an implementation-ready
architecture and bounded platform stages.

**Architecture:** M15 adds no production agent. A standalone Windows MAUI executable under
`research/M15.Maui.Spikes` proves the shared logical object model and the first native backend;
pinned MAUI source classifies Android, iOS, and Mac Catalyst without claiming unexecuted support.
The evidence becomes a complete logical contract ledger, a four-platform capability matrix, a
transport threat model, and a final architecture that selects the first implementation platform.

**Tech Stack:** .NET SDK 10.0.301 or newer, .NET MAUI 10.0.80, C# 14, XAML, Windows App SDK through
the MAUI workload, `IVisualTreeElement`, `BindableObject`, `IElementHandler`, WinUI 3, JSON-lines
evidence, PowerShell, Context7 `/dotnet/maui/10.0.51` cross-checked against 10.0.80, and pinned
official Microsoft GitHub source.

## Global Constraints

- M15 is investigation and design only. Do not create `src/XamlMcp.Maui`, add a shipping MAUI
  project to `XamlMcp.slnx`, publish a NuGet package, or claim shipped MAUI support.
- Preserve `.mcp.json`, the malformed scratchpad path, `docs/plans/M18-packaging-release.md`, and
  every other pre-existing non-M15 change. Before each stage operation run `git status --short`
  and stage only paths named by that task.
- Research the current supported MAUI release at milestone start: .NET MAUI 10.0.80 on .NET 10.
  Record workload-manifest versions separately when the installed manifest is older than the
  package/source patch.
- Cover Windows, Android, iOS, and Mac Catalyst. Tizen and community backends are outside the
  Microsoft-supported platform set selected by the approved charter.
- The MAUI logical layer is the baseline. A logical `IVisualTreeElement` and its handler
  `PlatformView` are distinct objects and must never share or silently substitute a node id.
- Protocol version 1 remains stable for shipped Avalonia/WPF desktop agents. Recommend a new exact
  version only if a proof shows the initial logical-only MAUI stage cannot preserve v1 semantics.
- The first implementation stage must use one explicit platform and transport. Every other
  platform receives a bounded later milestone with an explicit dependency and live-proof gate.
- Keep logical and native capability classifications separate. An enabled platform capability
  requires a named live proof on that platform; source inspection alone can justify only planned,
  degraded, deferred, unsupported, or not-applicable status.
- Device transports require developer opt-in, per-launch credentials, bounded pre-authentication
  frames, one identified app/device, no credential logging, expiry/cleanup, and encryption unless
  traffic remains on loopback or a trusted forwarding channel.
- Cite current official documentation by URL and access date. Cite source claims by repository,
  tag or commit hash, file path, and line range. Cite executable claims by case id, command, OS,
  workload/package version, configuration, and captured JSON result.
- Similar concepts are not aliases: MAUI visual states are not Avalonia pseudo-classes, platform
  accessibility nodes are not logical MAUI nodes, and logical asset names are opaque identifiers
  rather than assumed absolute URIs.
- Every ledger row ends as `full`, `degraded`, `conditional`, `deferred`, `unsupported`, or
  `not-applicable`; every platform-matrix cell uses the corresponding explicit classification.
- Keep research cases deterministic after launch. Each case emits one JSON result, has a
  20-second outer watchdog, and exits nonzero when an assertion fails.

---

## File Structure

### Standalone research harness

- Create `research/M15.Maui.Spikes/M15.Maui.Spikes.csproj` — Windows-only MAUI 10.0.80 research
  executable, unpackaged and excluded from `XamlMcp.slnx`.
- Create `research/M15.Maui.Spikes/MauiProgram.cs`, `App.xaml`, and `App.xaml.cs` — DI attach proof,
  application/window lifecycle, command-line case selection, and deterministic shutdown.
- Create `research/M15.Maui.Spikes/MainPage.xaml` and `MainPage.xaml.cs` — fixture tree with bindable
  properties, resources, commands, semantics, navigation content, and handler-backed controls.
- Create `research/M15.Maui.Spikes/Platforms/Windows/App.xaml` and `App.xaml.cs` — unpackaged WinUI
  host generated from the current MAUI template and limited to startup plumbing.
- Create `research/M15.Maui.Spikes/SpikeCase.cs` and `SpikeRunner.cs` — case contract, structured
  evidence, timeout, JSON writing, and exit handling.
- Create focused files under `research/M15.Maui.Spikes/Cases/` for harness, logical tree,
  bindable values/resources/commands, handlers/lifecycle, Windows rendering/actions, assets, and
  observation.
- Create `research/M15.Maui.Spikes/run-spikes.ps1` — restore, build, unpackaged publish, case
  execution, artifact-root validation, and outer watchdog.
- Create `research/M15.Maui.Spikes/verify-contract-ledger.ps1` — regenerated shipping-contract
  inventory and pinned aggregate-hash check for the M15 ledger.

### Evidence and final design

- Create `docs/specs/2026-07-19-m15-maui-support-baseline.md` — supported platform/version table,
  workload/source pins, host requirements, and evidence rules.
- Create `docs/specs/2026-07-19-m15-maui-spike-findings.md` — reproducible Windows logical/native
  case results and source-backed non-Windows findings.
- Create `docs/specs/2026-07-19-m15-maui-contract-ledger.md` — complete stable-contract mapping for
  the MAUI logical baseline and platform-specific exceptions.
- Create `docs/specs/2026-07-19-m15-maui-platform-matrix.md` — Windows, Android, iOS, and Mac
  Catalyst classifications with no investigative placeholder cells.
- Create `docs/specs/2026-07-19-m15-maui-transport-security.md` — discovery/transport alternatives,
  threat models, chosen first transport, credentials, lifecycle, and bridge ownership.
- Create `docs/specs/2026-07-19-m15-maui-agent-design.md` — package boundaries, attach API, node
  identity, services, protocol decision, testing, CI, and staged implementation milestones.
- Modify `docs/specs/2026-07-19-m15-maui-investigation-design.md` — mark the charter completed and
  link all final outputs.
- Modify `docs/specs/2026-07-11-avalonia-ai-inspector-design.md` — amend only authoritative
  cross-framework decisions proved by M15.
- Modify `docs/framework-feature-matrix.md` — replace MAUI investigation cells with planned,
  deferred, or unsupported classifications; keep every MAUI feature unshipped.
- Modify `docs/roadmap.md` — track M15 and add bounded MAUI implementation stages without editing
  the user's untracked M18 plan.

---

### Task 1: Establish the supported release and source baseline

**Files:**
- Create: `docs/specs/2026-07-19-m15-maui-support-baseline.md`
- Modify: `docs/roadmap.md`

**Interfaces:**
- Consumes: approved M15 charter §§3, 8, and 10; Context7 `/dotnet/maui/10.0.51` cross-checked
  against pinned 10.0.80 source; official .NET
  MAUI supported-platform, lifecycle, workload, release, and deployment documentation.
- Produces: the exact package/source pins, target frameworks, platform floors, CI hosts, local
  workload inventory, and evidence standard used by every later task.

- [x] **Step 1: Capture the machine, workload, and repository baseline**

Run:

```powershell
dotnet --info
dotnet workload list
Get-ComputerInfo | Select-Object WindowsProductName, WindowsVersion, OsBuildNumber, OsArchitecture
git rev-parse HEAD
git status --short
```

Expected: SDK 10.0.301 or newer; Windows x64 build 26200 or newer; `maui-windows`, `android`, `ios`,
and `maccatalyst` workload components listed; all three pre-existing untracked paths recorded and
untouched.

- [x] **Step 2: Pin the official MAUI source without changing shipping projects**

Run:

```powershell
git clone --filter=blob:none --branch 10.0.80 https://github.com/dotnet/maui.git _reference/maui
git -C _reference/maui rev-parse HEAD
git -C _reference/maui describe --tags --exact-match
```

If `_reference/maui` exists, fetch tag `10.0.80` and check it out without deleting the clone.
Expected: the tag and commit are recorded; `_reference/` remains ignored.

- [x] **Step 3: Publish the four-platform support baseline**

Record a dated official link and pinned-source location for each of these decisions:

```text
framework/source: .NET MAUI 10.0.80
research SDK: .NET 10.0.301 or newer
Windows TFM: net10.0-windows10.0.19041.0; SupportedOSPlatformVersion 10.0.17763.0
Android TFM: net10.0-android; Microsoft-supported Android floor from the pinned release docs
iOS TFM: net10.0-ios; Microsoft-supported iOS floor from the pinned release docs
Mac Catalyst TFM: net10.0-maccatalyst; Microsoft-supported macOS/Catalyst floor from pinned docs
live research host: Windows for the first-stage logical and WinUI backend proof
future live hosts: configured Android emulator/device and macOS for iOS simulator/device and Mac Catalyst
```

Explain that the installed `maui-windows` manifest may report 10.0.20 while NuGet/source evidence
is pinned to 10.0.80; the research project pins `Microsoft.Maui.Controls` 10.0.80 explicitly and
records restore results.

- [x] **Step 4: Mark M15 in progress and commit the baseline**

Change the roadmap M15 status to `in progress (2026-07-19)`, then run:

```powershell
git status --short
git add docs/roadmap.md docs/specs/2026-07-19-m15-maui-support-baseline.md
git diff --cached --check
git commit -m "docs(m15): establish MAUI support baseline"
```

Expected: only the baseline and roadmap row are committed.

**Recorded deviation:** Context7 indexed 10.0.51, but Microsoft's current support policy listed
10.0.80 as the latest supported patch on 2026-07-19. Task 1 pinned tag 10.0.80 at
`f9b311be07682fbe1714a18eba44d85ef24180fe` and amended this plan in the baseline commit. The
10.0.51 Context7 API excerpts remain secondary evidence and require confirmation in 10.0.80 source.

### Task 2: Build the deterministic Windows MAUI spike harness

**Files:**
- Create: `research/M15.Maui.Spikes/M15.Maui.Spikes.csproj`
- Create: `research/M15.Maui.Spikes/MauiProgram.cs`
- Create: `research/M15.Maui.Spikes/App.xaml`
- Create: `research/M15.Maui.Spikes/App.xaml.cs`
- Create: `research/M15.Maui.Spikes/MainPage.xaml`
- Create: `research/M15.Maui.Spikes/MainPage.xaml.cs`
- Create: `research/M15.Maui.Spikes/Platforms/Windows/App.xaml`
- Create: `research/M15.Maui.Spikes/Platforms/Windows/App.xaml.cs`
- Create: `research/M15.Maui.Spikes/SpikeCase.cs`
- Create: `research/M15.Maui.Spikes/SpikeRunner.cs`
- Create: `research/M15.Maui.Spikes/Cases/HarnessSmokeCase.cs`
- Create: `research/M15.Maui.Spikes/run-spikes.ps1`

**Interfaces:**
- Consumes: Task 1 framework/TFM pins and the current `dotnet new maui` Windows template shape.
- Produces: `ISpikeCase.Id`, `ISpikeCase.RunAsync(SpikeContext, CancellationToken)`, one JSON record
  per case, a 15-second in-app timeout, a 20-second process watchdog, and reusable fixture lookup.

- [ ] **Step 1: Generate and reduce the current MAUI template**

Run:

```powershell
dotnet new maui -n M15.Maui.Spikes -o research/M15.Maui.Spikes
```

Reduce the generated project to `net10.0-windows10.0.19041.0`, pin
`Microsoft.Maui.Controls`/`Microsoft.Maui.Controls.Compatibility` to `10.0.80`, set
`WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`,
`SupportedOSPlatformVersion=10.0.17763.0`, and keep it outside `XamlMcp.slnx`. Remove generated
Android, iOS, and Mac Catalyst implementation folders from this executable; Task 5 covers them from
pinned source and named future live hosts.

- [ ] **Step 2: Add the structured case contract and runner**

Implement these exact interfaces:

```csharp
internal interface ISpikeCase
{
    string Id { get; }
    Task<IReadOnlyDictionary<string, object?>> RunAsync(
        SpikeContext context,
        CancellationToken cancellationToken);
}

internal sealed record SpikeContext(
    App App,
    Window Window,
    MainPage Page,
    IServiceProvider Services,
    string OutputPath);

internal sealed record SpikeResult(
    string CaseId,
    string Verdict,
    string FrameworkVersion,
    string Platform,
    IReadOnlyDictionary<string, object?> Evidence,
    string? Error);
```

`SpikeRunner` selects one exact `--case` id, rejects duplicate/unknown ids, links a 15-second
cancellation token, writes one camel-case JSON record atomically under `artifacts/m15`, and exits
with code 1 for a failed assertion or timeout.

- [ ] **Step 3: Create the deterministic fixture and smoke case**

The fixture must expose named `Grid`, `Label`, `Entry`, `Button`, `CheckBox`, `Slider`, `CollectionView`,
`ContentView`, and navigation content; page/application resources; one bound bindable property; one
read-only property; a command whose execution count is observable; semantic description and
automation id; and handler-change event capture. `harness-smoke` asserts the window/page exists,
the page has a handler and Windows `PlatformView`, UI dispatch succeeds, and the fixture names are
unique.

- [ ] **Step 4: Add the safe PowerShell runner**

`run-spikes.ps1` accepts `-Cases`, `-OutputDirectory`, and `-Configuration`; expands `all` to the
registered cases; refuses artifact and publish paths outside `artifacts/m15`; creates a fresh
publish directory; publishes self-contained unpackaged `win-x64`; launches each case with a
20-second watchdog; and fails on missing, duplicate, or non-pass JSON results.

- [ ] **Step 5: Prove the harness and commit it**

Run:

```powershell
pwsh -File research/M15.Maui.Spikes/run-spikes.ps1 -Cases harness-smoke -OutputDirectory artifacts/m15/harness
git status --short
git add research/M15.Maui.Spikes
git diff --cached --check
git commit -m "test(m15): add deterministic MAUI spike harness"
```

Expected: `harness-smoke` passes from unpackaged publish output; only the harness is committed.

### Task 3: Prove the MAUI logical contract

**Files:**
- Create: `research/M15.Maui.Spikes/Cases/LogicalTreeCase.cs`
- Create: `research/M15.Maui.Spikes/Cases/BindableValuesCase.cs`
- Create: `research/M15.Maui.Spikes/Cases/ResourcesCommandsSemanticsCase.cs`
- Create: `research/M15.Maui.Spikes/Cases/HandlerLifecycleCase.cs`
- Create: `docs/specs/2026-07-19-m15-maui-spike-findings.md`
- Modify: `research/M15.Maui.Spikes/SpikeRunner.cs`

**Interfaces:**
- Consumes: Task 2 fixture/case contract; `IApplication`, `IWindow`, `IVisualTreeElement`,
  `BindableObject`, `BindableProperty`, `Element.Handler`, `IElementHandler.VirtualView`, and
  `PlatformView` from pinned MAUI 10.0.80.
- Produces: case ids `logical-tree`, `bindable-values`, `resources-commands-semantics`, and
  `handler-lifecycle`, plus the shared logical classifications used by Tasks 5, 7, and 8.

- [ ] **Step 1: Prove roots, traversal, and snapshot identity inputs**

`logical-tree` asserts application windows, window page/content, `GetVisualChildren()`,
`GetVisualParent()`, navigation replacement, and stable object-reference identity within one
snapshot. It records template/handler-created children separately and proves that a logical element
and `Handler.PlatformView` are distinct references.

- [ ] **Step 2: Prove bindable-property read/write/clear semantics**

`bindable-values` covers registered-property enumeration from pinned public APIs, default/local/
bound values, `IsSet`, `GetValue`, `SetValue`, `ClearValue`, read-only rejection, binding preservation
or replacement, conversion boundaries for every `ValueDto` kind, and dispatcher affinity. Each
unsupported diagnostic detail is recorded as degraded rather than inferred from internal fields.

- [ ] **Step 3: Prove resources, commands, and semantic metadata**

`resources-commands-semantics` records element/page/application resource lookup and precedence,
merged dictionaries, dynamic-resource behavior, `ICommand.CanExecute`/`Execute`, named command-slot
discoverability, `AutomationId`, semantic description/hint/heading, and logical asset-name shape.
It explicitly proves MAUI visual states cannot satisfy pseudo-class or style-class predicates.

- [ ] **Step 4: Prove handler and navigation lifecycle boundaries**

`handler-lifecycle` captures `HandlerChanging`/`HandlerChanged`, `VirtualView`, `PlatformView`,
disconnect/reconnect, navigation removal/addition, and window destroy/recreate ordering. It records
which logical identity can survive each transition and requires a fresh native id whenever the
platform view reference changes.

- [ ] **Step 5: Run, document, and commit the logical evidence**

Run:

```powershell
pwsh -File research/M15.Maui.Spikes/run-spikes.ps1 -Cases logical-tree,bindable-values,resources-commands-semantics,handler-lifecycle -OutputDirectory artifacts/m15/logical
git add research/M15.Maui.Spikes docs/specs/2026-07-19-m15-maui-spike-findings.md
git diff --cached --check
git commit -m "research(m15): prove the MAUI logical contract"
```

Expected: all four cases pass; the findings cite each JSON record and exact pinned-source path.

### Task 4: Prove the first native backend and observation boundary

**Files:**
- Create: `research/M15.Maui.Spikes/Cases/WindowsBackendCase.cs`
- Create: `research/M15.Maui.Spikes/Cases/AssetsCase.cs`
- Create: `research/M15.Maui.Spikes/Cases/ObservationCase.cs`
- Modify: `research/M15.Maui.Spikes/SpikeRunner.cs`
- Modify: `docs/specs/2026-07-19-m15-maui-spike-findings.md`

**Interfaces:**
- Consumes: Task 3 logical/handler evidence and M14's pinned WinUI findings.
- Produces: case ids `windows-backend`, `assets`, and `observation`; the Windows native capability
  verdicts and settle-domain recommendation used by Tasks 7 and 8.

- [ ] **Step 1: Prove the Windows handler/native boundary**

`windows-backend` maps each fixture handler to its WinUI `FrameworkElement`, roots it through the
native window content/XamlRoot, and records popup boundaries, dispatcher ownership, UI Automation
peer/provider availability, supported action verbs, screenshot path/fidelity, and absence of an
honest MAUI-wide raw-input vocabulary. Reuse M14 evidence by citation; rerun only claims affected by
the MAUI handler boundary.

- [ ] **Step 2: Prove logical asset round-trip semantics**

`assets` opens one `MauiAsset` by logical filename through `FileSystem.OpenAppPackageFileAsync`,
records that enumeration is not supplied by the same public API, rejects rooted/traversal/remote
identifiers, and verifies content bytes and digest. The emitted identifier is treated as opaque and
round-trippable, never rewritten as an absolute URI.

- [ ] **Step 3: Prove the observation settle domain**

`observation` performs one logical property mutation, one child add/remove, one command mutation,
one handler replacement, and one rendered change. It samples before/after logical fingerprints on
the MAUI dispatcher, journals lifecycle events during the operation, and records whether the WinUI
render hash requires a second native-dispatch/render boundary. The final design must not claim one
settle window across platforms from this Windows-only result.

- [ ] **Step 4: Run and commit the Windows-native evidence**

Run:

```powershell
pwsh -File research/M15.Maui.Spikes/run-spikes.ps1 -Cases windows-backend,assets,observation -OutputDirectory artifacts/m15/windows-native
git add research/M15.Maui.Spikes docs/specs/2026-07-19-m15-maui-spike-findings.md
git diff --cached --check
git commit -m "research(m15): prove the MAUI Windows backend"
```

Expected: all three cases pass; fidelity limits are recorded as classifications, not hidden.

### Task 5: Complete the four-platform capability matrix

**Files:**
- Create: `docs/specs/2026-07-19-m15-maui-platform-matrix.md`
- Modify: `docs/specs/2026-07-19-m15-maui-spike-findings.md`

**Interfaces:**
- Consumes: Tasks 1, 3, and 4 evidence; pinned MAUI platform handlers/lifecycle/graphics/assets
  source; official Android, Apple, and Windows platform documentation.
- Produces: one classification for every charter §3 cell and every feature-matrix MAUI cell, plus
  a named live gate for each future enabled platform capability.

- [ ] **Step 1: Map Android from pinned source**

For roots/tree, bindable properties, Android `View` handler identity, screenshot, input,
accessibility/actions, assets, dispatcher/lifecycle, windows/dialogs, observation, `adb forward`,
and CI host, cite tag/commit/path/lines and record `full`, `degraded`, `conditional`, `deferred`,
`unsupported`, or `not-applicable`. Because M15 has no Android live host gate, no Android-native
cell may be `full`; every planned cell names its emulator and physical-device proof.

- [ ] **Step 2: Map iOS from pinned source**

Apply the same row set to UIKit handlers, scenes/windows, simulator/device forwarding, screenshots,
accessibility/actions, assets, main-thread dispatch, suspend/resume, and macOS CI. Keep simulator
and physical-device responsibilities separate and do not mark source-only claims supported.

- [ ] **Step 3: Map Mac Catalyst from pinned source**

Apply the same row set to the UIKit/AppKit boundary, Catalyst windows, screenshots, input,
accessibility/actions, assets, dispatcher/lifecycle, desktop discovery alternatives, and macOS CI.
Explicitly separate Mac Catalyst from unsupported direct macOS/AppKit MAUI claims.

- [ ] **Step 4: Reconcile Windows and shared logical rows**

Fill Windows cells from live Task 3/4 case ids. Shared logical rows may be planned across all four
platforms only when pinned MAUI source shows the same public API; each non-Windows platform still
names a future live conformance test before shipping.

- [ ] **Step 5: Verify and commit the matrix**

Run:

```powershell
rg -n "investigate|TBD|TODO|unknown|unresolved" docs/specs/2026-07-19-m15-maui-platform-matrix.md
git add docs/specs/2026-07-19-m15-maui-platform-matrix.md docs/specs/2026-07-19-m15-maui-spike-findings.md
git diff --cached --check
git commit -m "docs(m15): classify the MAUI platform matrix"
```

Expected: the scan has no classification placeholders; each non-Windows planned capability names
both simulator/emulator and physical-device responsibility where the behaviors can differ.

### Task 6: Decide transport, security, attach, and packaging

**Files:**
- Create: `docs/specs/2026-07-19-m15-maui-transport-security.md`
- Modify: `docs/specs/2026-07-19-m15-maui-spike-findings.md`

**Interfaces:**
- Consumes: desktop `XamlMcp.Agent.Hosting`, discovery schema v1, M13/M14 desktop hosting evidence,
  Task 5 platform constraints, MAUI builder/DI/lifecycle APIs, and official adb/Apple forwarding docs.
- Produces: chosen first transport, rejected/deferred alternatives, per-transport threat model,
  attach API shape, package split, trim/AOT policy, and reconnection ownership.

- [ ] **Step 1: Compare discovery and transport alternatives**

Score Windows named pipes, loopback TCP, forwarded TCP through `adb forward`, Apple simulator
forwarding, physical Apple-device forwarding, and LAN TCP against authentication, encryption,
device/process identity, firewall/local-network permissions, suspend/resume, stale cleanup,
debugger tooling, and MCP bridge ownership.

- [ ] **Step 2: Select the first implementation transport**

Select Windows desktop named pipes and discovery schema v1 for the first MAUI implementation stage
because it reuses the proved desktop threat model and requires no device bridge. Mobile TCP remains
outside the first stage; Android is the first device-transport stage and must bind app-side TCP to
loopback behind `adb forward` with the existing per-launch token and pre-auth frame cap.

- [ ] **Step 3: Write explicit threat models**

For each candidate transport, enumerate assets, trust boundary, entry points, abuse cases, controls,
residual risk, credential provisioning/expiry, reconnect behavior, and cleanup. Reject unauthenticated
LAN listeners, reusable checked-in tokens, target selection by display name alone, and credentials
in discovery tool output or logs. Apple device transport stays deferred until an encrypted trusted
forwarding path is proved on a physical device.

- [ ] **Step 4: Decide attach and package boundaries**

Specify `MauiAppBuilder.UseXamlMcp(Action<MauiAgentOptions>?)` under consumer `#if DEBUG`, DI-owned
lifetime, application/window lifecycle registration, and idempotent startup. Select a small
`XamlMcp.Maui` logical package plus platform packages beginning with `XamlMcp.Maui.Windows`; keep
reflection-free public API paths by default, document trim annotations for any unavoidable lookup,
and require trimmed release-publish plus NativeAOT analysis in each platform implementation stage.

- [ ] **Step 5: Commit the transport/security decision**

Run:

```powershell
git add docs/specs/2026-07-19-m15-maui-transport-security.md docs/specs/2026-07-19-m15-maui-spike-findings.md
git diff --cached --check
git commit -m "docs(m15): design MAUI transport and security"
```

Expected: every transport has a threat model and disposition; first-stage attach/package choices
contain no open branch.

### Task 7: Complete the contract ledger and protocol recommendation

**Files:**
- Create: `docs/specs/2026-07-19-m15-maui-contract-ledger.md`
- Create: `research/M15.Maui.Spikes/verify-contract-ledger.ps1`
- Modify: `docs/specs/2026-07-19-m15-maui-spike-findings.md`

**Interfaces:**
- Consumes: current shipping Protocol/RPC/capability/tool-description source and Tasks 3–6 evidence.
- Produces: complete source-shaped inventory, aggregate hash, classification for every member, and
  one exact protocol-version recommendation consumed by Task 8.

- [ ] **Step 1: Generate the shipping contract inventory**

Adapt the M14 verifier to enumerate all public DTO members and constants under
`src/XamlMcp.Protocol`, all RPC names handled by both shipping endpoints, every `CapabilitiesDto`
member, all action verbs, key-vocabulary entries, and every MCP tool/schema field. Sort normalized
entries and compute SHA-256; do not copy M14's historical hash.

- [ ] **Step 2: Classify every contract family and generated member**

For each logical baseline member record its MAUI API path, classification, platform exceptions,
evidence id/source, typed-error behavior, and future live gate. Native-only members name the backend
and cannot weaken a logical response. The ledger explicitly covers identity, tree/search/ancestors,
properties/mutation, styles/resources, screenshots, input, actions/commands, assets, observation,
hosting/discovery, limits, and every DTO field.

- [ ] **Step 3: Decide protocol version and node-layer semantics**

Recommend protocol v1 for the initial logical-only Windows stage: `tree.scope=logical`, every
returned node is a MAUI logical object, native nodes are not exposed, and node refs remain
snapshot-scoped. Reserve a protocol-v2 design gate for any later native-node surface because v1 has
no layer discriminator; never encode a layer into type/name strings or alias a `PlatformView` id.

- [ ] **Step 4: Verify coverage and commit the ledger**

Run:

```powershell
pwsh -File research/M15.Maui.Spikes/verify-contract-ledger.ps1
rg -n "TBD|TODO|unknown|unresolved" docs/specs/2026-07-19-m15-maui-contract-ledger.md
git add research/M15.Maui.Spikes/verify-contract-ledger.ps1 docs/specs/2026-07-19-m15-maui-contract-ledger.md docs/specs/2026-07-19-m15-maui-spike-findings.md
git diff --cached --check
git commit -m "docs(m15): complete the MAUI contract ledger"
```

Expected: verifier exits zero, reports the current entry count/hash, and the placeholder scan is
empty.

### Task 8: Publish the MAUI architecture and bounded implementation stages

**Files:**
- Create: `docs/specs/2026-07-19-m15-maui-agent-design.md`
- Modify: `docs/specs/2026-07-19-m15-maui-investigation-design.md`
- Modify: `docs/specs/2026-07-11-avalonia-ai-inspector-design.md`
- Modify: `docs/framework-feature-matrix.md`
- Modify: `docs/roadmap.md`

**Interfaces:**
- Consumes: all M15 evidence documents and the v1/logical-only recommendation from Task 7.
- Produces: implementation-ready component boundaries, capability source of truth, tests/CI,
  documentation amendments, and four bounded roadmap stages.

- [ ] **Step 1: Write the final package and service architecture**

Define common logical services for dispatch, roots/registry, tree/search, bindable properties/value
codec, resources, command actions, assets, observation, and endpoint mapping; Windows services for
WinUI screenshots/provider actions/native windows; explicit logical node registry; DI attach and
shutdown; capability single-sourcing; error mapping; and desktop hosting reuse. Native nodes remain
outside the first implementation.

- [ ] **Step 2: Write the testing and CI architecture**

Name cross-platform logical unit contracts, handler lifecycle tests, Windows live host, Android
emulator and physical-device gates, iOS simulator and physical-device gates, Mac Catalyst live
gate, screenshot/input proofs for each advertised backend, transport auth/reconnect tests, real MCP
workflow, fresh-template package gates, trim analysis, and host-specific CI jobs. A capability stays
off until its named live gate passes.

- [ ] **Step 3: Add bounded follow-on milestones without colliding with M18**

Add these roadmap stages after the user's packaging milestone number:

```text
M19 — MAUI logical agent + Windows backend
M20 — MAUI Android transport + backend
M21 — MAUI iOS transport + backend
M22 — MAUI Mac Catalyst transport + backend
```

M19 depends on M13, M14, and M15 and ships v1 logical nodes over desktop named pipes. M20 depends
on M19 and proves `adb forward`, emulator, and physical device. M21 depends on M19 and a proved
encrypted Apple-device forwarding path. M22 depends on M19 and may reuse M21's UIKit work while
retaining an independent Catalyst live/package gate. If M18 is not yet committed, insert an M18
reservation for packaging/release that matches `docs/plans/M18-packaging-release.md` without
staging or editing that user-owned file.

- [ ] **Step 4: Amend authoritative and living documentation**

Mark the M15 charter completed and link all outputs; amend only cross-framework identity,
transport, and protocol decisions in the authoritative design; replace MAUI `I` cells with
evidence-backed `P`, `U`, or platform-deferred notes; and keep every MAUI feature unshipped.

- [ ] **Step 5: Self-review and commit the architecture set**

Run:

```powershell
rg -n "TBD|TODO|unknown|unresolved|production-ready|shipped" docs/specs/2026-07-19-m15-maui-agent-design.md docs/specs/2026-07-19-m15-maui-investigation-design.md docs/specs/2026-07-19-m15-maui-platform-matrix.md docs/framework-feature-matrix.md docs/roadmap.md
pwsh -File research/M15.Maui.Spikes/verify-contract-ledger.ps1
git diff --check
git status --short
git add docs/specs/2026-07-19-m15-maui-agent-design.md docs/specs/2026-07-19-m15-maui-investigation-design.md docs/specs/2026-07-11-avalonia-ai-inspector-design.md docs/framework-feature-matrix.md docs/roadmap.md
git diff --cached --check
git commit -m "docs(m15): design the MAUI agent implementation"
```

Expected: no placeholder or false shipped-support claim; all eleven charter deliverables and every
enabled future capability have a named proof.

### Task 9: Run gates and close M15

**Files:**
- Modify: `docs/plans/M15-maui-agent-investigation.md`
- Modify: `docs/roadmap.md`

**Interfaces:**
- Consumes: all M15 commits and the preserved shared worktree.
- Produces: verified milestone record, closing commit, and annotated `m15` tag.

- [ ] **Step 1: Run the full M15 evidence and regression matrix**

Run:

```powershell
pwsh -File research/M15.Maui.Spikes/run-spikes.ps1 -Cases all -OutputDirectory artifacts/m15/final
pwsh -File research/M15.Maui.Spikes/verify-contract-ledger.ps1
dotnet build XamlMcp.slnx -c Release
dotnet test
dotnet test -p:AvaloniaTestVersion=12.1.0
```

Expected: every asserted Windows MAUI case passes from fresh self-contained unpackaged output; the
ledger verifier passes; shipping Release build and both Avalonia test legs pass, including WPF and
Driver projects.

- [ ] **Step 2: Run verification and cumulative review gates**

Exercise the MAUI publish from a fresh directory outside its project tree, inspect the produced
JSON evidence, and review `m14..HEAD` restricted to M15 paths with both repository review workflows.
Record each finding in this plan as fixed or rejected with evidence.

- [ ] **Step 3: Check every exit criterion**

Confirm all plan boxes are checked; every logical contract member has a classification; all four
platform columns contain classifications; first platform/transport, node identity, security,
attach/package, protocol, live proofs, CI, and M19–M22 dependencies are explicit; reviewers approve
the cumulative design.

- [ ] **Step 4: Close and tag the milestone**

Change the roadmap status to `done (2026-07-19)`, add the final command counts/results and review
record beneath this task, then run:

```powershell
git status --short
git add docs/plans/M15-maui-agent-investigation.md docs/roadmap.md
git diff --cached --check
git commit -m "docs(m15): close MAUI agent investigation"
git tag -a m15 -m "M15 MAUI agent investigation and design"
git status --short
```

Expected: the closing commit contains only plan/roadmap closeout; tag `m15` points to it; all
pre-existing non-M15 untracked paths remain untouched unless their owner committed them.
