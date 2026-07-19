# M14 WinUI Agent Investigation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use
> checkbox (`- [ ]`) syntax for tracking.

**Goal:** Determine, with official-source and executable evidence, whether a future
`XamlMcp.WinUI` agent can preserve the stable XamlMcp desktop contract, then publish an
implementation-ready architecture and bounded follow-on milestone.

**Architecture:** M14 adds no production agent. A standalone `research/M14.WinUI.Spikes` app proves
the risky WinUI 3 behaviors without joining `XamlMcp.slnx`; evidence is normalized into a complete
contract ledger and a separate final architecture document. Research starts against the current
Windows App SDK 2.x servicing line and explicitly compares the 1.8 maintenance line only when that
comparison can lower the support floor without weakening a required contract path.

**Tech Stack:** .NET 10, C#, WinUI 3, Windows App SDK 2.3.1, Windows SDK
`10.0.26100.0`, xUnit-free executable spike assertions, self-contained unpackaged deployment,
`DispatcherQueue`, Microsoft.UI.Xaml, UI Automation providers, JSON evidence files, PowerShell,
and official Microsoft Learn/GitHub source.

## Global Constraints

- M14 is investigation and design only. Do not create `src/XamlMcp.WinUI`, add a WinUI project to
  `XamlMcp.slnx`, publish a NuGet package, or claim shipped WinUI support.
- Preserve all concurrent M12/M13 changes. Before every stage operation run `git status --short`
  and stage only the M14 paths named by that task.
- Treat protocol version 1 as stable for the Avalonia/WPF desktop in-process scope. Recommend
  version 2 only when a WinUI proof shows that version 1 cannot preserve an existing semantic.
- Use only stable Windows App SDK APIs for a proposed production path. Experimental APIs may be
  recorded as rejected alternatives but never define the support floor.
- Use the latest supported patch of the selected Windows App SDK line. At milestone start the
  current 2.x patch is `2.3.1`; the comparison maintenance patch is `1.8.260710003`.
- Use `net10.0-windows10.0.26100.0` for research executables with
  `SupportedOSPlatformVersion=10.0.17763.0`; record separately whether the eventual production agent
  can remain `net8.0-windows10.0.26100.0` with the same runtime floor.
- Test self-contained unpackaged execution with `<WindowsPackageType>None</WindowsPackageType>`.
  MSIX/package identity and signing are not development or M14 gates.
- Cite current official documentation by URL and access date. Cite source claims by repository,
  commit hash, file path, and line range. Cite executable claims by spike case id, command, OS
  build, package version, configuration, and captured result.
- Similar concepts are not aliases: WinUI visual states never become Avalonia pseudo-classes, and
  content relationships never silently become a complete logical tree.
- Every ledger row ends as `full`, `degraded`, `conditional`, or `unsupported`; no unresolved or
  speculative cell may remain at closeout.
- Keep research code deterministic and non-interactive after launch. Each case writes one JSON
  record and exits nonzero on failed assertions.

---

## File Structure

### Standalone research harness

- Create `research/M14.WinUI.Spikes/M14.WinUI.Spikes.csproj` — unpackaged WinUI executable pinned
  to Windows App SDK 2.3.1 and excluded from the shipping solution.
- Create `research/M14.WinUI.Spikes/App.xaml` and `App.xaml.cs` — WinUI application lifecycle and
  command-line case selection.
- Create `research/M14.WinUI.Spikes/MainWindow.xaml` and `MainWindow.xaml.cs` — stable fixture tree
  containing resources, styles, visual states, automation peers, popups, and asset references.
- Create `research/M14.WinUI.Spikes/SpikeCase.cs` — case interface and structured result schema.
- Create `research/M14.WinUI.Spikes/SpikeRunner.cs` — serialized case execution, timeout, JSON
  output, and process exit code.
- Create focused files under `research/M14.WinUI.Spikes/Cases/` for lifecycle/tree, dependency
  properties, rendering, input/actions, assets/deployment, and observation cases.
- Create `research/M14.WinUI.Spikes/run-spikes.ps1` — build, publish, and run the named unpackaged
  case matrix.

### Evidence and design

- Create `docs/specs/2026-07-19-m14-winui-support-baseline.md` — release lifecycle, source pins,
  target-platform floor, package mode constraints, and selected support line.
- Create `docs/specs/2026-07-19-m14-winui-spike-findings.md` — reproducible result table and detailed
  findings keyed by spike case id.
