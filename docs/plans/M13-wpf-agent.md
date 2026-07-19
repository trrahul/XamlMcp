# M13 WPF Agent Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use
> checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship `XamlMcp.Wpf`, extract the framework-neutral desktop host, preserve Avalonia 11.3.x
and 12.x behavior, and stabilize protocol version 1 for verified desktop in-process agents.

**Architecture:** `XamlMcp.Agent.Hosting` owns only named-pipe, authentication, discovery, framing,
and framework-neutral endpoint dispatch. `XamlMcp.Wpf` owns every WPF object, dispatcher, node,
property, render, input, action, asset, and observation decision. Work proceeds in contract-first
vertical slices; WPF assets and raw input are enabled only when their executable proofs pass.

**Tech Stack:** .NET 8 library packages, .NET 10 Windows test/host/sample applications, modern .NET
WPF, xUnit, `ModelContextProtocol` 1.4.1, JSON-RPC over named pipes, Win32/UIA Driver, PowerShell,
and the pinned `_reference/wpf` source at `83e6cbd`.

## Global Constraints

- Target modern .NET WPF only: `XamlMcp.Wpf` is `net8.0-windows`; tests, host, and sample are
  `net10.0-windows`. .NET Framework 4.8 is unsupported.
- Retain `ProtocolInfo.ProtocolVersion = 1` and `DiscoverySchemaVersion = 1`; no DTO JSON name,
  required field, error number, or existing Avalonia behavior may change incompatibly.
- Hosting references Protocol and no UI framework. Do not introduce `IXamlElement`, a universal
  property/renderer/input adapter, or another cross-framework UI abstraction.
- WPF supports exactly the attached `Application.Dispatcher`; exclude windows and controls owned by
  secondary UI-thread dispatchers.
- Capability advertisement and method routing are single-sourced. A disabled capability fails with
  `unsupported-capability` before framework service code runs.
- WPF `search.styleClass`, `search.pseudoClass`, and `pseudo-class` are false. Visual states are not
  aliases. Styles are supported only with `Degraded: true` and a stable explanation.
- The version-1 key vocabulary remains all 223 current Avalonia names. WPF maps the 202 common
  names, rejects the 21 unavailable names as `unsupported-capability`, and rejects unknown names as
  `invalid-query`.
- WPF `assets` and `open-asset` are both true only if live and fresh-template `*.g.resources`
  enumeration/open proofs pass; otherwise both remain false.
- WPF `input-raw` is true only if click, move, key, and type pass a real input-pipeline proof. Raw
  wheel may remain a typed per-kind gap. Routed synthetic input must not claim physical equivalence.
- Every enabled action verb gets a representative WPF live proof; M16 owns exhaustive per-control
  semantics.
- The WPF live loop must exercise MCP discovery/attach and all enabled tools. A second opt-in loop
  exercises all four Driver tools against `WpfSampleApp`.
- Preserve every pre-existing or concurrent non-M13 worktree change exactly. At plan creation this
  includes `.mcp.json`, Avalonia interaction/observation/service edits, and the M12 live-control
  matrix work. Re-check `git status --short` before every stage operation and stage M13 paths only.
- At every task boundary run the relevant WPF tests, both Avalonia legs (`dotnet test` and
  `dotnet test -p:AvaloniaTestVersion=12.1.0`), and a Release build when public/package code changed.
- Direct-to-master governance applies. Commit only a green, reviewable vertical slice; experimental
  raw-input work stays in a disposable temp directory until evidence chooses the shipped state.
- If a complete worktree test run is affected by preserved concurrent changes, record that result
  without editing, stashing, or staging those files. Verify the committed M13 slice from a disposable
  `git archive` extraction and require the isolated result to pass before calling the slice green.

---

## File Structure

### Shared hosting

- Create `src/XamlMcp.Agent.Hosting/XamlMcp.Agent.Hosting.csproj` — packable `net8.0` desktop host.
- Create `src/XamlMcp.Agent.Hosting/IAgentEndpoint.cs` — capability and authenticated-request seam.
- Create `src/XamlMcp.Agent.Hosting/DesktopAgentServerOptions.cs` — discovery/test handler options.
- Move to `src/XamlMcp.Agent.Hosting/DesktopAgentServer.cs` — pipe/auth/session lifecycle.
- Move to `src/XamlMcp.Agent.Hosting/DiscoveryFile.cs` — credential-file write/refresh/cleanup.
- Delete `src/XamlMcp.Avalonia/Hosting/InspectorServer.cs` and `DiscoveryFile.cs` after migration.

### WPF package

- Create `src/XamlMcp.Wpf/XamlMcp.Wpf.csproj` and `AttachExtensions.cs`.
- Create `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`, `ResponseLimits.cs`.
- Create `src/XamlMcp.Wpf/Dispatch/WpfDispatcher.cs`.
- Create `src/XamlMcp.Wpf/Nodes/WpfNodeRegistry.cs`, `IWpfRootsProvider.cs`,
  `WpfRootsProvider.cs`, `WpfNodeText.cs`, `WpfTreeService.cs`, `WpfSearchCapabilities.cs`, and
  `WpfTopLevelJournal.cs`.
- Create `src/XamlMcp.Wpf/Values/WpfValueCodec.cs`, `WpfPropertyCatalog.cs`,
  `WpfPropertyService.cs`, `WpfStyleService.cs`, `WpfResourceService.cs`, and
  `WpfScreenshotService.cs`.
- Create `src/XamlMcp.Wpf/Interaction/WpfKeyVocabulary.cs`, `WpfInputService.cs`,
  `WpfActionPatterns.cs`, `WpfActionService.cs`, and `WpfCommandSlots.cs`.
- Create `src/XamlMcp.Wpf/Assets/WpfAssetService.cs`.
- Create `src/XamlMcp.Wpf/Observation/WpfTreeFingerprint.cs`, `WpfChangeDiff.cs`, and
  `WpfObservationService.cs`.

