# M17 WinUI Agent Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use
> checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship a production `XamlMcp.WinUI` agent that implements the approved M14 protocol-v1
contract for self-contained unpackaged WinUI 3 applications.

**Architecture:** A framework-specific WinUI package owns one `DispatcherQueue`, explicit Window
registration, popup/root discovery, snapshot identity, inspection services, and the endpoint. It
reuses `XamlMcp.Agent.Hosting` and `XamlMcp.Protocol` unchanged and advertises one immutable
capability table. Work proceeds in test-first vertical slices so each commit is independently usable.

**Tech Stack:** C#; `net8.0-windows10.0.26100.0`; Windows App SDK 2.3.1; WinUI 3;
`Microsoft.UI.Xaml`; xUnit on `net10.0-windows10.0.26100.0`; protocol v1; unpackaged self-contained
`win-x64` publishing.

## Global Constraints

- Target Windows App SDK exactly `2.3.1`, compile SDK `10.0.26100.0`, and OS floor
  `10.0.17763.0`.
- Development and release verification are unpackaged only: `WindowsPackageType=None` and
  `WindowsAppSDKSelfContained=true`. Do not add MSIX, certificates, package identity, Store, or
  single-file gates.
- Support one `DispatcherQueue` per session and explicit `Window` registration; never own or stop
  the application dispatcher.
- Keep protocol version 1 and Hosting unchanged. Framework-specific code stays in `XamlMcp.WinUI`.
- Advertise input/raw input, pseudo-class, style-class predicates, and logical-tree scope as false.
- Every enabled operation requires unit and live proof; disabled operations fail with
  `unsupported-capability` (1012) before service lookup.
- Follow red-green-refactor for every production behavior and preserve all Avalonia/WPF tests.

---

### Task 1: Commit the implementation plan and scaffold the WinUI test boundary

**Files:**
- Create: `src/XamlMcp.WinUI/XamlMcp.WinUI.csproj`
- Create: `tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj`
- Create: `tests/XamlMcp.WinUI.Tests/WinUiDispatcherFixture.cs`
- Modify: `XamlMcp.slnx`

**Interfaces:** Produces a packable `XamlMcp.WinUI` library and an STA/WinUI fixture exposing
`Task<T> InvokeAsync<T>(Func<Window,T>)` and deterministic `DisposeAsync`.

- [x] **Step 1: Commit this plan**

  ```powershell
  git add docs/plans/M17-winui-agent.md
  git commit -m "docs(m17): plan the WinUI agent implementation"
  ```

- [x] **Step 2: Add failing fixture lifetime tests**

  Create tests that start WinUI on a named STA thread, obtain a live `Window`, assert
  `DispatcherQueue.HasThreadAccess`, dispose it, and assert the thread exits within five seconds.

- [x] **Step 3: Verify RED, then add the minimal projects and fixture**

  ```powershell
  dotnet test tests/XamlMcp.WinUI.Tests -p:Platform=x64
  ```

  Expected RED: missing fixture/project types. Implement `Application.Start`, explicitly bootstrap
  Windows App Runtime inside VSTest, create the fixture Window on the callback thread, and marshal
  with `TryEnqueue`. The WinUI runtime is process-scoped; production sessions and test Windows are
  disposed on its queue without calling `DispatcherQueueController.ShutdownQueueAsync`.

- [x] **Step 4: Verify GREEN and commit**

  ```powershell
  dotnet test tests/XamlMcp.WinUI.Tests -p:Platform=x64
  git commit -m "feat(winui): scaffold package and dispatcher fixture"
  ```

---

### Task 2: Implement dispatcher, session lifecycle, window registry, and capability routing

**Files:**
- Create: `src/XamlMcp.WinUI/Dispatch/WinUiDispatcher.cs`
- Create: `src/XamlMcp.WinUI/Windows/WinUiWindowRegistry.cs`
- Create: `src/XamlMcp.WinUI/WinUiXamlMcp.cs`
- Create: `src/XamlMcp.WinUI/WinUiXamlMcpSession.cs`
- Create: `src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs`
- Test: `tests/XamlMcp.WinUI.Tests/Dispatch/WinUiDispatcherTests.cs`
- Test: `tests/XamlMcp.WinUI.Tests/Windows/WinUiWindowRegistryTests.cs`
- Test: `tests/XamlMcp.WinUI.Tests/Endpoint/WinUiInspectorEndpointTests.cs`
- Test: `tests/XamlMcp.WinUI.Tests/Attach/WinUiXamlMcpSessionTests.cs`

**Interfaces:** Produces `WinUiDispatcher.RunAsync<T>`, `WinUiXamlMcp.Attach()`,
`WinUiXamlMcpSession.RegisterWindow(Window)`, `DisposeAsync`, and
`WinUiInspectorEndpoint : IAgentEndpoint`.