- Create `docs/specs/2026-07-19-m14-winui-contract-ledger.md` — complete M10-schema mapping of every
  shipping contract member to WinUI.
- Create `docs/specs/2026-07-19-m14-winui-agent-design.md` — final package, service, attach, hosting,
  capability, protocol, testing, and packaging design.
- Modify `docs/specs/2026-07-19-m14-winui-investigation-design.md` — mark the charter completed and
  link its outputs and record the unpackaged-only implementation decision.
- Modify `docs/specs/2026-07-11-avalonia-ai-inspector-design.md` — add only decisions that amend the
  authoritative cross-framework design.
- Modify `docs/framework-feature-matrix.md` — replace M14 investigation placeholders with the final
  WinUI classifications while keeping every item unshipped.
- Modify `docs/roadmap.md` — track M14 state and add the bounded WinUI implementation milestone.

---

### Task 1: Establish the supported release and source baseline

**Files:**
- Create: `docs/specs/2026-07-19-m14-winui-support-baseline.md`
- Modify: `docs/roadmap.md`

**Interfaces:**
- Consumes: M14 charter §5; Microsoft Windows App SDK release channels, releases, deployment, and
  system-requirements documentation.
- Produces: exact package versions, target frameworks, OS floor, source commits, deployment modes,
  and the decision rule used by every later task.

- [x] **Step 1: Capture the machine and repository baseline**

Run:

```powershell
dotnet --info
Get-ComputerInfo | Select-Object WindowsProductName, WindowsVersion, OsBuildNumber, OsArchitecture
git rev-parse HEAD
git status --short
```

Expected: .NET SDK 10.0.301 or newer; Windows x64 build 26200 or newer; repository HEAD and all
pre-existing non-M14 changes recorded in the support-baseline document.

- [x] **Step 2: Pin official framework sources without changing the shipping worktree**

Run:

```powershell
git clone --filter=blob:none https://github.com/microsoft/WindowsAppSDK.git _reference/WindowsAppSDK
git -C _reference/WindowsAppSDK checkout v2.3.1
git clone --filter=blob:none https://github.com/microsoft/microsoft-ui-xaml.git _reference/microsoft-ui-xaml
git -C _reference/microsoft-ui-xaml rev-parse HEAD
```

If either directory already exists, run `git -C <directory> fetch --tags origin` and check out the
named Windows App SDK tag; never delete or overwrite an existing clone. Expected: both commit hashes
are recorded; `_reference/` remains ignored.

- [x] **Step 3: Write the support decision with official evidence**

Record these explicit conclusions and their dated official links:

```text
research package: Microsoft.WindowsAppSDK 2.3.1
comparison line: Microsoft.WindowsAppSDK 1.8.260710003
research TFM: net10.0-windows10.0.26100.0
candidate agent TFM: net8.0-windows10.0.26100.0
SupportedOSPlatformVersion: 10.0.17763.0
OS API floor: Windows 10 version 1809 (build 17763)
supported validation OS: Microsoft-supported Windows releases only
deployment cell: unpackaged self-contained
```

Select the 2.x line as the default floor because it is the Current release through 2027-04-29.
Retain 1.8 only if all later spike projects compile and pass unchanged on 1.8 and accepting its
near-term servicing end does not create a release-time unsupported dependency.

- [x] **Step 4: Mark M14 in progress and commit the baseline**

Change the roadmap M14 status to `in progress (2026-07-19)`. Then run:

```powershell
git status --short
git add docs/roadmap.md docs/specs/2026-07-19-m14-winui-support-baseline.md
git diff --cached --check
git commit -m "docs(m14): establish WinUI support baseline"
```

Expected: the commit contains only the roadmap row and support-baseline document.

### Task 2: Build the deterministic WinUI spike harness

**Files:**
- Create: `research/M14.WinUI.Spikes/M14.WinUI.Spikes.csproj`
- Create: `research/M14.WinUI.Spikes/App.xaml`
- Create: `research/M14.WinUI.Spikes/App.xaml.cs`
- Create: `research/M14.WinUI.Spikes/MainWindow.xaml`
- Create: `research/M14.WinUI.Spikes/MainWindow.xaml.cs`
- Create: `research/M14.WinUI.Spikes/SpikeCase.cs`
- Create: `research/M14.WinUI.Spikes/SpikeRunner.cs`
- Create: `research/M14.WinUI.Spikes/Cases/HarnessSmokeCase.cs`
- Create: `research/M14.WinUI.Spikes/run-spikes.ps1`