### WPF tests, hosts, and sample

- Create `tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj` and the exact test files named by each
  task below.
- Create `tests/WpfTestHost/WpfTestHost.csproj`, `App.xaml`, `App.xaml.cs`, `MainWindow.xaml`, and
  `MainWindow.xaml.cs`.
- Create `samples/WpfSampleApp/WpfSampleApp.csproj`, `App.xaml`, `App.xaml.cs`, `MainWindow.xaml`,
  `MainWindow.xaml.cs`, and `Assets/fixture.txt`.
- Modify `XamlMcp.slnx`, Protocol/Server/Avalonia project files, root `README.md`,
  `docs/framework-feature-matrix.md`, `docs/roadmap.md`, and M13 design/status documents.

---

### Task 1: Commit the M13 plan and apply version-1 neutral wording

**Files:**
- Create: `docs/plans/M13-wpf-agent.md`
- Modify: `docs/roadmap.md`
- Modify: `src/XamlMcp.Protocol/ValueDto.cs`
- Modify: `src/XamlMcp.Protocol/AssetDtos.cs`
- Modify: `src/XamlMcp.Protocol/TreeDtos.cs`
- Modify: `src/XamlMcp.Protocol/PropertyDtos.cs`
- Modify: `src/XamlMcp.Protocol/ResourceDtos.cs`
- Modify: `src/XamlMcp.Protocol/ScreenshotDtos.cs`
- Modify: `src/XamlMcp.Protocol/InputDtos.cs`
- Modify: `src/XamlMcp.Protocol/XamlMcp.Protocol.csproj`
- Modify: `src/XamlMcp.Avalonia/XamlMcp.Avalonia.csproj`
- Modify: `src/XamlMcp.Server/XamlMcp.Server.csproj`
- Modify: `src/XamlMcp.Server/Tools/InspectionTools.cs`
- Modify: `src/XamlMcp.Server/Tools/InteractionTools.cs`
- Test: `tests/XamlMcp.Tests/Protocol/DtoSerializationTests.cs`
- Test: `tests/XamlMcp.Tests/Mcp/ToolContractTests.cs`

**Interfaces:**
- Consumes: the M10 ledger and protocol recommendation.
- Produces: unchanged protocol-v1 JSON plus framework-neutral public/MCP descriptions.

- [x] **Step 1: Commit this plan separately**

  Set the M13 roadmap execution to `inline` and status to `plan written (2026-07-19)`. Run the
  placeholder scan and `git diff --check`, stage only this plan and the roadmap, then commit:

  ```powershell
  git commit -m "docs(m13): plan the WPF agent implementation"
  ```

- [x] **Step 2: Pin unchanged serialization before editing prose**

  Add assertions that `ProtocolVersion` remains 1, every request/result JSON property name is
  unchanged, and `OpenAssetRequest` still serializes the historical `uri` field. Extend MCP schema
  tests to assert the `input.key`, `assets`, `open-asset`, resources, and set-prop descriptions no
  longer prescribe Avalonia types or an asset scheme.

- [x] **Step 3: Verify RED for the description tests**

  ```powershell
  dotnet test tests/XamlMcp.Tests --filter "FullyQualifiedName~DtoSerializationTests|FullyQualifiedName~ToolContractTests"
  ```

  Expected: serialization assertions pass; new neutrality assertions fail on current Avalonia/
  `avares:` wording.

- [x] **Step 4: Apply only wording and package-description corrections**

  Use these normative phrases:

  ```text
  Key: a protocol key name; agents map unavailable defined names to unsupported-capability.
  Asset identifier: an opaque value returned by assets and passed unchanged to open-asset.
  Property name: ordinal match against the attached framework's property system.
  Resource scope: nearest framework resource scopes, then application resources.
  ```

  Update package descriptions to say Avalonia is shipped, WPF is supplied by `XamlMcp.Wpf`, and
  WinUI/MAUI are planned investigations. Do not alter DTO shapes or defaults.

- [x] **Step 5: Run both test legs and Release build**

  ```powershell
  dotnet test
  dotnet test -p:AvaloniaTestVersion=12.1.0
  dotnet build -c Release
  ```

  Expected: both full legs green; Release has zero warnings/errors.

- [x] **Step 6: Commit the contract-neutral slice**

  ```powershell
  git commit -m "docs(protocol): neutralize framework contract wording"
  ```

---

### Task 2: Extract desktop hosting and migrate Avalonia