- [x] **Step 1: Test dispatcher acceptance, queued cancellation, started timeout, and serialization**
- [x] **Step 2: Verify RED, then implement a CAS entry guard around `TryEnqueue`**
- [x] **Step 3: Test registration idempotence, one-queue rejection, close/unregister, and stable server identity across Window churn**
- [x] **Step 4: Implement registry/session subscriptions and one lazy, session-lifetime `DesktopAgentServer`**
- [x] **Step 5: Test the immutable capability table and every disabled method/detail key**
- [x] **Step 6: Implement endpoint routing with all future handlers disabled except capabilities**
- [x] **Step 7: Run focused tests and commit `feat(winui): attach windows and route capabilities`**

---

### Task 3: Implement popup discovery, node identity, tree, search, and ancestors

**Files:**
- Create: `src/XamlMcp.WinUI/Nodes/WinUiPopupRegistry.cs`
- Create: `src/XamlMcp.WinUI/Nodes/WinUiNodeRegistry.cs`
- Create: `src/XamlMcp.WinUI/Nodes/WinUiNodeText.cs`
- Create: `src/XamlMcp.WinUI/Nodes/WinUiTreeService.cs`
- Test: popup-registry cases folded into `tests/XamlMcp.WinUI.Tests/Nodes/WinUiTreeServiceTests.cs`
- Test: `tests/XamlMcp.WinUI.Tests/Nodes/WinUiNodeRegistryTests.cs`
- Test: `tests/XamlMcp.WinUI.Tests/Nodes/WinUiTreeServiceTests.cs`

**Interfaces:** Produces snapshot-scoped weak IDs carrying their owning `XamlRoot`, a bounded
visual-root provider over registered Windows/open popups, and `GetTree/Search/GetAncestors`.

- [x] **Step 1: Test stale snapshots/nodes, wrong roots, weak collection, and stable IDs**
- [x] **Step 2: Implement the node registry and verify GREEN**
- [x] **Step 3: Test multi-window/nested-popup roots, deduplication, caps, paging, and logical rejection**
- [x] **Step 4: Implement iterative `VisualTreeHelper` traversal and popup discovery**
- [x] **Step 5: Enable tree/search/ancestors in the endpoint and commit `feat(winui): inspect visual trees`**

---

### Task 4: Implement values, dependency properties, degraded styles, and resources

**Files:**
- Create: `src/XamlMcp.WinUI/Values/WinUiValueCodec.cs`
- Create: `src/XamlMcp.WinUI/Values/WinUiPropertyCatalog.cs`
- Create: `src/XamlMcp.WinUI/Values/WinUiPropertyService.cs`
- Create: `src/XamlMcp.WinUI/Values/WinUiStyleService.cs`
- Create: `src/XamlMcp.WinUI/Values/WinUiResourceService.cs`
- Test corresponding files under `tests/XamlMcp.WinUI.Tests/Values/`.

**Interfaces:** Produces bounded protocol values; known/local dependency-property reads and
set/clear; explicitly degraded style rows; bounded element/ancestor/application resource rows.

- [x] **Step 1: Test every protocol value kind, truncation, invalid conversion, and unsupported type**
- [x] **Step 2: Implement codec/catalog and verify GREEN**
- [x] **Step 3: Test known/local/read-only/attached DP rows, source fidelity, set, and clear**
- [x] **Step 4: Implement property service and enable props/set-prop**
- [x] **Step 5: Test Style/BasedOn/setters degradation and resource precedence/theme/caps**
- [x] **Step 6: Implement styles/resources, enable them, and commit `feat(winui): inspect properties and resources`**

---

### Task 5: Implement rendering, semantic actions, commands, and unpackaged assets

**Files:**
- Create: `src/XamlMcp.WinUI/Rendering/WinUiScreenshotService.cs`
- Create: `src/XamlMcp.WinUI/Interaction/WinUiActionService.cs`
- Create: `src/XamlMcp.WinUI/Interaction/WinUiCommandSlots.cs`
- Create: `src/XamlMcp.WinUI/Assets/WinUiAssetService.cs`
- Test corresponding files under `tests/XamlMcp.WinUI.Tests/Rendering`, `Interaction`, and `Assets`.

**Interfaces:** Produces bounded PNG capture; per-verb provider/control semantic verbs with state read-back;
explicit/unique command-slot execution; opaque `xamlmcp-asset:///` exact-byte round trips.

- [x] **Step 1: Test root/element/popup capture, DPI/alpha/background, encoded cap, and unsupported targets**
- [x] **Step 2: Implement `RenderTargetBitmap` plus PNG encoding and enable screenshot**
- [x] **Step 3: Test invoke/toggle/range/expand/select/scroll/value paths, resulting state, three-state toggles, selection guards, and no-op rejection**
- [x] **Step 4: Implement per-verb automation-provider/control dispatch and command ambiguity rules without changing protocol-v1 DTOs**
- [x] **Step 5: Test asset root containment, escaping, MIME, byte cap, missing IDs, and traversal**
- [x] **Step 6: Implement assets, enable action/assets/open-asset, and commit `feat(winui): render and interact`**