**Interfaces:**
- Consumes: Task 1 package and platform pins.
- Produces: `ISpikeCase.Id`, `ISpikeCase.RunAsync(SpikeContext, CancellationToken)`, JSON-lines result
  files, a 15-second per-case timeout, and a reusable command for later proof tasks.

- [x] **Step 1: Create the standalone project and fixture shell**

Use a `Microsoft.NET.Sdk` WinExe project with `UseWinUI=true`, `WindowsPackageType=None`,
`WindowsAppSDKSelfContained=true`, `Platforms=x64`, and a `Microsoft.WindowsAppSDK` 2.3.1 package
reference. Do not add it to `XamlMcp.slnx`.

- [x] **Step 2: Add a deliberately failing harness smoke case**

Create `HarnessSmokeCase` with id `harness-smoke` that asserts the app has a non-null
`DispatcherQueue`, one activated `MainWindow`, a non-null `XamlRoot`, and execution on the window's
thread. Temporarily invert the `XamlRoot` assertion.

- [x] **Step 3: Run the smoke case and verify the failure record**

Run:

```powershell
dotnet run --project research/M14.WinUI.Spikes/M14.WinUI.Spikes.csproj -- harness-smoke artifacts/m14/harness-failing.jsonl
```

Expected: exit code 1 and one JSON record containing `caseId=harness-smoke`, `passed=false`, package
version, OS build, deployment mode, elapsed milliseconds, and the failed assertion.

- [x] **Step 4: Restore the correct assertion and verify deterministic success**

Run the same command twice after restoring the assertion. Expected: both runs exit 0, each output
contains one passing record, and the schema and case ordering match.

- [x] **Step 5: Add the PowerShell matrix runner and commit**

`run-spikes.ps1` accepts `-Cases`, `-Deployment unpackaged`, and `-OutputDirectory`; it
builds once, runs cases serially, and propagates a nonzero exit code. Then run:

```powershell
pwsh -File research/M14.WinUI.Spikes/run-spikes.ps1 -Cases harness-smoke -Deployment unpackaged -OutputDirectory artifacts/m14/harness
git status --short
git add research/M14.WinUI.Spikes
git diff --cached --check
git commit -m "test(m14): add deterministic WinUI spike harness"
```

Expected: smoke passes; no `bin`, `obj`, or result artifact is staged.

### Task 3: Prove lifecycle, dispatcher, window, popup, and tree semantics

**Files:**
- Create: `research/M14.WinUI.Spikes/Cases/LifecycleAndWindowsCase.cs`
- Create: `research/M14.WinUI.Spikes/Cases/DispatcherCase.cs`
- Create: `research/M14.WinUI.Spikes/Cases/TreeAndPopupCase.cs`
- Create: `docs/specs/2026-07-19-m14-winui-spike-findings.md`

**Interfaces:**
- Consumes: Task 2 runner and fixture; `Microsoft.UI.Xaml.Application`, `Window`, `XamlRoot`,
  `VisualTreeHelper`, `Popup`, and `DispatcherQueue`.
- Produces: evidence for roots, snapshot identity boundaries, visual/content traversal, popup roots,
  serialized dispatch, cancellation, and timeout classification.

- [x] **Step 1: Write failing assertions for root and popup completeness**

Create two windows and nested `Popup`/`MenuFlyout` fixtures. Assert that the proposed registry sees
both windows, open popup roots, popup close events, no duplicates, and no unsupported global-window
assumption. First run before implementing the registry must fail with missing secondary/popup roots.

- [x] **Step 2: Implement the minimal research registries and rerun**

Use explicit attach-time `Window` registration plus per-`XamlRoot` popup discovery/event tracking;
do not use reflection or a process-global WinUI window collection. Expected: `lifecycle-windows` and
`tree-popup` pass for open, close, detach, and duplicate suppression.

- [x] **Step 3: Prove dispatcher timeout branches**

Exercise enqueue-before-start cancellation, queued work that never starts before 250 ms, work that
starts and exceeds 250 ms, normal completion, and app shutdown. Record which cases can be cancelled
and which require `outcome-indeterminate`; do not infer cancellation from the Boolean return of
`TryEnqueue`.

- [x] **Step 4: Record official/source and executable evidence**