**Files:**
- Create: `src/XamlMcp.Agent.Hosting/XamlMcp.Agent.Hosting.csproj`
- Create: `src/XamlMcp.Agent.Hosting/IAgentEndpoint.cs`
- Create: `src/XamlMcp.Agent.Hosting/DesktopAgentServerOptions.cs`
- Create: `src/XamlMcp.Agent.Hosting/DesktopAgentServer.cs`
- Create: `src/XamlMcp.Agent.Hosting/DiscoveryFile.cs`
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs`
- Modify: `src/XamlMcp.Avalonia/AttachExtensions.cs`
- Modify: `src/XamlMcp.Avalonia/XamlMcp.Avalonia.csproj`
- Delete: `src/XamlMcp.Avalonia/Hosting/InspectorServer.cs`
- Delete: `src/XamlMcp.Avalonia/Hosting/DiscoveryFile.cs`
- Modify: `XamlMcp.slnx`
- Test: `tests/XamlMcp.Tests/Hosting/InspectorServerTests.cs`
- Test: existing framing, JSON-RPC, attach, and live MCP suites

**Interfaces:**
- Produces:

  ```csharp
  public interface IAgentEndpoint
  {
      CapabilitiesDto BuildCapabilities();
      Task<object?> HandleAsync(JsonRpcRequest request, CancellationToken cancellationToken);
  }

  public sealed record DesktopAgentServerOptions
  {
      public string? DiscoveryDirectory { get; init; }
      public Func<JsonRpcRequest, CancellationToken, Task<object?>>? Handler { get; init; }
  }

  public sealed class DesktopAgentServer : IAsyncDisposable
  {
      public string PipeName { get; }
      public string Token { get; }
      public static DesktopAgentServer Start(
          IAgentEndpoint endpoint, DesktopAgentServerOptions? options = null);
      public void RefreshMainWindowTitle(string? title);
  }
  ```

- [x] **Step 1: Rewrite hosting tests against the new seam**

  Replace Avalonia service composition in hosting-only tests with a `FakeEndpoint` returning a
  fixed `CapabilitiesDto`. Retain tests for right/wrong token, first-call authentication, discovery
  schema/process metadata, title rewrite, double dispose, post-dispose refresh, and one-session
  backlog. Add reflection assertions that Hosting references Protocol but no assembly whose name
  starts with `Avalonia` or `Presentation`.

- [x] **Step 2: Verify RED**

  ```powershell
  dotnet test tests/XamlMcp.Tests --filter FullyQualifiedName~InspectorServerTests
  ```

  Expected: compile failure because `XamlMcp.Agent.Hosting` and `IAgentEndpoint` do not exist.

- [x] **Step 3: Move the host without behavioral edits**

  Create the `net8.0` packable project referencing Protocol. Move the pipe/discovery code, rename
  the types exactly as above, and replace the concrete `InspectorService` field with
  `IAgentEndpoint`. Authentication must call `endpoint.BuildCapabilities()` and post-auth dispatch
  must call the option handler or `endpoint.HandleAsync`.

- [x] **Step 4: Migrate Avalonia composition**

  Make `InspectorService : IAgentEndpoint`, reference Hosting from the Avalonia project, and update
  `AttachExtensions` to hold `DesktopAgentServer`. Delete the old framework-owned host files only
  after all call sites compile.

- [x] **Step 5: Run focused and both-line gates**

  ```powershell
  dotnet test tests/XamlMcp.Tests --filter "FullyQualifiedName~Hosting|FullyQualifiedName~Framing|FullyQualifiedName~LiveAttachTests|FullyQualifiedName~LiveMcpTests"
  dotnet test
  dotnet test -p:AvaloniaTestVersion=12.1.0
  dotnet build -c Release
  ```

  Expected: byte-compatible auth/discovery/framing behavior and both Avalonia lines green.

  Verification record: the clean M13-only snapshot passed the full default suite (402 XamlMcp +
  47 Driver; 2 opt-in Driver tests skipped), while the isolated 12.1 non-M12 suite passed 383
  XamlMcp + 47 Driver tests (2 opt-in Driver tests skipped). Shared-worktree full runs reproduced
  only the two actively edited M12 virtualized-list failures, which remain outside M13 ownership.

- [x] **Step 6: Commit**

  ```powershell
  git commit -m "refactor(hosting): extract the desktop agent host"
  ```

---

### Task 3: Scaffold WPF, STA tests, attachment, dispatcher, and endpoint

**Files:**
- Create: `src/XamlMcp.Wpf/XamlMcp.Wpf.csproj`
- Create: `src/XamlMcp.Wpf/AttachExtensions.cs`
- Create: `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`
- Create: `src/XamlMcp.Wpf/Dispatch/WpfDispatcher.cs`
- Create: `tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj`
- Create: `tests/XamlMcp.Wpf.Tests/WpfStaFixture.cs`
- Create: `tests/XamlMcp.Wpf.Tests/Dispatch/WpfDispatcherTests.cs`
- Create: `tests/XamlMcp.Wpf.Tests/Attach/AttachExtensionsTests.cs`
- Create: `tests/XamlMcp.Wpf.Tests/Endpoint/WpfInspectorEndpointTests.cs`
- Modify: `XamlMcp.slnx`

**Interfaces:**
- Produces `WpfDispatcher.RunAsync<T>(Func<T>, TimeSpan?, CancellationToken)` and async overload;
  `WpfInspectorEndpoint : IAgentEndpoint`; consumer API
  `[Conditional("DEBUG")] void AttachXamlMcp(this Application application)`.

- [x] **Step 1: Create project/test shells and failing tests**

  The WPF package references Protocol and Hosting and sets `<UseWPF>true</UseWPF>`. The test project
  references WPF, Hosting, Protocol, and Server. Tests assert package TFM, `FrameworkId == "wpf"`,
  protocol version 1, false extension flags, idempotent/null attach behavior, and dispatcher
  execution on the fixture thread.

- [x] **Step 2: Build to verify RED**

  ```powershell
  dotnet test tests/XamlMcp.Wpf.Tests
  ```

  Expected: compile failures for the unimplemented fixture/dispatcher/endpoint/attach types.

- [x] **Step 3: Implement a leak-safe STA fixture**

  Start a named background thread, call `SetApartmentState(ApartmentState.STA)`, create an
  `HwndSource` or hidden `Window`, and run `Dispatcher.Run`. `InvokeAsync` marshals test delegates;
  `DisposeAsync` closes presentation sources, calls `BeginInvokeShutdown`, and joins within five
  seconds. A test repeats fixture creation/disposal and asserts every thread terminates.

- [x] **Step 4: Implement dispatcher timeout semantics**

  Use a per-instance `SemaphoreSlim` and `Dispatcher.InvokeAsync` at a named priority. On timeout,
  inspect/abort the `DispatcherOperation`: an aborted queued operation becomes `AppUnresponsive`;
  a running operation becomes `OutcomeIndeterminate`, and the semaphore follows it to completion.
  Caller cancellation aborts queued work and observes any abandoned task.

- [x] **Step 5: Implement the endpoint registry and attach lifecycle**

  Start with all UI methods disabled except `getCapabilities`; bind each future method to one
  capability entry so routing and advertisement cannot drift. Attach validates the application,
  enforces one process server, composes over `application.Dispatcher`, posts title refresh at
  `DispatcherPriority.Background`, and registers best-effort process/application shutdown cleanup.

- [x] **Step 6: Test and commit**

  ```powershell
  dotnet test tests/XamlMcp.Wpf.Tests
  dotnet test
  dotnet test -p:AvaloniaTestVersion=12.1.0
  dotnet build -c Release
  git commit -m "feat(wpf): scaffold attachment and dispatcher"
  ```

---

### Task 4: Implement WPF roots, identity, tree, search, and ancestors

**Files:**
- Create: `src/XamlMcp.Wpf/Nodes/WpfNodeRegistry.cs`
- Create: `src/XamlMcp.Wpf/Nodes/IWpfRootsProvider.cs`
- Create: `src/XamlMcp.Wpf/Nodes/WpfRootsProvider.cs`
- Create: `src/XamlMcp.Wpf/Nodes/WpfNodeText.cs`
- Create: `src/XamlMcp.Wpf/Nodes/WpfSearchCapabilities.cs`
- Create: `src/XamlMcp.Wpf/Nodes/WpfTreeService.cs`
- Create: `src/XamlMcp.Wpf/Nodes/WpfTopLevelJournal.cs`
- Modify: `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Nodes/WpfNodeRegistryTests.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Nodes/WpfRootsProviderTests.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Nodes/WpfTreeServiceTests.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Nodes/WpfSearchTests.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Nodes/WpfTopLevelJournalTests.cs`

**Interfaces:**
- Produces `WpfNodeRegistry.BeginSnapshot/Record/Resolve`, `IWpfRootsProvider.GetRoots()`, and
  `WpfTreeService.GetTree/Search/GetAncestors/SnapshotSubtree` over `DependencyObject`.

- [x] **Step 1: Write registry and traversal tests first**

  Cover stable ids across snapshots, stale snapshot/node, weak collection, two visible windows,
  secondary-dispatcher exclusion, popup `HwndSource` roots, visual/logical scopes, deterministic
  order, reference deduplication, cycle defense, depth/max-node bounds, text extraction, paging, and
  visual ancestor order. Disabled class/pseudo predicates must fail before traversal.

- [x] **Step 2: Verify RED**

  ```powershell
  dotnet test tests/XamlMcp.Wpf.Tests --filter FullyQualifiedName~Nodes
  ```

- [x] **Step 3: Implement identity and roots**

  Use `ConditionalWeakTable<DependencyObject, NodeIdBox>` plus current-snapshot weak references.
  Roots are visible `Application.Windows` on the attachment dispatcher plus live
  `PresentationSource.CurrentSources` `HwndSource.RootVisual` objects on that dispatcher, deduped by
  reference. Never return sources from another dispatcher/process.

- [x] **Step 4: Implement tree/search/ancestors**

  Visual scope uses `VisualTreeHelper`; logical scope uses `LogicalTreeHelper.GetChildren`, skipping
  non-`DependencyObject` values. Iterative/reference-set traversal prevents cycles and applies caps
  before allocation. Key props include visibility and bounded text, never Avalonia classes.

- [x] **Step 5: Add the transient top-level journal and subscriptions**

  `WpfTopLevelJournal` provides bounded `PresentationSource.AddSourceChangedHandler` subscriptions,
  removes them deterministically, and records type/name/open-close timestamps. The test must catch a
  popup that opens and closes before an after-tree could capture it. Task 8 attaches these
  subscriptions during fingerprint traversal and adds Window lifecycle integration.

- [x] **Step 6: Enable methods and commit**

  Enable `tree`, `search`, and `ancestors`; keep search extension flags false. Run WPF focused/full,
  both Avalonia legs, Release, then commit:

  ```powershell
  git commit -m "feat(wpf): inspect trees and snapshot nodes"
  ```

---

### Task 5: Implement WPF values, properties, degraded styles, and resources

**Files:**
- Create: `src/XamlMcp.Wpf/Values/WpfValueCodec.cs`
- Create: `src/XamlMcp.Wpf/Values/WpfPropertyCatalog.cs`
- Create: `src/XamlMcp.Wpf/Values/WpfPropertyService.cs`
- Create: `src/XamlMcp.Wpf/Values/WpfStyleService.cs`
- Create: `src/XamlMcp.Wpf/Values/WpfResourceService.cs`
- Modify: `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Values/WpfValueCodecTests.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Values/WpfPropertyServiceTests.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Values/WpfStyleServiceTests.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Values/WpfResourceServiceTests.cs`

**Interfaces:**
- Produces bounded `ValueDto` conversion; DP discovery/read/write/clear; `StylesResult` always
  degraded; ordered `ResourcesResult`.

- [x] **Step 1: Write the value/property matrix**

  Test null, Boolean, invariant numbers, strings, enums, `Color`, solid/complex brushes,
  `Thickness`, `Rect`, `Point`, binding, template, control reference, collection, complex summary,
  and `Unset`. Test owner/name collisions, attached/local/descriptor DPs, read-only rejection,
  SetValue/ClearValue, and Default/Inherited/Style/StyleTrigger/Local priority normalization.

- [x] **Step 2: Verify RED, then implement codec/catalog/property service**

  Use `TypeDescriptor.GetProperties`, `DependencyPropertyDescriptor.FromProperty`, and
  `GetLocalValueEnumerator`, deduped by owner/name. Use public type converters with invariant
  culture. Translate conversion/validation failures to `invalid-query` and read-only/codec gaps to
  `not-settable`; do not serialize unrestricted exception text.

  Corroborating prior art was reviewed at
  [Snoop commit `c04241f`](https://github.com/snoopwpf/snoopwpf/tree/c04241fb56e72ba46b6e6ce79f1a4c65c020185f): it likewise uses
  `DependencyPropertyDescriptor` and `DependencyPropertyHelper.GetValueSource`, and searches merged
  resource dictionaries in reverse order. M13 retains those public-API techniques but rejects
  Snoop's optional private `ResourceDictionary` field optimization as framework-version-coupled.

- [x] **Step 3: Write and implement degraded style tests**

  Walk explicit/implicit `FrameworkElement.Style`, based-on links, public setters, and triggers.
  Every success returns `Degraded: true` with the stable reason:

  ```text
  WPF exposes declared styles and value-source categories, not a complete applied cascade.
  ```

  Do not claim a selector or active trigger unless public state proves it.

- [x] **Step 4: Write and implement resource precedence tests**

  Enumerate element → logical ancestors → window → application dictionaries. Process merged
  dictionaries in WPF lookup order, dedupe shadowed keys, project non-string keys through bounded
  invariant text, and stop at `MaxResources` with `Truncated: true`.

- [x] **Step 5: Enable methods, run gates, and commit**

  Enable `props`, `set-prop`, `styles`, and `resources`. Run WPF tests, both Avalonia legs, Release,
  then commit:

  ```powershell
  git commit -m "feat(wpf): inspect properties styles and resources"
  ```

---

### Task 6: Implement screenshots and evidence-gated assets

**Files:**
- Create: `src/XamlMcp.Wpf/Values/WpfScreenshotService.cs`
- Create: `src/XamlMcp.Wpf/Assets/WpfAssetService.cs`
- Modify: `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Values/WpfScreenshotServiceTests.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Assets/WpfAssetServiceTests.cs`
- Create if proof fails: `docs/specs/2026-07-19-wpf-asset-proof-findings.md`

**Interfaces:**
- Produces `ScreenshotResult`; either a complete `AssetsResult`/`OpenAssetResult` service with both
  capability flags true, or a disabled route with recorded proof evidence.

- [x] **Step 1: Test screenshot dimensions, DPI, background, limits, and caveats**

  Host a visible-layout control in hidden HWND content. Assert PNG signature, pixel dimensions,
  `VisualTreeHelper.GetDpi` scaling, transparent/background captures, first-root fallback, stale
  refs, zero/unarranged target rejection, and encoded-byte `too-large`.

- [x] **Step 2: Implement `RenderTargetBitmap` capture**

  Validate finite positive layout dimensions and checked pixel allocation before constructing the
  bitmap. Render the requested `Visual`, encode through `PngBitmapEncoder`, probe the response cap,
  and document separate-popup/native-child-HWND limitations without returning partial data.

- [x] **Step 3: Write asset unit tests and run a fresh-template proof**

  In a disposable temp directory, run `dotnet new wpf`, add Page/Resource/Content files, build, and
  inspect the output assembly manifest. Prove `ResourceManager($"{assemblyName}.g", assembly)`
  enumerates stable logical names and each emitted pack URI round-trips through
  `Application.GetResourceStream`. Include a referenced resource assembly.

  Proof evidence (2026-07-19, SDK 10.0.301): a fresh `dotnet new wpf` app referencing a fresh
  `dotnet new wpflib` project built with zero warnings/errors. App and library `Resource` items and
  compiled `Page` items appeared in their `*.g.resources` sets and all five emitted identifiers
  round-tripped through `Application.GetResourceStream`. Manifest `.baml` keys require projection
  back to their public `.xaml` pack paths; raw `.baml` pack paths fail. A `Content` item copied to
  output but did not appear in the manifest and is therefore not advertised.

- [x] **Step 4: Choose the asset capability from evidence**

  If the proof passes, implement sorted app/referenced-assembly pack identifiers, enumeration-bound
  opening, content-type inference, one-byte-over-cap detection, and no file/remote URI access. If
  any required cell fails, keep both methods disabled and write the exact command/result to the
  findings document. Do not ship partial `open-asset` support.

- [x] **Step 5: Run gates and commit**

  Enable screenshot and the evidence-selected asset state. Run WPF tests, both Avalonia legs,
  Release, and pack `XamlMcp.Wpf`, then commit:

  ```powershell
  git commit -m "feat(wpf): capture visuals and package assets"
  ```

---

### Task 7: Implement routed input, semantic actions, commands, and raw-input proof

**Files:**
- Create: `src/XamlMcp.Wpf/Interaction/WpfKeyVocabulary.cs`
- Create: `src/XamlMcp.Wpf/Interaction/WpfInputService.cs`
- Create: `src/XamlMcp.Wpf/Interaction/WpfActionPatterns.cs`
- Create: `src/XamlMcp.Wpf/Interaction/WpfActionService.cs`
- Create: `src/XamlMcp.Wpf/Interaction/WpfCommandSlots.cs`
- Modify: `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Interaction/WpfKeyVocabularyTests.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Interaction/WpfInputServiceTests.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Interaction/WpfActionServiceTests.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Interaction/WpfCommandSlotsTests.cs`
- Create: `docs/specs/2026-07-19-wpf-raw-input-proof-findings.md`

**Interfaces:**
- Produces routed `InputResult`, provider-backed `ActionResult`, command slots, exact advertised
  pattern verbs, and evidence-selected `input-raw` state.

- [x] **Step 1: Pin the key vocabulary**

  Build the 223-name vocabulary from the M10 ledger's checked-in immutable names. In WPF tests,
  assert 223 defined names, 202 mappings, and the ledger's exact 21 unavailable names. In the
  existing two-leg Avalonia tests, enumerate each line's `Key` names and prove every name still
  parses. Test case-insensitivity, numeric-string rejection, and `invalid-query` versus
  `unsupported-capability`.

- [x] **Step 2: Write routed input tests, then implement**

  Test click/move/wheel hit testing and center coordinates; direct key down/up/press; Unicode text;
  button/click-count/delta/modifier parsing; no-ref primary-root coordinates; actual target type/name;
  and focus/capture/`Mouse.DirectlyOver` limitations. Construct public WPF event args and raise them
  on the resolved route; return mechanism `routed` and never claim OS input. Reject every non-empty
  modifier request as `unsupported-capability`, because the public event constructors cannot inject
  modifier state.

- [x] **Step 3: Write action/provider tests, then implement**

  Create/retrieve `UIElementAutomationPeer`, call `GetPattern`, and map exactly invoke, toggle,
  value, rangeValue, expand/collapse, select/add/remove, and scroll provider interfaces. Assert
  provider absence/read-only/bounds/cannot-execute failures. `props.patterns` must equal the verbs
  dispatch accepts.

- [x] **Step 4: Implement public command-slot discovery**

  Discover `ICommand` properties plus matching parameter properties through descriptors, return
  deterministic owner/property order, require owner/property selection on ambiguity, convert an
  explicit argument through `ValueDto`, recheck `CanExecute`, then execute.

- [x] **Step 5: Run the raw-input experiment outside production source**

  Build a disposable WPF host exercising `InputManager.ProcessInput` for click, move, key, and text.
  Record event order, focus, hit target, modifiers, coordinates, capture, and state change. Only if
  all minimum cells pass add the raw implementation and advertise `input-raw`; otherwise keep false.
  Commit the findings document either way. Raw wheel remains false unless separately proved.

  Proof evidence (2026-07-19, SDK 10.0.301): public `InputManager.ProcessInput` delivered all six
  submitted routed events and triggered one button click, but mouse coordinates followed the
  physical cursor, mouse-down reported `Released`, `Mouse.DirectlyOver` stayed false, requested
  modifiers could not be injected, and the semantic click reordered after the later move. The
  minimum matrix therefore failed; `input-raw` remains false. Full evidence is in
  `docs/specs/2026-07-19-wpf-raw-input-proof-findings.md`.

- [x] **Step 6: Run gates and commit**

  Enable `input`, `action`, and `action.command`; select `input-raw` from evidence. Run WPF focused/
  full tests, both Avalonia legs, Release, then commit:

  ```powershell
  git commit -m "feat(wpf): synthesize input and invoke actions"
  ```

---

### Task 8: Implement mutation observation and scoped snapshots

**Files:**
- Create: `src/XamlMcp.Wpf/Observation/WpfTreeFingerprint.cs`
- Create: `src/XamlMcp.Wpf/Observation/WpfChangeDiff.cs`
- Create: `src/XamlMcp.Wpf/Observation/WpfObservationService.cs`
- Modify: `src/XamlMcp.Wpf/Nodes/WpfTopLevelJournal.cs`
- Modify: `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Observation/WpfFingerprintDiffTests.cs`
- Test: `tests/XamlMcp.Wpf.Tests/Observation/WpfObservationServiceTests.cs`

**Interfaces:**
- Produces `WpfObservationService.RunObservedAsync<TResult>` returning result, bounded digest, and
  optional fresh snapshot; integrates every mutating endpoint method.

- [x] **Step 1: Port only DTO-level diff invariants in failing tests**

  Test structural paths, add/remove totals, property old/new values, transient popup/window journal,
  render-changed window names, per-category caps, effective settle value, attribution, no-observe
  fast path, targetSubtree/window snapshots, and invalid snapshot option.

- [x] **Step 2: Implement WPF fingerprints and diff**

  Reuse no Avalonia UI type. Fingerprint bounded WPF structural identity, selected normalized
  dependency-property values, top-level state, and optional per-window render hashes. Cap lists
  while retaining true totals.

- [x] **Step 3: Implement the settle cycle on the one dispatcher**

  Capture before state, mutate once, await the clamped 0–5000 ms quiet window without blocking the
  dispatcher, capture after state, merge journal/diff, and optionally mint a fresh snapshot. Extend
  dispatcher timeout by settle duration exactly once.

- [x] **Step 4: Wire all mutations and prove timeout attribution**

  Integrate set-prop, input, and action (pseudo-class remains disabled). Force queued-before-start
  and begun-before-timeout branches with observation enabled; assert no fire-and-forget mutation
  overlaps the next RPC.

- [x] **Step 5: Run gates and commit**

  Enable `observe`, run WPF full, both Avalonia legs, Release, then commit:

  ```powershell
  git commit -m "feat(wpf): observe mutation effects"
  ```

---

### Task 9: Add WPF live host, public sample, MCP loop, and Driver choreography

**Files:**
- Create: `tests/WpfTestHost/WpfTestHost.csproj`
- Create: `tests/WpfTestHost/App.xaml`
- Create: `tests/WpfTestHost/App.xaml.cs`
- Create: `tests/WpfTestHost/MainWindow.xaml`
- Create: `tests/WpfTestHost/MainWindow.xaml.cs`
- Create: `samples/WpfSampleApp/WpfSampleApp.csproj`
- Create: `samples/WpfSampleApp/App.xaml`
- Create: `samples/WpfSampleApp/App.xaml.cs`
- Create: `samples/WpfSampleApp/MainWindow.xaml`
- Create: `samples/WpfSampleApp/MainWindow.xaml.cs`
- Create: `samples/WpfSampleApp/Assets/fixture.txt`
- Create: `tests/XamlMcp.Wpf.Tests/EndToEnd/WpfProcessFixture.cs`
- Create: `tests/XamlMcp.Wpf.Tests/EndToEnd/LiveWpfAgentTests.cs`
- Create: `tests/XamlMcp.Wpf.Tests/EndToEnd/LiveWpfMcpTests.cs`
- Create: `tests/XamlMcp.Wpf.Tests/EndToEnd/WpfDriverLiveTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj`
- Modify: `XamlMcp.slnx`

**Interfaces:**
- Produces a presentable sample and automated out-of-process proof through agent RPC, real MCP SDK
  client, and opt-in Driver.

- [x] **Step 1: Build the deterministic test host**

  Add named Button, TextBox, Slider, Expander, ListBox, ScrollViewer, resource-backed text/image,
  popup/context menu, command target, and native `Microsoft.Win32.OpenFileDialog` trigger. Call
  `Application.AttachXamlMcp()` from `OnStartup`; expose no test-only RPC.

- [x] **Step 2: Add live agent loop**

  Launch the built host hidden, isolate `XAML_MCP_DIR`, discover by pid/start time, authenticate,
  and call every enabled RPC. Assert disabled predicates/pseudo-class, stale refs, screenshot PNG,
  mutation digest, and the evidence-selected raw/assets states.

- [x] **Step 3: Build the public sample**

  Use the same feature families but present them as an inspector playground with readable sections,
  status text, and a non-destructive native-dialog button. Do not turn the sample into a hidden test
  rig.

- [x] **Step 4: Add the real MCP SDK loop**

  Start `XamlMcp.Server` through `StdioClientTransport`; invoke list-apps, attach, tree, search,
  props, set-prop, styles, resources, screenshot, input, action, observe, and evidence-enabled asset
  tools. Assert image content blocks and text/metadata blocks, not merely JSON-RPC success.

- [x] **Step 5: Add opt-in Driver coverage for all four tools**

  With `--enable-driver`, run window-list; activate/move/resize through window-act; trigger the
  native picker via input/action; run dialog-wait and dialog-act cancel. Assert attached-process
  ownership, baseline-before-delta, stale ref after close, and no control values in dialog output.

- [x] **Step 6: Run live/full gates and commit**

  ```powershell
  dotnet test tests/XamlMcp.Wpf.Tests
  dotnet test
  dotnet test -p:AvaloniaTestVersion=12.1.0
  dotnet build -c Release
  git commit -m "test(wpf): prove the live MCP and Driver workflows"
  ```

---

### Task 10: Package, document, review, and close M13

**Files:**
- Modify: `README.md`
- Modify: `docs/framework-feature-matrix.md`
- Modify: `docs/roadmap.md`
- Modify: `docs/specs/2026-07-19-m13-wpf-agent-design.md`
- Modify: `docs/specs/2026-07-19-m10-protocol-recommendation.md` only if implementation disproved it
- Modify: `docs/plans/M13-wpf-agent.md`

**Interfaces:**
- Produces installable `XamlMcp.Agent.Hosting` and `XamlMcp.Wpf` packages, verified consumer setup,
  accurate support docs, protocol-v1 desktop stability statement, closing commit, and tag `m13`.

- [x] **Step 1: Run the fresh-template package gate**

  Pack Protocol, Hosting, WPF, and Server to a disposable local feed. Create a fresh `dotnet new
  wpf` app, add the local `XamlMcp.Wpf` package, copy only the README attach snippet, and build/run
  Debug. Assert it appears in list-apps and answers tree. Build/run Release and assert no discovery
  file appears because the `[Conditional("DEBUG")]` call site is absent.

- [x] **Step 2: Update public documentation from live evidence**

  Add WPF install/attach/security/single-dispatcher/capability/style/screenshot/input/assets/Driver
  sections. Promote matrix cells to **S** or **C** only for live-proved behavior; mark raw/assets
  **U** if their proofs failed. State that version 1 is stable only for Avalonia and WPF desktop
  in-process agents; M14/M15 may bump it.

- [x] **Step 3: Run the complete verification gate**

  ```powershell
  dotnet test tests/XamlMcp.Wpf.Tests
  dotnet test
  dotnet test -p:AvaloniaTestVersion=12.1.0
  dotnet build -c Release
  dotnet pack src/XamlMcp.Agent.Hosting -c Release
  dotnet pack src/XamlMcp.Wpf -c Release
  dotnet pack src/XamlMcp.Server -c Release
  git diff --check
  ```

  Then rerun the real MCP, opt-in Driver, and fresh-template package gates from clean committed HEAD.

- [x] **Step 4: Audit every M13 requirement**

  Map each M13 design exit criterion and every enabled/disabled capability to an authoritative test,
  live log, package artifact, or documentation row. Mechanically prove the Hosting assembly has no
  UI reference, all endpoint routes share capability entries, all public Protocol DTO names remain
  v1-compatible, and no M12 file entered an M13 commit.

- [x] **Step 5: Run cumulative review and resolve findings**

  Review from `m10..HEAD` for security/transport regressions, UI-thread ownership, weak identity,
  unbounded allocation, exception leakage, false capability claims, raw/asset assumption drift,
  package consumer friction, and documentation contradictions. Record every finding and disposition
  under `## Review disposition` below.