---

### Task 6: Implement bounded observation and top-level journals

**Files:**
- Create: `src/XamlMcp.WinUI/Observation/WinUiTopLevelJournal.cs`
- Create: `src/XamlMcp.WinUI/Observation/WinUiTreeFingerprint.cs`
- Create: `src/XamlMcp.WinUI/Observation/WinUiChangeDiff.cs`
- Create: `src/XamlMcp.WinUI/Observation/WinUiObservationService.cs`
- Test corresponding files under `tests/XamlMcp.WinUI.Tests/Observation/`.

**Interfaces:** Produces correlated mutation digests and scoped snapshots using a clamped 0–5000
ms settle, one dispatcher flush, optional render hash, and monotonic Window/Popup journal entries.

- [x] **Step 1: Test add/remove/property/render-only diffs, category caps, and divergent display pairs**
- [x] **Step 2: Implement fingerprints/diff and verify GREEN**
- [x] **Step 3: Test zero/default/max settle, cancellation, animation, and transient Window/Popup events**
- [x] **Step 4: Implement journal/observation and attach it to set-prop/action**
- [x] **Step 5: Enable observe detail and commit `feat(winui): observe bounded mutations`**

---

### Task 7: Add the live host, public sample, and real MCP workflow

**Files:**
- Create: `tests/WinUiTestHost/**`
- Create: `samples/WinUiSampleApp/**`
- Create: `tests/XamlMcp.WinUI.Tests/Live/**`
- Modify: `XamlMcp.slnx`

**Interfaces:** Produces a controllable unpackaged live host and public sample using the documented
`Attach`/`RegisterWindow` integration.

- [x] **Step 1: Test discovery, wrong/right token, capabilities, reconnect, cleanup, and title refresh**
- [x] **Step 2: Implement the live host and session lifecycle fixes until GREEN**
- [x] **Step 3: Test one live call for every enabled operation and typed rejection for every disabled one**
- [x] **Step 4: Build the public sample and run the real MCP inspect/mutate/render/action/asset/observe loop**
- [x] **Step 5: Commit `test(winui): prove the live MCP workflow`**

---

### Task 8: Prove fresh unpackaged consumption and Driver choreography

**Files:**
- Create: `tests/WinUiAttachProbe/**`
- Create: `tests/XamlMcp.WinUI.Tests/Live/WinUiDriverLiveTests.cs`
- Modify: `src/XamlMcp.WinUI/XamlMcp.WinUI.csproj`
- Modify package/readme documentation as required by the consumer.

- [x] **Step 1: Pack `0.1.0-dev` and consume it from a clean probe without project references**
- [x] **Step 2: Publish self-contained `win-x64` to a fresh directory and assert XBF/PRI presence**
- [x] **Step 3: Launch only from publish output and complete attach/tree/action/asset calls**
- [x] **Step 4: Add and pass the WinUI native-dialog/window Driver smoke**
- [x] **Step 5: Commit `test(winui): prove unpackaged package consumption`**

---

### Task 9: Integrate documentation, CI, and close M17

**Files:**
- Modify: `README.md`
- Modify: `docs/framework-feature-matrix.md`
- Modify: `docs/roadmap.md`
- Modify: `docs/plans/M17-winui-agent.md`
- Modify/add Windows CI workflow if the repository has CI configuration.

- [x] **Step 1: Document exact WinUI attach, support floor, limitations, and unpackaged publish**
- [x] **Step 2: Run WinUI unit/live/consumer/Driver gates on x64**
- [x] **Step 3: Run `dotnet build XamlMcp.slnx -c Release`, default tests, and Avalonia 12.1 tests**
- [x] **Step 4: Audit every M14 ledger row and M17 exit criterion against current evidence**
- [x] **Step 5: Review the complete diff, fix findings, mark roadmap done, commit, and tag `m17`**

**Closeout evidence (2026-07-19):**

- M14 contract verifier: 671 generated entries; reviewed SHA-256 matched after the M17 review
  reconciliation and additive M19 catalog helper.
- WinUI Debug and Release suites: 70 passed with two deliberately opt-in facts skipped in each
  configuration; the consumer and interactive desktop facts each passed through its dedicated gate.
- Clean consumer: local `0.1.0-dev` packages, no project references, fresh self-contained
  unpackaged `win-x64` publish, XBF/PRI assertions, and launched attach/tree/action/asset loop.
- Driver: interactive WinUI window activate/move/resize/confirmed-close plus native-dialog
  baseline, privacy-shaped description, cancel, and stale-ref proof.
- Repository: Release solution build completed with zero warnings/errors; default and Avalonia
  12.1 matrices each passed 679 tests with seven expected opt-in skips.
- The repository has no CI workflow configuration; as with the M9 precedent, the complete local
  Windows matrix is the milestone gate.