For each claim add an evidence row with public API URL, pinned source location, case id, command,
and result. Explicitly classify `TreeRequest.Scope=logical`; if WinUI lacks a complete distinct
logical-tree API, mark it degraded or version-breaking rather than substituting the visual tree.

- [x] **Step 5: Verify and commit the first risk slice**

Run:

```powershell
pwsh -File research/M14.WinUI.Spikes/run-spikes.ps1 -Cases lifecycle-windows,dispatcher,tree-popup -Deployment unpackaged -OutputDirectory artifacts/m14/roots
git add research/M14.WinUI.Spikes/Cases/LifecycleAndWindowsCase.cs research/M14.WinUI.Spikes/Cases/DispatcherCase.cs research/M14.WinUI.Spikes/Cases/TreeAndPopupCase.cs docs/specs/2026-07-19-m14-winui-spike-findings.md
git diff --cached --check
git commit -m "test(m14): prove WinUI roots dispatch and popup behavior"
```

Expected: every named case passes or contains an intentional, asserted unsupported/degraded verdict;
the findings document contains no claim without a case or source citation.

### Task 4: Prove properties, value sources, styles, resources, and visual-state boundaries

**Files:**
- Create: `research/M14.WinUI.Spikes/Cases/DependencyPropertiesCase.cs`
- Create: `research/M14.WinUI.Spikes/Cases/StylesResourcesStatesCase.cs`
- Modify: `research/M14.WinUI.Spikes/MainWindow.xaml`
- Modify: `docs/specs/2026-07-19-m14-winui-spike-findings.md`

**Interfaces:**
- Consumes: dependency-property metadata, `ReadLocalValue`, property descriptors/metadata available
  to C#, `ResourceDictionary`, theme dictionaries, `VisualStateManager`, and the M10 normalized
  source categories.
- Produces: exact property enumeration/mutation path, honest source-fidelity verdict, resource
  precedence, style degradation, and an explicit visual-state non-alias decision.

- [x] **Step 1: Add fixture states and failing source-category assertions**

Cover default, local, style, theme, inherited-like, binding/expression, animation, attached,
read-only, and cleared values. Require the proposed mapping to distinguish only categories the
public API and proof can establish; the first run must fail where WPF-style source detail was
assumed.

- [x] **Step 2: Implement the public-API property inventory and mutation proof**

Enumerate the dependency properties reachable through stable metadata APIs, retain owner/name
identity, call `ReadLocalValue` where relevant, set and clear writable values, and record omissions.
Expected: round trips pass for the shared `ValueKind` vocabulary; unavailable source categories
produce a deterministic degraded label rather than a fabricated priority.

- [x] **Step 3: Prove resource, theme, style, and visual-state behavior**

Exercise element, ancestor, application, merged, and theme resources; active and inactive visual
states; setters and theme changes. Assert that pseudo-class capabilities remain false and record
whether a future additive `visual-state` feature deserves a separate design.

- [x] **Step 4: Verify and commit the property-system slice**

Run:

```powershell
pwsh -File research/M14.WinUI.Spikes/run-spikes.ps1 -Cases dependency-properties,styles-resources-states -Deployment unpackaged -OutputDirectory artifacts/m14/properties
git add research/M14.WinUI.Spikes docs/specs/2026-07-19-m14-winui-spike-findings.md
git diff --cached --check
git commit -m "test(m14): classify WinUI property and resource fidelity"
```

Expected: both cases pass their full/degraded/unsupported assertions; no visual state is reported as
a pseudo-class.

### Task 5: Prove rendering, input, automation-provider actions, and commands

**Files:**
- Create: `research/M14.WinUI.Spikes/Cases/RenderingCase.cs`
- Create: `research/M14.WinUI.Spikes/Cases/InputCase.cs`
- Create: `research/M14.WinUI.Spikes/Cases/AutomationAndCommandsCase.cs`
- Modify: `research/M14.WinUI.Spikes/MainWindow.xaml`
- Modify: `docs/specs/2026-07-19-m14-winui-spike-findings.md`

**Interfaces:**
- Consumes: `RenderTargetBitmap`, routed input events and stable input injection APIs, automation
  peers/providers, `ICommand`, and XamlRoot/window geometry.
- Produces: screenshot coverage/caveats, per-input-mechanism capability decisions, action pattern
  map, command-slot behavior, and observation hooks used by Task 7.

- [x] **Step 1: Add failing render assertions**

Capture visible window content, one element, open popup content, hidden content, detached content,
transparent/background variants, DPI/scaling, and a forced byte limit. Validate PNG signature,
dimensions, alpha/background pixels, and the expected failure for unsupported detached capture.