- [x] **Step 6: Close and tag**

  Check every plan box, set the M13 design and roadmap to `done (2026-07-19)`, commit only M13-owned
  files, and tag the closing commit:

  ```powershell
  git commit -m "feat(m13): ship the WPF agent"
  git tag m13
  git status --short
  git show --stat --oneline m13
  ```

  Expected final status: only concurrent M14 work and unrelated `.mcp.json`/scratch files remain.

## Review disposition

Reviewed M13's cumulative commits from `m10..HEAD`, separating interleaved M12/M14 commits by path,
plus the closing worktree diff. The review covered transport/authentication, UI-thread ownership,
identity and bounds, exception translation, capabilities, package consumption, and documentation.

### Findings and resolutions

| Finding | Severity | Resolution |
|---|---|---|
| M12's bare deep-tree regression was still open although the roadmap assigned it to M13 stabilization. | high | Added a wire-safe default/maximum depth of 24 in both agents and the MCP schema. Larger values return typed `invalid-query`; the former failing live cell now succeeds. The DTO property name/type/null default remain v1-compatible. |
| `dotnet pack XamlMcp.Server` leaked the server's `net10.0` global property into the `net10.0-windows` Driver child build. | high | Removed `TargetFramework`/`RuntimeIdentifier` from the nested MSBuild invocation. A normal Release pack now contains the Driver payload under `tools/net10.0/any/driver/`. |
| The first out-of-process test covered every action RPC but only one action verb. | medium | Expanded the deterministic host and live pipe loop to execute invoke, toggle, value, rangeValue, expand, collapse, select, add/remove selection, scroll, and command. |
| Native file-dialog cancellation may initially report `still-open` because UIA invocation returns before HWND destruction. | medium | The Driver live gate now accepts the documented intermediate state and polls the same opaque ref until `stale-dialog`, proving closure and ref lifetime. |
| Visual Studio's closest WPF inspector is a useful benchmark but has no reusable public source. | documentation | Recorded Visual Studio as behavioral prior art and pinned open-source Snoop as the source-level reference; neither substitutes for repository live evidence. |
| Public `InputManager.ProcessInput` did not preserve requested mouse target/state/modifiers/order. | capability decision | `input-raw` closes as false/unsupported. Routed input remains enabled with explicit synthetic limitations and mechanism attribution. |
| WPF exposes no public asset enumeration API. | capability decision | Fresh SDK template and package-consumer proofs passed `*.g.resources` enumeration and pack opening, so `assets`/`open-asset` close true with the compiler-convention caveat. |
| Valid routed-input modifiers were parsed but discarded, so a modified gesture could report success after running unmodified. | high | Added a typed `unsupported-capability` failure for every non-empty valid modifier list while retaining `invalid-query` for unknown names; focused and live input tests cover the honest boundary. |
| WPF display truncation could retain a lone high surrogate and duplicated Avalonia's pure text rule. | high | Moved surrogate-safe display truncation and divergent digest text windows into Protocol rules used by both agents; boundary and tail-only-change tests pin the behavior. |
| WPF screenshot, render-hash, and asset ceilings were independently declared. | medium | Added the planned WPF `ResponseLimits` source and routed all three services through its shared byte/pixel ceilings. |
| The three WPF observed-mutation wrappers repeated result/digest/snapshot splice logic. | low | Added one typed `RunObserved<TResult>` helper; each mutating route now supplies only its mutation and record attachment expression. Timeout budgeting remains centralized at route registration. |
| Avalonia and WPF diff implementations duplicated protocol constants and text-window behavior. | medium | Moved the category cap, attribution text, first-difference, and surrogate-safe window rules to Protocol. Kept framework-specific node comparison local: Avalonia has typed facts while WPF intentionally diffs a normalized property map, and a generic UI-facts abstraction would widen the rejected cross-framework boundary. |
| Avalonia and WPF value codecs duplicated invariant safe text, numeric recognition, and bounded `ValueDto` construction. | medium | Moved those pure CLR rules to Protocol and used them from both agents. The shared bound now also avoids splitting surrogate pairs. |
| The two live-test fixtures repeat some process/framing scaffolding and intentionally differ. | low | No product change. A shared project would add test-infrastructure scope while preserving WPF's start-time anti-PID-reuse check, Windows TFM paths, readiness loop, and 16 MiB frame ceiling (needed for an 8 MiB binary screenshot after JSON/base64); Avalonia's 4 MiB ceiling is a separate assertion. Consolidation is rejected until a third live fixture establishes a stable common boundary. |
| `OpenAsset` re-enumerated every candidate assembly to validate each identifier. | medium | `GetAssets` now atomically publishes the exact issued identifier map; `OpenAsset` validates against that immutable snapshot and never re-enumerates. Tests require prior issuance and count enumeration calls. |
| `getProps` discovered command slots twice. | low | Discover command slots once, build DTOs from that result, and pass its presence to action-pattern discovery. |
| The synchronous and asynchronous dispatcher overloads duplicated timeout/abort/gate logic. | medium | The synchronous overload now delegates through `Task.FromResult` to the single asynchronous implementation. Dispatcher affinity, cancellation, queued abort, and started-operation timeout tests remain authoritative. |
| Observed subtree snapshots bypassed the new wire-safe tree depth. | high | Both agents now cap observation snapshots at `TreeRequest.MaximumDepth`; direct snapshot tests prove the serialized tree stops at 24 edges. |
| The WPF live asset assertion depended on the checkout's newline convention. | medium | The clean-archive gate reproduced CRLF while the active worktree used LF. The test now verifies the decoded payload while accepting either terminal newline convention; the asset bytes themselves remain opaque and unchanged. |