- [x] **Step 2: Implement and classify the stable render paths**

Use only public stable APIs. Account for the Windows App SDK 1.8 servicing fix that cancels
`RenderTargetBitmap.RenderAsync` when a target leaves the tree. Expected: supported captures pass;
hidden, detached, native-airspace, or popup limitations are recorded as explicit degradation/error
paths.

- [x] **Step 3: Prove input event semantics rather than event delivery alone**

For click, move, wheel, key, and type, compare routed handler delivery, focus, hit testing, capture,
control state, and reported mechanism. Keep `input-raw=false` unless a stable in-process API proves
genuine input-pipeline behavior; synthetic routed events must use a distinct mechanism label.

- [x] **Step 4: Prove action providers and commands**

Exercise invoke, toggle, value, range value, expand/collapse, selection, and scroll providers plus
`ICommand` discovery/execution with `CanExecute` true, false, and ambiguous slots. Record any WinUI
provider interface that cannot be obtained or invoked in process.

- [x] **Step 5: Verify and commit the interaction slice**

Run:

```powershell
pwsh -File research/M14.WinUI.Spikes/run-spikes.ps1 -Cases rendering,input,automation-commands -Deployment unpackaged -OutputDirectory artifacts/m14/interaction
git add research/M14.WinUI.Spikes docs/specs/2026-07-19-m14-winui-spike-findings.md
git diff --cached --check
git commit -m "test(m14): prove WinUI render and interaction paths"
```

Expected: all cases exit 0 with asserted capability verdicts; event receipt alone never counts as
raw-input proof.

### Task 6: Prove unpackaged assets and deployment

**Files:**
- Create: `research/M14.WinUI.Spikes/Cases/AssetsCase.cs`
- Create: `research/M14.WinUI.Spikes/Assets/text-fixture.txt`
- Create: `research/M14.WinUI.Spikes/Assets/binary-fixture.bin`
- Modify: `research/M14.WinUI.Spikes/run-spikes.ps1`
- Modify: `docs/specs/2026-07-19-m14-winui-spike-findings.md`

**Interfaces:**
- Consumes: package identity preflight, Windows App SDK bootstrapper/automatic initialization, and
  self-contained unpackaged output.
- Produces: emitted opaque asset identifiers that round-trip without package identity, enumeration
  limits, and fresh-machine unpackaged installation assumptions.

- [x] **Step 1: Add known asset round-trip assertions**

Include XAML, text, image, and binary assets. Assert exact bytes, MIME classification, caps, missing
asset errors, traversal rejection, and round-trip of every identifier emitted by enumeration.

- [x] **Step 2: Run the unpackaged self-contained cell**

Publish and run with `WindowsPackageType=None` and `WindowsAppSDKSelfContained=true`. Expected: the
app starts without package identity, records bootstrap/runtime behavior, and either proves asset
enumeration/open or classifies enumeration as unsupported while known identifiers remain openable.

- [x] **Step 3: Verify the unpackaged deployment and commit**

Run:

```powershell
pwsh -File research/M14.WinUI.Spikes/run-spikes.ps1 -Cases assets -Deployment unpackaged -OutputDirectory artifacts/m14/assets-unpackaged
git status --short
git add research/M14.WinUI.Spikes docs/specs/2026-07-19-m14-winui-spike-findings.md
git diff --cached --check
git commit -m "test(m14): prove WinUI deployment and asset semantics"
```

Expected: the self-contained cell passes without package identity, and no generated publish output
is tracked. Packaged distribution is deferred because the initial agent targets unpackaged desktop
development.

### Task 7: Prove observation and desktop-hosting compatibility

**Files:**
- Create: `research/M14.WinUI.Spikes/Cases/ObservationCase.cs`
- Create: `research/M14.WinUI.Spikes/Cases/HostingBoundaryCase.cs`
- Modify: `docs/specs/2026-07-19-m14-winui-spike-findings.md`

**Interfaces:**
- Consumes: prior tree, property, popup, render, and dispatcher proofs plus
  `XamlMcp.Agent.Hosting.IAgentEndpoint`'s framework-neutral shape.
- Produces: settle/quiescence verdict, top-level journal design, fingerprint sources, attach API
  requirements, and a yes/no hosting reuse decision.

- [x] **Step 1: Add observation sequence assertions**

Exercise add/remove, property change, render-only change, popup open/close inside one settle window,
window activate/show/close, continual animation, settle 0/default/max, cancellation, and shutdown.
Assert ordered top-level journal entries and bounded fingerprints.

- [x] **Step 2: Implement the smallest honest settle-domain experiment**

Use the app `DispatcherQueue`, render completion, and explicit window/popup journals. Record whether
one in-process WinUI app can provide the same meaning as version-1 `observe`; if quiescence cannot be
bounded honestly, specify the exact version/capability change required.

- [x] **Step 3: Compile-check the hosting boundary without building an agent**

Reference `XamlMcp.Agent.Hosting` only from a research case, implement a fake WinUI endpoint, start
the named-pipe host, authenticate, call `getCapabilities`, and stop. No UI service implementation
belongs in Hosting. Expected: reuse passes unchanged or the findings name the exact framework-free
hosting change M13 must expose.

- [x] **Step 4: Verify and commit the observation/hosting slice**

Run:

```powershell
pwsh -File research/M14.WinUI.Spikes/run-spikes.ps1 -Cases observation,hosting-boundary -Deployment unpackaged -OutputDirectory artifacts/m14/observation
git add research/M14.WinUI.Spikes docs/specs/2026-07-19-m14-winui-spike-findings.md
git diff --cached --check
git commit -m "test(m14): prove WinUI observation and hosting boundaries"
```

Expected: both cases exit 0 with explicit full/degraded/version-breaking conclusions.

### Task 8: Complete the WinUI contract ledger and protocol recommendation

**Files:**
- Create: `docs/specs/2026-07-19-m14-winui-contract-ledger.md`
- Modify: `docs/specs/2026-07-19-m14-winui-support-baseline.md`
- Modify: `docs/specs/2026-07-19-m14-winui-spike-findings.md`

**Interfaces:**
- Consumes: the complete M10 ledger schema, current source inventory, all M14 evidence, and the M13
  baseline available at execution time.
- Produces: a row-complete WinUI classification, capability/degradation table, support-floor
  decision, and protocol version recommendation.

- [x] **Step 1: Generate the mechanical coverage index from the shipping source**

Inventory every public DTO field, enum value, error number/name, JSON-RPC method, capability key,
MCP tool parameter, discovery field, hosting seam, and Driver boundary exactly as M10 §2 does.
Diff the generated member list against the ledger rows; the command must exit nonzero for omissions.

- [x] **Step 2: Fill every ledger row from executable or official-source evidence**

Use columns `Contract member`, `Stable semantics`, `WinUI path`, `Classification`, `Fidelity`,
`Protocol action`, `Production proof`, and `Evidence`. Separate Driver rows as Windows-framework
independent. Never mark a spike as shipped support.

- [x] **Step 3: Decide version and support floor**

Keep protocol v1 only if all incompatible-looking cells can be represented by existing capability
flags, degradation fields, or typed per-operation errors without changing stable meanings. Otherwise
recommend protocol v2 and enumerate its exact DTO/capability changes. Finalize the Windows App SDK
line after comparing the compile/runtime evidence with lifecycle support.

- [x] **Step 4: Run completeness and contradiction scans**

Run:

```powershell
rg -n "TBD|TODO|unknown|unresolved|assume|plausible" docs/specs/2026-07-19-m14-winui-*.md
rg -n "pseudo-class|visual-state|logical|ProtocolVersion|DispatcherQueue|packaged|unpackaged" docs/specs/2026-07-19-m14-winui-contract-ledger.md docs/specs/2026-07-19-m14-winui-spike-findings.md
git diff --check
```

Expected: the first command has no unresolved-result hits; terminology and conclusions agree across
all documents.

- [x] **Step 5: Commit the completed evidence set**

```powershell
git add docs/specs/2026-07-19-m14-winui-contract-ledger.md docs/specs/2026-07-19-m14-winui-support-baseline.md docs/specs/2026-07-19-m14-winui-spike-findings.md
git diff --cached --check
git commit -m "docs(m14): classify the complete WinUI contract"
```

Expected: the ledger coverage index matches the shipping source inventory exactly.

### Task 9: Publish the WinUI agent architecture and implementation milestone

**Files:**
- Create: `docs/specs/2026-07-19-m14-winui-agent-design.md`
- Modify: `docs/specs/2026-07-19-m14-winui-investigation-design.md`
- Modify: `docs/specs/2026-07-11-avalonia-ai-inspector-design.md`
- Modify: `docs/framework-feature-matrix.md`
- Modify: `docs/roadmap.md`