No unresolved finding remains. The targeted edits to M12's live regression and historical findings
ledger are intentional M13 ownership of the follow-up explicitly assigned by the M12 roadmap; no
other M12 implementation or sample change is included in the M13 closeout.

### Audit evidence

| Requirement | Evidence |
|---|---|
| Hosting has no UI dependency | Release assembly references only BCL assemblies and `XamlMcp.Protocol`; hosting boundary reflection tests pass. |
| Route/capability lockstep | All 13 WPF UI RPC routes are declared through `Enabled`/`Disabled` entries in one endpoint dictionary; endpoint tests assert routing and advertised flags. |
| Protocol v1 compatibility | Serialization suites pass on both Avalonia lines and WPF. Public DTO property names/types remain unchanged; the key vocabulary retains 223 names. Tree's existing nullable depth receives a bounded semantic default. |
| Enabled/disabled WPF surface | 87 non-Driver WPF tests pass plus the opt-in Driver live test. Direct agent and real MCP loops cover enabled tools; pseudo/style predicates and raw input return typed capability errors. |
| Avalonia migration | 418 tests pass on each of Avalonia 11.3.18 and 12.1.0, with only the two opt-in Avalonia Driver tests skipped in normal runs; Driver unit suite passes 47. |
| Packages | Release build has zero warnings/errors. Hosting, WPF, and Server packages build; WPF nuspec depends on Hosting/Protocol and the server nupkg contains its Windows Driver payload. |
| Fresh consumer | SDK 10.0.301 WPF template + local `XamlMcp.Wpf` 0.1.0-dev package: Debug appears in `list-apps` and returns one tree root; Release emits zero discovery files. |
| Driver | Interactive WPF live test passes window-list, activate/move/resize, dialog-wait, cancel, structure-only output, and stale-ref checks. |