**Interfaces:**
- Consumes: Task 8 ledger, support decision, capability table, and protocol recommendation.
- Produces: approved production package architecture, attach/data/error/test flows, and a bounded
  `M17` WinUI implementation milestone with acceptance criteria.

- [x] **Step 1: Write the production architecture**

Specify `XamlMcp.WinUI -> XamlMcp.Agent.Hosting -> XamlMcp.Protocol ->
Microsoft.WindowsAppSDK`; focused WinUI services; explicit window registration; node identity;
dispatcher semantics; capability single-sourcing; attach lifecycle; error mapping; and unpackaged
integration. Reject a generic cross-framework UI object model unless the evidence found
a concrete smaller seam already present across Avalonia, WPF, and WinUI.

- [x] **Step 2: Write the testing and packaging design**

Name the dispatcher-aware fixture, unit/live split, unpackaged build/publish gates, live host,
public sample, MCP workflow, fresh-template gate, CI Windows image, NuGet package version, and one
verification path for every enabled capability. MSIX and certificate handling are explicitly out of
scope.

- [x] **Step 3: Add the bounded M17 proposal**

Add `M17 — WinUI agent implementation` to the roadmap with dependencies on completed M13 and M14.
Its exit criteria must require every enabled tool's unit/live proof, typed errors for every disabled
tool, an unpackaged fresh-publish gate, real MCP workflow, and no regression to Avalonia/WPF.

- [x] **Step 4: Amend authoritative and living documentation**

Mark the M14 charter completed, link all four outputs, amend only cross-framework decisions in the
authoritative design, and replace feature-matrix `I` placeholders with evidence-backed planned or
unsupported classifications. Keep WinUI unshipped everywhere.

- [x] **Step 5: Self-review and commit the architecture set**

Run:

```powershell
rg -n "TBD|TODO|unknown|unresolved|production-ready|shipped" docs/specs/2026-07-19-m14-winui-agent-design.md docs/specs/2026-07-19-m14-winui-investigation-design.md docs/framework-feature-matrix.md docs/roadmap.md
git diff --check
git status --short
git add docs/specs/2026-07-19-m14-winui-agent-design.md docs/specs/2026-07-19-m14-winui-investigation-design.md docs/specs/2026-07-11-avalonia-ai-inspector-design.md docs/framework-feature-matrix.md docs/roadmap.md
git diff --cached --check
git commit -m "docs(m14): design the WinUI agent implementation"
```

Expected: no placeholder or false shipped-support claim; the architecture covers every charter
deliverable and every enabled capability has a named future proof.

### Task 10: Run gates and close M14

**Files:**
- Modify: `docs/plans/M14-winui-agent-investigation.md`
- Modify: `docs/roadmap.md`

**Interfaces:**
- Consumes: all M14 commits and the current worktree, including preserved concurrent work.
- Produces: verified/reviewed milestone record, closing commit, and annotated `m14` tag.

- [x] **Step 1: Run the full M14 evidence matrix**

```powershell
pwsh -File research/M14.WinUI.Spikes/run-spikes.ps1 -Cases all -Deployment unpackaged -OutputDirectory artifacts/m14/final-unpackaged
dotnet build XamlMcp.slnx -c Release
dotnet test
dotnet test -p:AvaloniaTestVersion=12.1.0
```

Expected: all asserted unpackaged spike verdicts pass; shipping solution builds; both Avalonia test legs pass.
If concurrent M13 changes affect the full run, record the failure and verify M14 from a clean
`git archive` extraction without modifying or stashing the concurrent files.

- [x] **Step 2: Run the real verification and review gates**

Exercise the unpackaged spike launch from a fresh self-contained publish directory. Review the
cumulative `m13..HEAD` M14 path diff with both repository review workflows. Record every finding in
this plan as fixed or rejected with a concrete reason.

- [x] **Step 3: Check every task and exit criterion**

Confirm all plan boxes are checked; every stable member has a ledger verdict; all risky claims have
executable evidence; package/OS floors are exact; attach, hosting, test, and deployment designs have
no open choice; M17 is bounded.

- [x] **Step 4: Close and tag the milestone**

Change the roadmap status to `done (2026-07-19)`, update this plan with final commands/results, then:

```powershell
git status --short
git add docs/plans/M14-winui-agent-investigation.md docs/roadmap.md
git diff --cached --check
git commit -m "docs(m14): close WinUI agent investigation"
git tag -a m14 -m "M14 WinUI agent investigation and design"
git status --short
```

Expected: the closing commit contains only plan/roadmap closeout; tag `m14` points to it; all
pre-existing non-M14 changes remain preserved and uncommitted unless their owner committed them.

#### Gate record — 2026-07-19

- After M13 landed, `verify-contract-ledger.ps1` passed against committed HEAD. The post-review
  inventory contains **667** generated contract entries and SHA-256
  `4ce824af5d4c92c51a7921a5121160982bc5a9c1f96e0121a874ac317e0f60ba`.
- The first `-Cases all` run exposed that the runner treated `all` as a literal case id. Commit
  `a96864e` expands it to all 12 registered cases. The rerun published self-contained unpackaged
  output and all 12 cases passed.
- A clean `git archive` of `a96864e` built `XamlMcp.slnx -c Release` with zero warnings/errors. After
  M13 landed as `3d212be`, the shared committed worktree Release build also passed with zero errors.
- The clean default full test run passed Driver **47/47** and Avalonia/core **412 passed, 2 opt-in
  skips**. WPF passed 84 with one opt-in skip but failed one M13 live assertion because the
  committed text asset returned CRLF while the test expected LF. The Avalonia 12.1 core leg then
  passed **412, 2 opt-in skips** independently.
- The shared worktree build was not used as M14 evidence: concurrent M13/user tests reference
  helpers not yet present and include an untracked protocol-rules test whose companion production
  types are not yet present. No concurrent file was stashed, reverted, staged, or edited by M14.
- Review finding F1 (fixed): complete-matrix selector did not expand `all` (`a96864e`).
- Review finding F2 (fixed): the first ledger hash captured concurrent uncommitted tool-description
  edits; clean-archive comparison caught it and the ledger now pins committed source only.
- Review finding F3 (fixed): inventory regexes omitted camelCase detail keys and the `setProp` and
  `pseudoClass` RPC names. The generator now covers all 18 capability keys and all 15 RPC methods.
- Dependency reconciliation F4 (fixed): M13 added public `ProtocolText`, `ProtocolDigestRules`,
  `ProtocolValueRules`, and `TreeRequest.MaximumDepth`. The ledger now classifies the shared rules
  as full/common on WinUI and the inventory includes the landed source and tool descriptions.
- Dependency blocker B1 (resolved): M13 commit `ee4da31` made the WPF asset assertion
  checkout-neutral. The final Release build passed with zero warnings/errors. Both the default and
  Avalonia 12.1 test legs passed: Driver **47/47**, WPF **87 passed with 1 opt-in skip**, and
  Avalonia/core **418 passed with 2 opt-in skips**.
- Review finding F5 (fixed): the runner now rejects unknown case ids and artifact paths outside
  `artifacts/m14`, publishes to a fresh unique directory, and applies a 20-second outer process
  watchdog to every case.
- Review finding F6 (bounded to M17): implementing the complete dispatcher race wrapper, resource
  precedence walker, screenshot cap path, and observation operation in the research app would
  duplicate production work. The findings now distinguish the API proof from the named M17
  integration proofs, which remain mandatory before each capability ships.
- Review finding F7 (rejected for M14): a second checked-in copy of the generated contract inventory
  would not classify its members and would duplicate the source-shaped coverage index. The existing
  verifier covered **667** entries at M14 close, pinned their aggregate hash, and fails when shipping
  source changes; M17 must update both the index and its classifications when that happens.
- Review finding F8 (fixed after close): endpoint sources are now fingerprinted so a newly registered
  RPC cannot bypass the ledger gate, and each native `dotnet build` exit code is checked before
  reflection can load an old assembly. Successful spike runs remove their unique publish payload;
  failed runs keep it for diagnosis, and mixed `all,<unknown>` input is rejected.
- M17 reconciliation: adding the classified WinUI endpoint and its explicit `tree.logical` and
  `props.complete` detail flags raised the current inventory to **670** entries; after enabling its
  classified visual-tree, property, style, resource, rendering, action, asset, and observation
  handlers the SHA-256 is `c20cc7a83a86ebaa020615e5140366a66eeea30de6d0549e6747fdf8a26f51dd`
  after the M17 review reconciliation and additive M19 catalog helper.
  Its source is extracted and fingerprinted alongside the Avalonia and WPF endpoints.
