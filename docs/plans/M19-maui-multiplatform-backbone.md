# M19 MAUI Multiplatform Backbone Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use
> checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship one `XamlMcp.Maui` package whose shared logical inspector runs on Windows and
Android, whose platform backends honestly implement every advertised capability, and whose
transport can attach to desktop processes or ADB-forwarded Android app instances without changing
protocol version 1.

**Architecture:** Refactor the server client and app catalog around authenticated duplex streams
and opaque catalog instances while preserving the desktop discovery schema and PID attach path.
Inside `XamlMcp.Maui`, compose shared logical services through narrow platform contracts, then add
target-specific Windows and Android lifecycle, view, rendering, input, action, journal, packaged
file, and transport implementations. Keep protocol node refs bound only to MAUI logical elements;
resolve `Handler.PlatformView` for one dispatched operation and never retain it in the registry.

**Tech Stack:** .NET 10, .NET MAUI 10.0.80, `net10.0`,
`net10.0-windows10.0.19041.0`, `net10.0-android` with Android API 26 floor, WinUI 3,
Android SDK/ADB, xUnit 2.9.3, ModelContextProtocol 1.4.1, JSON-RPC framing over named pipes or
forwarded TCP streams, MSBuild build-transitive targets, and the pinned `_reference/maui` clone at
tag `10.0.80` / commit `f9b311be07`.

**Status:** Implementation is complete, but closeout gates are reopened after final-review changes
to packaged Android listener cleanup and catalog lifecycle behavior. Evidence recorded below for
earlier commits remains historical; Task 15 must rerun the emulator, Windows live, package
consumer, package inspection, and full regression gates on the final binary before M19 returns to
`done` or receives an `m19` tag.

## Global Constraints

- The approved design is
  `docs/specs/2026-07-19-m19-maui-multiplatform-backbone-design.md`. Amend that document before
  changing an architectural decision, then update this plan, then change code.
- M15 remains closed. Never rewrite its design, closeout commit, or `m15` tag. M19 closes with a
  new annotated `m19` tag after every gate passes.
- Keep `ProtocolInfo.ProtocolVersion = 1` and `ProtocolInfo.DiscoverySchemaVersion = 1`. Desktop
  discovery JSON and `attach(pid)` remain compatible; Android metadata is an internal catalog
  concern, not a desktop discovery-schema extension.
- One public package and one `UseXamlMcp()` call cover neutral, Windows, and Android targets. Do not
  add an Android companion package or platform-specific public setup method.
- The package targets `net10.0;net10.0-windows10.0.19041.0;net10.0-android`. Set Android
  `SupportedOSPlatformVersion` to `26.0` and reject consuming Android projects below API 26 from a
  build-transitive target.
- The Android workload is required for full restore/build/pack. Default unit tests remain runnable
  without ADB or a device. Emulator tests require `XAMLMCP_ANDROID_LIVE=1`; physical-device tests
  additionally require `XAMLMCP_ANDROID_PHYSICAL=1`.
- Shared MAUI code may reference public MAUI abstractions but no WinUI, Android, or future UIKit
  type. Platform folders may reference only their target SDK. Keep conditional compilation at
  composition/public-entry boundaries instead of method bodies.
- Protocol refs identify only `IVisualTreeElement` instances. Never put a WinUI
  `DependencyObject`, Android `View`, activity, window, handler, or platform view into
  `MauiNodeRegistry`.
- Resolve and validate `Handler.PlatformView` during each platform operation. Do not cache a strong
  platform-view reference across calls.
- Capabilities and routes come from one immutable descriptor table. Disabled tools, predicates,
  mechanisms, and native scopes return `unsupported-capability`; node-dependent gaps return the
  established typed error without changing the global capability map.
- Windows advertises raw input only. Android advertises routed input and never claims OS-level raw
  injection. Both report the mechanism actually used.
- `props.complete` remains false. `styles` is always degraded. MAUI visual states never become
  protocol pseudo-classes.
- Android credentials stay in app-private storage and authenticated streams. Never log or return
  descriptor tokens, pipe names, forwarded ports, private paths, or raw ADB output.
- `MauiAsset` manifest generation excludes its own reserved logical name, sorts normalized inputs,
  declares incremental inputs/outputs, and replaces the output only when bytes differ.
- Changes to Hosting, Protocol, Server, or Driver require desktop compatibility tests plus both
  Avalonia test legs, WPF, and WinUI regressions. MAUI-only changes still run both Avalonia legs at
  each public slice boundary.
- Use test-first commits. A deliberately failing-test commit must be immediately followed by its
  green implementation commit; never end a work session with `master` red.
- Preserve unrelated worktree state. At plan creation `.mcp.json` is untracked and user-owned.
  Re-run `git status --short` before staging and stage only M19 paths.

---

## Planned File Structure

### Transport-neutral client and catalog

- Create `src/XamlMcp.Server/Transport/IAgentConnector.cs` and
  `src/XamlMcp.Server/Transport/NamedPipeAgentConnector.cs`.
- Create `src/XamlMcp.Server/Catalog/AgentCatalogItem.cs`, `IAgentCatalogSource.cs`,
  `CompositeAgentCatalog.cs`, and `DesktopDiscoveryCatalogSource.cs`.
- Create `src/XamlMcp.Server/Android/AdbClient.cs`, `AndroidAgentDescriptor.cs`,
  `AndroidAdbCatalogSource.cs`, `AndroidForwardConnector.cs`, and `AndroidServerOptions.cs`.
- Modify `src/XamlMcp.Server/AgentClient.cs`, `AgentSession.cs`, `Program.cs`,
  `Tools/AppTools.cs`, `DriverHostFactory.cs`, and `XamlMcp.Server.csproj`.
- Add focused tests under `tests/XamlMcp.Tests/Mcp/Transport/`, `Mcp/Catalog/`, and
  `Mcp/Android/`.

### Shared MAUI core

- Create `src/XamlMcp.Maui/Composition/MauiInspectorComposition.cs` and
  `MauiCapabilityDescriptor.cs`.
- Create contracts under `src/XamlMcp.Maui/Platform/` for lifecycle, dispatcher, view resolution,
  screenshots, input, actions, packaged files, journal, and agent hosting.
- Add shared implementations under `src/XamlMcp.Maui/Styles/`, `Assets/`, and `Observation/`.
- Modify the endpoint, logical tree/property services, runtime/lifetime, builder extensions, and
  project/package build assets.

### Windows MAUI backend

- Create target-specific implementations under `src/XamlMcp.Maui/Platforms/Windows/` for
  lifecycle/composition, handler resolution, screenshots, raw input, actions, packaged files, and
  the platform journal.
- Extend Windows live fixtures and tests under `tests/XamlMcp.Maui.Tests/Windows/` and `Live/`.

### Android MAUI backend

- Create target-specific implementations under `src/XamlMcp.Maui/Platforms/Android/` for
  lifecycle/composition, main-looper dispatch, handler resolution, loopback hosting/private
  descriptor, screenshots, routed input, actions, packaged files, and the platform journal.
- Add an Android test host and opt-in host-side tests under `tests/MauiAndroidTestHost/` and
  `tests/XamlMcp.Maui.Tests/Android/`.
- Multi-target `samples/MauiSampleApp` and add Android platform metadata/assets.

---

## Task 1: Commit the M19 plan and governance state

**Files:**

- Create: `docs/plans/M19-maui-multiplatform-backbone.md`
- Modify: `docs/roadmap.md`

**Produces:** An executable plan linked to an M19 roadmap row at `plan written`.

- [x] **Step 1: Mark M19 as plan written**

  Change only the M19 status cell from `not started` to `plan written (2026-07-19)`. Keep M15 done
  and keep M20/M21 not started.

- [x] **Step 2: Audit the plan mechanically**

  ```powershell
  rg -n "TO[D]O|TB[D]|placeholde[r]|similar t[o]|et[c]\." docs/plans/M19-maui-multiplatform-backbone.md
  git diff --check
  git status --short
  ```

  Expected: no unfinished drafting markers, no whitespace errors, and only the plan, roadmap,
  and preserved `.mcp.json` appear.

- [x] **Step 3: Commit the plan separately**

  ```powershell
  git add docs/plans/M19-maui-multiplatform-backbone.md docs/roadmap.md
  git commit -m "docs(m19): plan the MAUI multiplatform backbone"
  ```

---

## Task 2: Make the authenticated client stream-based

**Files:**

- Create: `src/XamlMcp.Server/Transport/IAgentConnector.cs`
- Create: `src/XamlMcp.Server/Transport/NamedPipeAgentConnector.cs`
- Modify: `src/XamlMcp.Server/AgentClient.cs`
- Test: `tests/XamlMcp.Tests/Mcp/Transport/AgentClientStreamTests.cs`
- Test: `tests/XamlMcp.Tests/Mcp/Transport/NamedPipeAgentConnectorTests.cs`
- Test: existing `tests/XamlMcp.Tests/Mcp/AgentClientTests.cs`

**Interfaces:**

```csharp
internal interface IAgentConnector
{
    string Kind { get; }
    bool IsLocalWindowsProcess { get; }
    ValueTask<Stream> ConnectAsync(CancellationToken cancellationToken);
}

internal sealed class AgentClient : IAsyncDisposable
{
    internal static Task<AgentClient> ConnectAsync(
        IAgentConnector connector,
        string token,
        string sanitizedDisplayName,
        CancellationToken cancellationToken = default);
}
```

The client owns and disposes the returned duplex stream. The connector owns only resources needed
to establish or tear down that stream.

- [x] **Step 1: Add failing stream-contract tests**

  Use a paired in-memory duplex stream fixture to prove authentication, serialized calls,
  malformed/oversized responses, caller cancellation before I/O, cancellation after I/O, deadline
  death, disconnect, and disposal without any named-pipe type. Add a reflection assertion that
  `AgentClient` fields and constructors contain `Stream`, not `NamedPipeClientStream`.

- [x] **Step 2: Verify RED**

  ```powershell
  dotnet test tests/XamlMcp.Tests --filter "FullyQualifiedName~AgentClientStreamTests|FullyQualifiedName~NamedPipeAgentConnectorTests"
  ```

  Expected: compile failures for `IAgentConnector` and the stream-based overload.

- [x] **Step 3: Extract named-pipe connection policy and generalize AgentClient**

  Move `PipeOptions.CurrentUserOnly`, the five-second connect deadline, and sanitized PID timeout
  wording to `NamedPipeAgentConnector`. Keep framing, authentication, call ordering, response caps,
  fatal-stream rules, and protocol parsing in `AgentClient`. Never include token or endpoint data in
  exception text.

- [x] **Step 4: Run transport and desktop compatibility gates**

  ```powershell
  dotnet test tests/XamlMcp.Tests --filter "FullyQualifiedName~AgentClient|FullyQualifiedName~AppCatalog|FullyQualifiedName~ToolContractTests|FullyQualifiedName~LiveAttachTests|FullyQualifiedName~LiveMcpTests"
  dotnet test tests/XamlMcp.Wpf.Tests --filter FullyQualifiedName~Live
  dotnet test tests/XamlMcp.WinUI.Tests --filter FullyQualifiedName~Live
  ```

  Expected: all existing named-pipe behavior remains green.

  Verification: 49 focused client/catalog/MCP/live tests passed in Debug; WPF live passed 2 with
  its opt-in Driver cell skipped; WinUI live passed 7 with its opt-in Driver/package cells skipped.
  The server Release build completed with zero warnings and errors. WPF/WinUI live hosts were run
  in Debug because their public attach calls are intentionally compiled out of Release consumers.

- [x] **Step 5: Commit**

  ```powershell
  git commit -m "refactor(server): authenticate agents over duplex streams"
  ```

---

## Task 3: Introduce opaque catalog instances without breaking PID attach

**Files:**

- Create: `src/XamlMcp.Server/Catalog/AgentCatalogItem.cs`
- Create: `src/XamlMcp.Server/Catalog/IAgentCatalogSource.cs`
- Create: `src/XamlMcp.Server/Catalog/CompositeAgentCatalog.cs`
- Create: `src/XamlMcp.Server/Catalog/DesktopDiscoveryCatalogSource.cs`
- Modify: `src/XamlMcp.Server/AppCatalog.cs`
- Modify: `src/XamlMcp.Server/AgentSession.cs`
- Modify: `src/XamlMcp.Server/Tools/AppTools.cs`
- Modify: `src/XamlMcp.Server/Program.cs`
- Test: `tests/XamlMcp.Tests/Mcp/Catalog/CompositeAgentCatalogTests.cs`
- Test: `tests/XamlMcp.Tests/Mcp/Catalog/DesktopDiscoveryCatalogSourceTests.cs`
- Test: `tests/XamlMcp.Tests/Mcp/AppCatalogTests.cs`
- Test: `tests/XamlMcp.Tests/Mcp/ToolContractTests.cs`
- Test: `tests/XamlMcp.Tests/Mcp/AgentSessionTests.cs`

**Interfaces:**

```csharp
internal sealed record AgentCatalogItem(
    string InstanceId,
    string Platform,
    string ProcessName,
    string? MainWindowTitle,
    string FrameworkId,
    string FrameworkVersion,
    DateTime StartedUtc,
    int? LocalProcessId,
    DateTime? LocalProcessStartedUtc,
    string? Device,
    string? Package,
    string Token,
    IAgentConnector Connector);

internal interface IAgentCatalogSource
{
    ValueTask<IReadOnlyList<AgentCatalogItem>> ListAsync(CancellationToken cancellationToken);
}

internal sealed record AttachSelector(string? InstanceId, int? Pid);
```

Desktop `InstanceId` is stable for one discovery entry and contains no credential. Use a
base64url/SHA-256 digest over the source kind, PID, and process-start marker, never the token or pipe
name. `list-apps` serializes `instanceId`, `platform`, optional `pid`, device/package, and existing
sanitized metadata.

- [x] **Step 1: Pin legacy and new tool contracts with failing tests**

  Assert that desktop listing still contains its integer `pid`, adds `instanceId` and
  `platform:"windows"`, and never contains `pipeName`, `token`, or connector internals. Prove
  `attach(pid)` and `attach(instanceId)` select the same item. Prove duplicate instance IDs are
  rejected, failed replacement attach preserves the current session, and nonlocal selection calls
  Driver detach rather than `OnAttached`.

- [x] **Step 2: Verify RED**

  ```powershell
  dotnet test tests/XamlMcp.Tests --filter "FullyQualifiedName~Catalog|FullyQualifiedName~AgentSession|FullyQualifiedName~ToolContractTests"
  ```

  Expected: failures for missing opaque-instance fields and source abstraction.

- [x] **Step 3: Implement the composite and migrate desktop discovery**

  Preserve `AppCatalog.ListLive(directory)` as a compatibility facade used by existing tests, but
  route production DI through `CompositeAgentCatalog`. Keep desktop PID/start-time pruning and
  delete-if-unchanged behavior byte-compatible.

- [x] **Step 4: Update MCP attach without requiring both selectors**

  Define the MCP method with optional `string? instanceId = null, int? pid = null`; require exactly
  one. Update descriptions to prefer instance ID and document PID as desktop compatibility. Store
  the selected item in `AgentSession` so Driver availability follows
  `Connector.IsLocalWindowsProcess`.

- [x] **Step 5: Run repository-wide shared regressions**

  ```powershell
  dotnet test
  dotnet test -p:AvaloniaTestVersion=12.1.0
  dotnet test tests/XamlMcp.Wpf.Tests
  dotnet test tests/XamlMcp.WinUI.Tests
  dotnet build XamlMcp.slnx -c Release
  ```

  Expected: both Avalonia lines and every desktop framework remain green.

  Verification: the default and Avalonia 12.1 full Debug matrices each passed 427 shared tests,
  47 Driver tests, 87 WPF tests, 59 WinUI tests, and 72 deterministic MAUI tests; only documented
  opt-in cells skipped. Concurrent uncommitted WinUI nullability work made the shared-worktree
  Release build fail outside M19. A clean `git archive` of `557f4fc` then passed the full Release
  solution build with zero warnings and errors, proving the committed catalog slice is green.

- [x] **Step 6: Commit**

  ```powershell
  git commit -m "refactor(server): attach through opaque catalog instances"
  ```

---

## Task 4: Multi-target MAUI and compose narrow platform contracts

**Files:**

- Modify: `src/XamlMcp.Maui/XamlMcp.Maui.csproj`
- Create: `src/XamlMcp.Maui/Composition/MauiCapabilityDescriptor.cs`
- Create: `src/XamlMcp.Maui/Composition/MauiInspectorComposition.cs`
- Create: `src/XamlMcp.Maui/Platform/IMauiPlatformLifecycle.cs`
- Create: `src/XamlMcp.Maui/Platform/IMauiPlatformDispatcher.cs`
- Create: `src/XamlMcp.Maui/Platform/IMauiPlatformViewResolver.cs`
- Create: `src/XamlMcp.Maui/Platform/IMauiScreenshotBackend.cs`
- Create: `src/XamlMcp.Maui/Platform/IMauiInputBackend.cs`
- Create: `src/XamlMcp.Maui/Platform/IMauiActionBackend.cs`
- Create: `src/XamlMcp.Maui/Platform/IMauiPackagedFileBackend.cs`
- Create: `src/XamlMcp.Maui/Platform/IMauiPlatformJournal.cs`
- Create: `src/XamlMcp.Maui/Platform/IMauiAgentHost.cs`
- Create: `src/XamlMcp.Maui/Platforms/Unsupported/UnsupportedMauiPlatform.cs`
- Modify: `src/XamlMcp.Maui/MauiAgentBuilderExtensions.cs`
- Modify: `src/XamlMcp.Maui/MauiAgentRuntime.cs`
- Modify: `src/XamlMcp.Maui/MauiAgentLifetime.cs`
- Modify: `src/XamlMcp.Maui/MauiInspectorEndpoint.cs`
- Modify: `src/XamlMcp.Maui/Dispatch/MauiDispatcher.cs`
- Test: `tests/XamlMcp.Maui.Tests/Composition/MauiCompositionTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Endpoint/MauiInspectorEndpointTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Attach/MauiAgentBuilderExtensionsTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Attach/MauiAgentLifetimeTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj`

**Interfaces:**

```csharp
internal interface IMauiPlatformDispatcher
{
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> callback,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default);
}

internal interface IMauiPlatformViewResolver
{
    ValueTask<MauiPlatformViewLease> ResolveAsync(
        IVisualTreeElement element, CancellationToken cancellationToken);
}

internal interface IMauiScreenshotBackend
{
    Task<ScreenshotResult> CaptureAsync(
        MauiPlatformViewLease? target, ScreenshotRequest request,
        CancellationToken cancellationToken);
}

internal interface IMauiInputBackend
{
    bool SupportsRaw { get; }
    string Mechanism { get; }
    Task<InputResult> SendAsync(
        MauiPlatformViewLease? target, InputRequest request,
        CancellationToken cancellationToken);
}

internal interface IMauiActionBackend
{
    IReadOnlyList<string> GetPatterns(MauiPlatformViewLease target);
    Task<ActionResult> InvokeAsync(
        MauiPlatformViewLease target, ActionRequest request,
        CancellationToken cancellationToken);
}
```

`MauiPlatformViewLease` is a short-lived neutral wrapper whose platform-specific payload is
internal to the target assembly. It verifies handler identity/attachment on creation and again
immediately before mutation, then releases strong references at the operation boundary.

- [x] **Step 1: Add failing composition and target-shape tests**

  Assert the three TFMs, Android API floor, no platform assembly references from neutral output,
  one public `UseXamlMcp`, fake-adapter composition, capability/route parity, unsupported-platform
  fallback, idempotent lifecycle, and pre-entry/post-entry dispatcher outcomes.

- [x] **Step 2: Verify RED and confirm the Android workload**

  ```powershell
  dotnet workload list
  dotnet test tests/XamlMcp.Maui.Tests --filter "FullyQualifiedName~Composition|FullyQualifiedName~Endpoint|FullyQualifiedName~Attach"
  dotnet build src/XamlMcp.Maui/XamlMcp.Maui.csproj -c Release
  ```

  Expected: the tests fail before contracts exist. If the Android workload is absent, install the
  workload version selected by the repository SDK before continuing and record it in setup docs.

- [x] **Step 3: Add target-specific compile item boundaries**

  Target the three frameworks, set Android `SupportedOSPlatformVersion=26.0`, and include
  `Platforms/Windows/**` only for Windows, `Platforms/Android/**` only for Android, and
  `Platforms/Unsupported/**` only for neutral. Keep `Microsoft.Maui.Controls` pinned to 10.0.80.

- [x] **Step 4: Compose endpoint services from one immutable descriptor table**

  Replace constructor-owned service creation with `MauiInspectorComposition`. Each route entry
  owns method, capability key, enabled state, and handler. Derive `CapabilitiesDto.Tools` from that
  table and assert no enabled route lacks a composed service.

- [x] **Step 5: Replace Windows-only startup conditionals with target composition**

  Keep `UseXamlMcp` public and unconditional. Each target registers its lifecycle adapter; neutral
  composition remains inert and advertises no platform capability. Keep start/refresh/stop
  idempotent across repeated window/activity callbacks.

- [x] **Step 6: Run focused and desktop regression gates**

  ```powershell
  dotnet test tests/XamlMcp.Maui.Tests
  dotnet test
  dotnet test -p:AvaloniaTestVersion=12.1.0
  dotnet build XamlMcp.slnx -c Release
  ```

  Verification: the deterministic MAUI suite passed 81 tests with its two documented live lanes
  skipped, and the MAUI package built all three targets in Release with zero warnings or errors.
  A clean archive of `cca40d4` passed the full default and Avalonia 12.1 Debug matrices: 428 shared,
  47 Driver, 87 WPF, 55 WinUI, and 81 MAUI tests passed on each line, with only documented opt-in
  lanes skipped. The clean full Release solution build also completed with zero warnings or errors.
  The shared working tree's concurrent WinUI work separately failed its live select action; that
  unrelated failure is excluded from the clean commit evidence above.

- [x] **Step 7: Commit**

  ```powershell
  git commit -m "refactor(maui): compose a multiplatform inspector core"
  ```

---

## Task 5: Complete shared logical styles and search semantics

**Files:**

- Create: `src/XamlMcp.Maui/Styles/MauiStyleService.cs`
- Create: `src/XamlMcp.Maui/Styles/MauiVisualStateReader.cs`
- Modify: `src/XamlMcp.Maui/Nodes/MauiTreeService.cs`
- Modify: `src/XamlMcp.Maui/Values/MauiPropertyService.cs`
- Modify: `src/XamlMcp.Maui/MauiInspectorEndpoint.cs`
- Test: `tests/XamlMcp.Maui.Tests/Styles/MauiStyleServiceTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Styles/MauiVisualStateReaderTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Nodes/MauiTreeServiceTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Values/MauiPropertyServiceTests.cs`

**Produces:** Exact, case-sensitive `StyleClass` search; degraded style/BasedOn/setter frames;
visual-state frames named `<group>/<state>`; platform patterns appended only for a currently
resolved handler; `props.complete=false` on both platforms.

- [x] **Step 1: Add failing style and predicate tests**

  Cover exact/missing/multiple style classes, pseudo-class rejection, explicit and inherited
  styles, `BasedOn` cycle protection, public setters, current/inactive visual states, CSS class
  degraded frame, detached handler, and stable degraded explanation.

- [x] **Step 2: Verify RED**

  ```powershell
  dotnet test tests/XamlMcp.Maui.Tests --filter "FullyQualifiedName~Style|FullyQualifiedName~MauiTreeServiceTests|FullyQualifiedName~MauiPropertyServiceTests"
  ```

- [x] **Step 3: Implement shared style reconstruction and style-class search**

  Use public `Style`, `Setters`, `BasedOn`, `StyleClass`, and attached visual-state groups. Do not
  reflect private CSS or property stores. Bound recursion, frame count, setter count, and encoded
  text with existing response limits.

- [x] **Step 4: Enable `styles` and `search.styleClass` only**

  Keep `search.pseudoClass` and `pseudo-class` false. Add the action backend's patterns to props
  only while the resolver validates the current handler/platform view.

- [x] **Step 5: Verify and commit**

  ```powershell
  dotnet test tests/XamlMcp.Maui.Tests
  dotnet test
  dotnet test -p:AvaloniaTestVersion=12.1.0
  git commit -m "feat(maui): inspect shared styles and style classes"
  ```

  Verification: the focused style, tree, property, and endpoint gate passed 38 tests. The complete
  deterministic MAUI suite passed 89 tests with two documented live lanes skipped, and the package
  built neutral, Windows, and Android Release targets with zero warnings or errors. A clean archive
  of `d629197` passed the full default and Avalonia 12.1 Debug matrices: 428 shared, 47 Driver,
  87 WPF, 55 WinUI, and 89 MAUI tests passed on each line, with only documented opt-in lanes skipped.

---

## Task 6: Generate and consume a deterministic MAUI asset manifest

**Files:**

- Create: `src/XamlMcp.Maui/buildTransitive/XamlMcp.Maui.targets`
- Create: `src/XamlMcp.Maui/Assets/MauiAssetManifest.cs`
- Create: `src/XamlMcp.Maui/Assets/MauiAssetService.cs`
- Create: `src/XamlMcp.Maui/Assets/MauiMimeTypes.cs`
- Modify: `src/XamlMcp.Maui/XamlMcp.Maui.csproj`
- Modify: `samples/MauiSampleApp/MauiSampleApp.csproj`
- Create: `samples/MauiSampleApp/Resources/Raw/xamlmcp-fixture.txt`
- Test: `tests/XamlMcp.Maui.Tests/Assets/MauiAssetManifestTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Assets/MauiAssetServiceTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Packaging/MauiBuildTransitiveTargetsTests.cs`

**Manifest contract:** Reserved logical name `xamlmcp/maui-assets.json`; schema contains a version
and a sorted array of normalized logical names. Public identifiers are
`maui-asset:///<escaped-logical-name>` and are accepted only after issuance by the latest
enumeration.

- [x] **Step 1: Add failing manifest/service/build tests**

  Cover slash normalization, stable ordinal sorting, duplicate logical names, invalid names,
  self-exclusion, count cap, stale/unissued IDs, traversal, missing file, MIME, exact bytes,
  cancellation, and response cap. Build a temporary consuming project twice and assert the
  manifest timestamp remains unchanged; inspect it to prove it never lists itself.

- [x] **Step 2: Add the API-26 consuming-project failure test**

  Build a temporary `net10.0-android` consumer with `SupportedOSPlatformVersion=25.0` and assert a
  stable error naming `SupportedOSPlatformVersion` and `26.0`. Build the same project at 26.0 and
  assert success.

- [x] **Step 3: Verify RED**

  ```powershell
  dotnet test tests/XamlMcp.Maui.Tests --filter "FullyQualifiedName~Asset|FullyQualifiedName~BuildTransitive"
  ```

- [x] **Step 4: Implement incremental manifest generation**

  Snapshot `@(MauiAsset)` before adding the reserved manifest asset. Exclude the reserved logical
  name explicitly. Declare MSBuild inputs/outputs, generate normalized bytes in an intermediate
  file, and replace the output only when bytes differ. Pack the targets under
  `buildTransitive/XamlMcp.Maui.targets`.

- [x] **Step 5: Implement bounded runtime enumeration/open**

  Read the reserved manifest through `IMauiPackagedFileBackend`, issue sorted opaque identifiers,
  and open only the latest issued map. Enforce exact length and both caller/global caps before
  returning bytes.

- [x] **Step 6: Verify pack contents and commit**

  ```powershell
  dotnet test tests/XamlMcp.Maui.Tests --filter "FullyQualifiedName~Asset|FullyQualifiedName~BuildTransitive"
  dotnet pack src/XamlMcp.Maui/XamlMcp.Maui.csproj -c Release -o artifacts/m19-plan-pack
  tar -tf (Get-ChildItem artifacts/m19-plan-pack/XamlMcp.Maui*.nupkg | Select-Object -First 1)
  git commit -m "feat(maui): package deterministic app assets"
  ```

  Expected: the package contains neutral, Windows, Android, and build-transitive assets.

  Verification: 16 focused manifest, runtime service, API-floor, and build-transitive tests passed;
  the full deterministic MAUI suite passed 106 tests with two documented live lanes skipped. A
  clean archive of `3d83faa` passed the full default and Avalonia 12.1 Debug matrices: 428 shared,
  47 Driver, 87 WPF, 55 WinUI, and 106 MAUI tests passed on each line, with only documented opt-in
  lanes skipped. A clean Release pack built all three library targets and contained
  `buildTransitive/XamlMcp.Maui.targets` plus neutral, Windows, and Android artifacts.

---

## Task 7: Add shared bounded observation

**Files:**

- Create: `src/XamlMcp.Maui/Observation/MauiTreeFingerprint.cs`
- Create: `src/XamlMcp.Maui/Observation/MauiChangeDiff.cs`
- Create: `src/XamlMcp.Maui/Observation/MauiObservationService.cs`
- Create: `src/XamlMcp.Maui/Observation/MauiLogicalJournal.cs`
- Modify: `src/XamlMcp.Maui/MauiInspectorEndpoint.cs`
- Test: `tests/XamlMcp.Maui.Tests/Observation/MauiTreeFingerprintTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Observation/MauiChangeDiffTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Observation/MauiObservationServiceTests.cs`

**Produces:** The protocol-v1 before/mutate/settle/after flow with 0–5000 ms settling, logical
paths instead of snapshot IDs, capped total-preserving diffs, transient journal entries, optional
pixel hash, and optional fresh target/window snapshots.

- [x] **Step 1: Add failing fingerprint, diff, and orchestration tests**

  Cover add/remove/move, property/text/visibility/enabled/bounds changes, cycles, category caps,
  zero/default/max settle, cancellation before mutation, cancellation/timeout after mutation,
  transient add/remove inside settle, animation still running, optional pixel-hash failure, and
  fresh snapshot invalidation.

- [x] **Step 2: Verify RED**

  ```powershell
  dotnet test tests/XamlMcp.Maui.Tests --filter FullyQualifiedName~Observation
  ```

- [x] **Step 3: Implement shared observation and endpoint integration**

  Subscribe only through owned lifecycle/journal services, dispose every subscription, and let
  screenshot hash failures omit that root with diagnostic tracing. Remove the old requirement that
  callers pass `observe:false` to `set-prop` and `action`.

- [x] **Step 4: Enable observation and verify mutation routes**

  ```powershell
  dotnet test tests/XamlMcp.Maui.Tests --filter "FullyQualifiedName~Observation|FullyQualifiedName~Endpoint"
  dotnet test tests/XamlMcp.Maui.Tests
  dotnet test
  dotnet test -p:AvaloniaTestVersion=12.1.0
  ```

- [x] **Step 5: Commit**

  ```powershell
  git commit -m "feat(maui): observe bounded logical mutations"
  ```

  Verification: 25 focused observation and endpoint tests passed; the full deterministic MAUI
  suite passed 118 tests with two documented live lanes skipped, and all three MAUI Release targets
  built with zero warnings or errors. At `ac27669`, both full Debug matrices passed: 428 shared,
  47 Driver, 130 WPF, 70 WinUI, and 118 MAUI tests on the default and Avalonia 12.1 lines, with only
  documented opt-in lanes skipped.

---

## Task 8: Complete the Windows platform backend

**Files:**

- Create: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiComposition.cs`
- Create: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiLifecycle.cs`
- Create: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiViewResolver.cs`
- Create: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiScreenshotBackend.cs`
- Create: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiInputBackend.cs`
- Create: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiActionBackend.cs`
- Create: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiPackagedFileBackend.cs`
- Create: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiPlatformJournal.cs`
- Modify: `src/XamlMcp.Maui/MauiAgentBuilderExtensions.cs`
- Modify: `src/XamlMcp.Maui/MauiAgentRuntime.cs`
- Modify: `samples/MauiSampleApp/MainPage.xaml`
- Modify: `samples/MauiSampleApp/MainPage.xaml.cs`
- Test: `tests/XamlMcp.Maui.Tests/Windows/WindowsMauiViewResolverTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Windows/WindowsMauiScreenshotBackendTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Windows/WindowsMauiInputBackendTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Windows/WindowsMauiActionBackendTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Windows/WindowsMauiPlatformJournalTests.cs`

**Produces:** Desktop named-pipe hosting; WinUI `RenderTargetBitmap` PNG capture; Win32
`SendInput` click/move/wheel/key/type; WinUI automation-provider/control actions; packaged-file
opening; and transient Windows journal evidence.

- [x] **Step 1: Add failing resolver and lifecycle tests**

  Prove virtual-view identity, expected WinUI type, attached XamlRoot/HWND, owning dispatcher,
  handler replacement, detach, repeated window callbacks, title refresh, and process cleanup.

- [x] **Step 2: Add failing screenshot tests**

  Cover root/child, rasterization scale, alpha/background, dimensions, encoded cap, collapsed/
  zero-size/detached targets, cancellation, and unsupported GPU/airspace behavior.

- [x] **Step 3: Add failing raw-input tests**

  Separate pure coordinate/key/record tests from live `SendInput` proofs. Cover foreground
  ownership, center and explicit coordinates, complete button sequences, move, vertical/horizontal
  wheel, modifiers, key down/up, Unicode text, unsupported keys/buttons, invalid bounds, routed
  mechanism rejection, and post-send indeterminate outcomes.

- [x] **Step 4: Add failing platform-action tests**

  Cover advertised patterns and postconditions for invoke, toggle, value, range, expand/collapse,
  select/add/remove, scroll, disabled/read-only/out-of-range controls, provider absence, control API
  fallback, and mechanism attribution. Keep shared command actions in `MauiCommandService`.

- [x] **Step 5: Implement Windows services using public WinUI/Win32 APIs**

  Reuse verified algorithms from `XamlMcp.WinUI` without sharing framework object types or making
  the WinUI package a dependency. Bind operations to the logical element's current handler and
  owning MAUI window.

- [x] **Step 6: Run Windows unit and live backend tests**

  ```powershell
  dotnet test tests/XamlMcp.Maui.Tests --filter "FullyQualifiedName~Windows|FullyQualifiedName~MauiDispatcher|FullyQualifiedName~MauiAgent"
  dotnet test tests/XamlMcp.Maui.Tests --filter FullyQualifiedName~Live
  ```

  Expected: all Windows capabilities in the design table are accurate and observable.

- [x] **Step 7: Run desktop regressions and commit**

  ```powershell
  dotnet test
  dotnet test -p:AvaloniaTestVersion=12.1.0
  dotnet test tests/XamlMcp.Wpf.Tests
  dotnet test tests/XamlMcp.WinUI.Tests
  dotnet build XamlMcp.slnx -c Release
  git commit -m "feat(maui): complete the Windows platform backend"
  ```

  Verification: 15 target-specific Windows tests passed against a real unpackaged WinUI
  dispatcher and HWND. They cover handler identity and replacement, window lifecycle journaling,
  bounded node/root PNG capture, raw-input planning, and invoke/toggle/value/range/expand/
  collapse/selection/scroll actions. The opt-in live agent sent a real `SendInput` click,
  Ctrl+A, and Unicode sequence, captured a node PNG, and invoked the WinUI button provider in the
  MAUI sample. The live MCP screenshot workflow passed. Both repository test legs then passed 428
  shared, 47 Driver, 130 WPF, 70 WinUI, 119 neutral MAUI, and 15 Windows MAUI tests; only documented
  opt-in cells skipped. The full Release solution build and all three MAUI target builds completed
  with zero warnings and errors.

---

## Task 9: Prove the complete Windows agent, MCP, Driver, and package workflow

**Files:**

- Modify: `tests/XamlMcp.Maui.Tests/Live/MauiProcessFixture.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Live/LiveMauiAgentTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Live/LiveMauiMcpTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/LiveMauiWindowsCapabilityTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/LiveMauiWindowsDriverTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/LiveMauiWindowsPackageConsumerTests.cs`
- Create: `tests/MauiWindowsAttachProbe/MauiWindowsAttachProbe.csproj`
- Create: `tests/MauiWindowsAttachProbe/MauiProgram.cs`
- Create platform/application files required by the fresh Windows probe.
- Modify: `src/XamlMcp.Maui/XamlMcp.Maui.csproj`
- Modify: `src/XamlMcp.Maui/buildTransitive/XamlMcp.Maui.targets`

The package-only probe deliberately stays outside `XamlMcp.slnx`: an ordinary solution restore
must not depend on an unpublished candidate package. Its proof script supplies the unique local
version and isolated feed explicitly, matching the established WinUI consumer-probe pattern.

**Produces:** Live evidence for every Windows capability and typed rejection, plus package-only
consumption outside the repository output tree.

- [x] **Step 1: Expand the public sample into a deterministic capability fixture**

  Give stable names and observable state to controls covering tree/search/ancestors, props/set,
  explicit/BasedOn styles, style classes, visual states, resources, commands, screenshot, raw
  input, every action pattern, assets, observation, and one app-owned native dialog.

- [x] **Step 2: Drive every enabled and disabled route through the live agent**

  Include wrong/right token, reconnect, root/child rendering, effect evidence for input/actions,
  asset exact bytes, observation structural/property/render entries, and typed pseudo-class,
  routed-input, and native-scope errors.

- [x] **Step 3: Drive the real MCP and Driver workflows**

  Start `XamlMcp.Server` over stdio, call `list-apps`, attach by both PID and instance ID, and run
  inspect/mutate/render/interact/observe/assets. With Driver enabled, open/act on the native dialog
  and enumerate/activate the sample window.

- [x] **Step 4: Pack and consume from a fresh Windows template**

  Pack a unique local version, restore a new MAUI Windows app with every `XamlMcp.*` dependency
  mapped only to that local feed, add `UseXamlMcp()` inside DEBUG, publish to a fresh directory,
  launch only the publish output, and complete attach/tree/set/screenshot/input/action/observe/
  assets. Framework packages remain mapped to NuGet.org and restore into an isolated package cache.

- [x] **Step 5: Verify and commit**

  ```powershell
  dotnet test tests/XamlMcp.Maui.Tests --filter FullyQualifiedName~LiveMauiWindows
  dotnet test tests/XamlMcp.Maui.Tests --filter FullyQualifiedName~LiveMauiMcp
  git commit -m "test(maui): prove the complete Windows workflow"
  ```

  Verification: the deterministic fixture now covers explicit/BasedOn styles, style classes,
  visual states, toggle/range/expand/collapse/scroll actions, structural observation, exact assets,
  raw input, and an app-owned Win32 file dialog. Five opt-in live lanes passed against rebuilt
  binaries: direct agent, full capability/typed-rejection contract, real MCP, Driver window/dialog,
  and reconnect/authentication. The clean consumer proof packed unique version
  `0.19.0-consumer.20260719152004`, inspected neutral/Windows/Android package assets, restored with
  no project references into an isolated cache, published only that consumer, and passed live
  attach/tree/set/screenshot/raw-input/platform-action/observed-command/assets. That proof exposed
  and fixed both an early-expanded manifest path and WinUI PRI leakage of `Assets/**/*.cs`.
  Deterministic follow-up passed 120 neutral MAUI tests (six explicit live skips), 15 Windows MAUI
  tests, and Release builds for the sample and all three package targets with zero warnings/errors.

---

## Task 10: Implement Android loopback hosting and private descriptors

**Files:**

- Create: `src/XamlMcp.Agent.Hosting/StreamAgentServer.cs`
- Create: `src/XamlMcp.Agent.Hosting/AuthenticatedAgentConnection.cs`
- Modify: `src/XamlMcp.Agent.Hosting/DesktopAgentServer.cs`
- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiAgentServer.cs`
- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidAgentDescriptor.cs`
- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidDescriptorStore.cs`
- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiLifecycle.cs`
- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiDispatcher.cs`
- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiComposition.cs`
- Modify: `src/XamlMcp.Maui/MauiAgentBuilderExtensions.cs`
- Test: `tests/XamlMcp.Tests/Hosting/StreamAgentServerTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Android/AndroidDescriptorContractTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Android/AndroidMauiLifecyclePolicyTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Android/AndroidMauiDispatcherPolicyTests.cs`

**Interfaces:** `StreamAgentServer` accepts already-connected duplex streams and owns shared
authentication/ordered JSON-RPC behavior. `DesktopAgentServer` keeps named-pipe accept/discovery;
`AndroidMauiAgentServer` keeps loopback listener/descriptor lifecycle.

```csharp
public sealed record StreamAgentServerOptions
{
    public required string Token { get; init; }
    public Func<JsonRpcRequest, CancellationToken, Task<object?>>? Handler { get; init; }
}

public static class StreamAgentServer
{
    public static Task RunConnectionAsync(
        Stream stream,
        IAgentEndpoint endpoint,
        StreamAgentServerOptions options,
        CancellationToken cancellationToken);
}
```

- [x] **Step 1: Pin shared authentication behavior before extraction**

  Add stream-host tests for first-call auth, wrong token disconnect, capabilities, one-at-a-time
  calls, malformed frames, cancellation, and shutdown. Run existing desktop hosting tests alongside
  them.

- [x] **Step 2: Extract authenticated connection handling and keep desktop green**

  Let `DesktopAgentServer` own only discovery/title/named-pipe acceptance and delegate an accepted
  stream to the shared runner. Preserve discovery JSON and same-user pipe flags exactly.

- [x] **Step 3: Add failing Android descriptor and lifecycle policy tests**

  Assert a 256-bit base64url token, loopback-only ephemeral port, private-files descriptor,
  device PID/start marker/framework/schema fields, atomic replace, restart rotation, descriptor
  removal, create/resume/pause/destroy idempotence, and main-looper pre/post-entry errors.

- [x] **Step 4: Implement Android hosting and lifecycle**

  Register MAUI Android lifecycle callbacks, start only after an inspectable activity/root exists,
  listen on `IPAddress.Loopback` port 0, atomically write the private descriptor, serialize one
  authenticated client at a time, and clean up on destroy/process exit.

- [x] **Step 5: Verify shared and Android policy tests**

  ```powershell
  dotnet test tests/XamlMcp.Tests --filter "FullyQualifiedName~Hosting|FullyQualifiedName~AgentClient"
  dotnet test tests/XamlMcp.Maui.Tests --filter "FullyQualifiedName~AndroidDescriptor|FullyQualifiedName~AndroidMauiLifecycle|FullyQualifiedName~AndroidMauiDispatcher"
  dotnet test
  dotnet test -p:AvaloniaTestVersion=12.1.0
  ```

- [x] **Step 6: Commit**

  ```powershell
  git commit -m "feat(maui): host Android agents on authenticated loopback"
  ```

  Verification: 17 authenticated-stream/desktop-host tests passed over real duplex TCP and named
  pipes, covering first-call authentication, wrong-token close, ordered dispatch, malformed and
  oversized frames, cancellation, reconnect, and unchanged discovery behavior. Nineteen focused
  MAUI tests passed for 256-bit base64url token rotation, `/proc` start-marker parsing, atomic
  app-private descriptor replacement/removal, idempotent activity state, restartable lifetime,
  loopback-only source invariants, and shared pre/post-entry dispatcher classification. Both
  Android and Windows Release package TFMs built with zero warnings/errors. The default and
  Avalonia 12.1 repository legs each passed 435 shared, 47 Driver, 130 WPF, 70 WinUI, 133 neutral
  MAUI, and 15 Windows MAUI tests with only documented opt-in lanes skipped. A rebuilt real Windows
  MAUI sample then passed its live agent startup/interaction smoke test after the target-agent split.

---

## Task 11: Discover and attach Android instances through ADB

**Files:**

- Create: `src/XamlMcp.Server/Android/IAdbClient.cs`
- Create: `src/XamlMcp.Server/Android/AdbClient.cs`
- Create: `src/XamlMcp.Server/Android/AndroidAgentDescriptor.cs`
- Create: `src/XamlMcp.Server/Android/AndroidAdbCatalogSource.cs`
- Create: `src/XamlMcp.Server/Android/AndroidForwardConnector.cs`
- Create: `src/XamlMcp.Server/Android/AndroidServerOptions.cs`
- Modify: `src/XamlMcp.Server/Program.cs`
- Modify: `src/XamlMcp.Server/Tools/AppTools.cs`
- Modify: `src/XamlMcp.Server/XamlMcp.Server.csproj`
- Test: `tests/XamlMcp.Tests/Mcp/Android/AdbClientTests.cs`
- Test: `tests/XamlMcp.Tests/Mcp/Android/AndroidAdbCatalogSourceTests.cs`
- Test: `tests/XamlMcp.Tests/Mcp/Android/AndroidForwardConnectorTests.cs`
- Test: `tests/XamlMcp.Tests/Mcp/Android/AndroidServerOptionsTests.cs`

**CLI contract:** Repeatable `--android-package <application-id>` and optional
`--android-device <serial>`. Android `InstanceId` hashes transport kind, device serial, package,
device PID, and process-start marker; it contains no token, port, or private path.

- [x] **Step 1: Add failing command/descriptor sanitization tests**

  Use a fake process runner. Prove exact argument-array invocation for device enumeration,
  `exec-out run-as`, PID validation, `forward tcp:0`, and `forward --remove`. Cover missing ADB,
  unauthorized/offline/multiple devices, device filter, multiple packages, non-debuggable
  `run-as`, malformed/stale/schema-mismatched descriptor, bounded output, timeout, and cancellation.
  Assert errors/logs/list results never contain tokens, private paths, host/device ports, or raw
  stderr.

- [x] **Step 2: Add failing forward-lifecycle tests**

  Prove forward creation happens only on connect, allocated host port parsing is strict, token
  rejection disposes the stream and removes the forward, and detach, descriptor replacement,
  device loss, failed connect, and server shutdown each remove the exact forward once.

- [x] **Step 3: Verify RED**

  ```powershell
  dotnet test tests/XamlMcp.Tests --filter FullyQualifiedName~Android
  ```

- [x] **Step 4: Implement process-safe ADB calls and catalog merging**

  Invoke `adb` with `ProcessStartInfo.ArgumentList`; never construct a shell command. Bound stdout,
  stderr, and runtime. Read only the known private descriptor with `run-as`, validate it before
  exposing a sanitized item, and create/remove forwarding inside the connector lifetime.

- [x] **Step 5: Preserve desktop behavior and Driver gating**

  Register Android sources only when packages are configured. `list-apps` without Android options
  remains identical apart from additive instance/platform fields. Android attach leaves Driver
  unavailable and never passes a device PID to `IDriverHost`.

- [x] **Step 6: Verify regressions and commit**

  ```powershell
  dotnet test tests/XamlMcp.Tests
  dotnet test
  dotnet test -p:AvaloniaTestVersion=12.1.0
  dotnet test tests/XamlMcp.Wpf.Tests
  dotnet test tests/XamlMcp.WinUI.Tests
  dotnet build XamlMcp.slnx -c Release
  git commit -m "feat(server): discover Android agents through ADB"
  ```

  Evidence (2026-07-19): 41 focused Android server tests passed for strict CLI parsing, exact
  argument-array ADB invocation, authorized/offline/unauthorized device states, bounded output,
  timeout/cancellation, private-descriptor validation, stale-PID rejection, opaque sanitized
  identity, lazy forwarding, bad-token cleanup, descriptor replacement, device loss, and shutdown.
  The default server suite then passed 477 tests with two documented live-Driver skips. Complete
  solution legs at Avalonia 11.3.18 and 12.1.0 each passed 475 pre-final-server shared tests, 47
  Driver, 130 WPF, 70 WinUI, 134 neutral MAUI, and 15 Windows MAUI tests, with only documented
  opt-in live lanes skipped. The final Release server build and the preceding complete Release
  solution build both completed with zero warnings and errors. No Android live gate ran because
  this machine has ADB and the workload but no emulator, system image, AVD, or connected device.

---

## Task 12: Complete Android view, screenshot, input, action, asset, and journal backends

**Files:**

- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiViewResolver.cs`
- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiScreenshotBackend.cs`
- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiInputBackend.cs`
- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiKeyMap.cs`
- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiActionBackend.cs`
- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiPackagedFileBackend.cs`
- Create: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiPlatformJournal.cs`
- Test: `tests/XamlMcp.Maui.Tests/Android/AndroidMauiViewResolverPolicyTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Android/AndroidScreenshotPolicyTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Android/AndroidInputPolicyTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Android/AndroidActionPolicyTests.cs`
- Test: `tests/XamlMcp.Maui.Tests/Android/AndroidPlatformJournalPolicyTests.cs`

**Produces:** PixelCopy root/node capture with ordinary-view Canvas fallback; decor-routed
MotionEvent/KeyEvent/input-connection input; verifiable view accessibility actions with
postconditions;
FileSystem-based package access; and activity/window/platform-view journal entries.

- [x] **Step 1: Add failing pure platform-policy tests**

  Hide Android SDK calls behind narrow facades only where a live object is unnecessary. Cover
  handler/view/activity attachment, screen-to-window rectangle conversion, pixel/dimension caps,
  PixelCopy status mapping, Canvas fallback eligibility, MotionEvent ordering/recycling, wheel
  axes, key mapping, focus/input connection, raw rejection, accessibility action mapping/bundles,
  read-only/range/selection gaps, postconditions, and journal caps.

- [x] **Step 2: Implement and compose Android platform services**

  Use `PixelCopy.Request(Window, Rect, ...)` on API 26+, `View.DispatchTouchEvent`/
  `DispatchGenericMotionEvent`, activity/decor key dispatch, focused input connection text commit,
  `View.CreateAccessibilityNodeInfo()` for advertised actions, and
  `View.PerformAccessibilityAction()` for execution. Recycle/dispose every native object promptly.

- [x] **Step 3: Enforce honest Android capabilities**

  Advertise `screenshot`, `input`, `action`, `assets`, `open-asset`, and `observe`; keep
  `input-raw`, `pseudo-class`, `search.pseudoClass`, and native scope false. Ensure platform action
  patterns in props match the subset of live-view actions that can prove a node-local
  postcondition. Do not advertise generic click as `invoke`, or directional Android scrolling as
  the protocol's absolute-percentage `scroll`; reject explicit requests with typed errors.

- [x] **Step 4: Verify compile-time and pure policy gates**

  ```powershell
  dotnet build src/XamlMcp.Maui/XamlMcp.Maui.csproj -f net10.0-android -c Release
  dotnet test tests/XamlMcp.Maui.Tests --filter FullyQualifiedName~Android
  dotnet test tests/XamlMcp.Maui.Tests
  ```

- [x] **Step 5: Commit**

  ```powershell
  git commit -m "feat(maui): complete the Android platform backend"
  ```

  Evidence (2026-07-19): 43 Android-focused policy and source-contract tests passed for handler,
  activity, and decor identity; screen-to-window clipping; PixelCopy status and screenshot caps;
  ordinary-view Canvas fallback; routed motion/key/text planning; wheel axes, focus, key maps, raw
  rejection, accessibility action mapping and writable-state gaps; public API usage; and bounded
  platform journaling. The complete MAUI suite passed 161 neutral tests and 15 Windows tests, with
  only six documented opt-in Windows live lanes skipped. Full repository legs at Avalonia 11.3.18
  and 12.1.0 each passed 477 server/shared, 47 Driver, 130 WPF, 79 WinUI, 161 neutral MAUI, and 15
  Windows MAUI tests with only documented live skips. The complete Release solution, including the
  Android TFM, built with zero warnings and errors. No device claims are made here; PixelCopy,
  routed input, accessibility actions, and package access still require Task 13's emulator
  evidence. The retained physical-device lane is optional follow-up validation.

---

## Task 13: Add the Android test host and opt-in emulator workflow

**Files:**

- Create: `tests/MauiAndroidTestHost/MauiAndroidTestHost.csproj`
- Create: `tests/MauiAndroidTestHost/App.xaml`
- Create: `tests/MauiAndroidTestHost/App.xaml.cs`
- Create: `tests/MauiAndroidTestHost/MainPage.xaml`
- Create: `tests/MauiAndroidTestHost/MainPage.xaml.cs`
- Create: `tests/MauiAndroidTestHost/MauiProgram.cs`
- Create: `tests/MauiAndroidTestHost/Platforms/Android/AndroidManifest.xml`
- Create: `tests/MauiAndroidTestHost/Resources/Raw/xamlmcp-fixture.txt`
- Create: `tests/XamlMcp.Maui.Tests/Live/AndroidLiveFactAttribute.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/AndroidPhysicalFactAttribute.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/AndroidAdbFixture.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/LiveMauiAndroidTransportTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/LiveMauiAndroidCapabilityTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/LiveMauiAndroidMcpTests.cs`
- Modify: `XamlMcp.slnx`

**Produces:** A debuggable deterministic MAUI Android host and Windows-run ADB tests that are
explicitly skipped unless opted in.

- [x] **Step 1: Build the deterministic host surface**

  Mirror the Windows capability fixture with stable names/state for every shared feature and every
  Android input/action path. Add a scroll target, text input, toggle, range control, selection,
  expanding content, styled/visual-state content, resources, command, transient content, and exact
  raw asset.

- [x] **Step 2: Implement strict opt-in fixtures**

  `AndroidLiveFact` skips unless `XAMLMCP_ANDROID_LIVE=1`. It reports explicit skips for missing
  ADB, no authorized matching device, or missing configured package. `AndroidPhysicalFact` also
  requires `XAMLMCP_ANDROID_PHYSICAL=1` and rejects emulator properties. Capture device serial,
  API level, ABI, package version, and commands in sanitized evidence without credentials/ports.

- [x] **Step 3: Prove Android transport lifecycle on an emulator**

  Install/launch, read through `run-as`, list/attach by instance ID, reject wrong token, accept the
  right token, exercise pause/resume, force-stop/restart and new instance ID, disconnect the device,
  and assert every forward is removed.

- [x] **Step 4: Prove every Android capability through live agent calls**

  Cover tree/search/ancestors, props/set, styles/style-class/visual-state/resources/commands,
  PixelCopy root/node PNG, click/move/wheel/key/type with state evidence, every advertised
  accessibility action with postcondition, exact assets and failures, observation categories/
  snapshot/pixel hash, and typed raw/pseudo/native-scope failures.

- [x] **Step 5: Prove the real MCP workflow**

  Start the stdio server with `--android-package`, use `list-apps` and opaque attach, and complete
  inspect/mutate/render/interact/observe/assets. Assert sanitized MCP output and Driver unavailable.

- [x] **Step 6: Run the emulator lane and commit**

  ```powershell
  $env:XAMLMCP_ANDROID_LIVE='1'
  dotnet test tests/XamlMcp.Maui.Tests --filter FullyQualifiedName~LiveMauiAndroid
  Remove-Item Env:XAMLMCP_ANDROID_LIVE
  git commit -m "test(maui): prove the Android emulator workflow"
  ```

  Verification (2026-07-19): Android emulator 36.6.11 runs the API 35 Google APIs x86_64
  `XamlMcp_API_35` AVD headlessly on Windows. The combined opt-in lane passed all three tests in one
  host lifecycle. Transport coverage includes private-descriptor authentication, wrong-token
  rejection, background/resume without PID replacement, force-stop/restart with a fresh PID/start
  marker/token, ADB reconnect, reattach, and owned-forward cleanup. The live-agent test covers every
  advertised logical route; root/node PixelCopy PNG; routed click/move/wheel/key/type; invoke,
  command, toggle, value, range, picker, and scroll actions with postconditions; exact and failing
  assets; property/structural/transient/render observation with scoped snapshots and pixel hashes;
  and typed raw/pseudo/native rejections. The real stdio MCP client completed sanitized
  list/opaque-attach, inspect/mutate/render/interact/observe/assets with Driver tools absent.

  Emulator execution exposed and fixed five device-only contract gaps: pixel hashes now resolve the
  first renderable descendant of a logical MAUI window; a handled Android key-down tolerates the
  corresponding unhandled key-up return; value postconditions use authoritative logical
  `ITextInput.Text`; asynchronous accessibility scrolling gets a bounded postcondition wait; and
  Windows/Android platform journals accept a zero-entry totals-only slice. The default MAUI matrix
  then passed 175 neutral and 15 Windows tests with nine documented live skips, and the complete
  Release solution—including `net10.0-android` and the Android host—built with zero warnings/errors.

---

## Task 14: Retain optional physical Android validation and prove fresh package consumption

**Files:**

- Create: `tests/XamlMcp.Maui.Tests/Live/LiveMauiAndroidPhysicalTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/Live/LiveMauiAndroidPackageConsumerTests.cs`
- Create: `tests/MauiAndroidAttachProbe/MauiAndroidAttachProbe.csproj`
- Create application/Android platform files required by the fresh probe.
- Create: `docs/evidence/m19/android-emulator.md`
- Create: `docs/evidence/m19/android-physical.md`
- Create: `docs/evidence/m19/fresh-consumers.md`

**Produces:** An optional physical-device validation lane and package-only Windows/Android template
proofs.

- [x] **Step 1: Retain the optional physical-device lane (superseded as an M19 gate)**

  ```powershell
  $env:XAMLMCP_ANDROID_LIVE='1'
  $env:XAMLMCP_ANDROID_PHYSICAL='1'
  dotnet test tests/XamlMcp.Maui.Tests --filter FullyQualifiedName~LiveMauiAndroidPhysical
  Remove-Item Env:XAMLMCP_ANDROID_PHYSICAL
  Remove-Item Env:XAMLMCP_ANDROID_LIVE
  ```

  An optional API-26-or-later non-emulator run covers transport, screenshot, input, action, assets,
  observation, reconnect, and cleanup. Record sanitized command/output summaries and API level in
  `android-physical.md` when one runs. The suite remains default-skipped, rejects emulators, and is
  not required for M19 closeout under the approved release-gate amendment.

- [x] **Step 2: Pack one unique M19 candidate**

  ```powershell
  dotnet pack src/XamlMcp.Maui/XamlMcp.Maui.csproj -c Release -o artifacts/m19-package
  ```

  Inspect the archive for all three TFMs, build-transitive targets, README, and metadata. Record
  package hash and file inventory.

- [x] **Step 3: Consume from a fresh Windows MAUI template**

  Create outside the repository build tree, use only the local package feed, add the documented
  DEBUG `UseXamlMcp()` call, build/publish/launch, and complete the public workflow by PID and
  instance ID.

- [x] **Step 4: Consume from a fresh Android MAUI template**

  Create outside the repository build tree, set API floor 26, use only the local package feed,
  install/launch, list/attach via ADB, and complete the public workflow. Also prove a floor-25
  consumer fails at build with the documented message.

- [x] **Step 5: Commit evidence and probes**

  ```powershell
  git commit -m "test(maui): prove physical and package consumers"
  ```

  Historical package-consumer proof was committed as `15708c0` without claiming the unrun physical
  lane. That 2026-07-20 run packed one exact candidate,
  `XamlMcp.Maui.0.19.0-consumer.20260720092008.nupkg`, with SHA-256
  `43B7FE3409839D42FA36AC38A0ED18E4CDFEEF52E811921A2CA6A8BF4F4651DB`. The package-only Windows
  and Android probes both consumed that candidate with no project references. The proof inspected
  all three TFMs and build-transitive assets, passed the Windows attach/raw-input workflow,
  rejected Android API 25 with the documented message, built API 26 with zero warnings/errors,
  cleared prior Android app data, installed, and passed the Android live workflow.
  See `docs/evidence/m19/fresh-consumers.md`. The physical lane is implemented, default-skipped,
  and proven to reject `emulator-5554`; it remains unrun because no physical device is attached.
  See `docs/evidence/m19/android-physical.md`. The retained physical lane is optional and does not
  block M19 closeout. Subsequent packaged-runtime changes make these results proof of the probes,
  not current closeout evidence; Task 15 must run both consumers again.

---

## Task 15: Document, review, run clean gates, and close M19

**Files:**

- Modify: `README.md`
- Modify: `docs/framework-feature-matrix.md`
- Modify: `docs/roadmap.md`
- Modify: `docs/plans/M19-maui-multiplatform-backbone.md`
- Modify: `src/XamlMcp.Maui/XamlMcp.Maui.csproj`
- Modify package/server help text as required by verified behavior.
- Add or modify repository setup/CI documentation for the pinned Android workload and opt-in lanes.

- [x] **Step 1: Align public documentation with live evidence**

  Document one-package installation, DEBUG-only activation, Windows and Android setup, API 26
  floor, Android workload, ADB/package/device options, private-descriptor security, PID vs instance
  attach, capabilities/degradations, opt-in test variables, iOS/Mac limitation, and verified target
  matrix. Do not claim unrun Avalonia platforms or MAUI iOS/Mac Catalyst.

  Documentation verification (2026-07-20): `README.md`, the package description, and
  `docs/framework-feature-matrix.md` now describe the single Windows/Android package, Android API
  26 floor and workload/ADB prerequisites, opaque instance attach, private descriptor and owned
  forwarding, platform-specific capabilities and degradations, opt-in emulator/physical lanes,
  and the unimplemented Apple targets. Android is release-gated on emulator evidence; the
  physical-device lane remains optional and unrun.

- [ ] **Step 2: Run the deterministic clean regression matrix**

  From a clean source snapshot with the documented workload installed:

  ```powershell
  dotnet restore XamlMcp.slnx
  dotnet build XamlMcp.slnx -c Release --no-restore
  dotnet test -c Debug -m:1
  dotnet test -c Debug -m:1 -p:AvaloniaTestVersion=12.1.0
  dotnet pack src/XamlMcp.Maui/XamlMcp.Maui.csproj -c Release -o artifacts/m19-final
  ```

  Expected: default tests skip device lanes explicitly and remain green; both Avalonia legs,
  Protocol, Hosting, Server, Driver, WPF, WinUI, and MAUI deterministic suites pass.

  Historical verification (2026-07-20, `1889bd1`; stale for the current packaged binary): clean
  restore and Release build passed with
  zero warnings and errors. Both sequential Debug matrices passed with 975 tests passed, 19
  explicit opt-in/live skips, and zero failures. Project-level parallelism is disabled because
  independent Windows UI test hosts can contend for the interactive desktop. A build-backed
  Release pack produced
  `artifacts/m19-final/XamlMcp.Maui.0.1.0-dev.nupkg` with SHA-256
  `7F754F471FAD27C281C3E19DD67908D918BB5248658ADE8ADDA1C5990E13679C`. A diagnostic
  `--no-build` pack was rejected because it omitted the Windows PRI; the documented gate therefore
  requires a normal pack that regenerates all platform resources. These totals and the package
  hash must be replaced by a fresh Task 15 run after the final listener-cleanup correction.

- [ ] **Step 3: Re-run required live closeout lanes**

  Re-run complete Windows live/MCP/Driver/fresh-consumer tests and Android emulator live/MCP/
  fresh-consumer tests. Link their sanitized evidence from the plan. The physical-device lane stays
  optional and unrun unless a non-emulator device is available.

  Historical verification (2026-07-20, `1889bd1`; stale for the current packaged binary): the
  Windows host/MCP/Driver collection
  passed 5/5. The Android emulator host/MCP collection passed 3/3, with only the separately gated
  package-consumer and optional physical-device facts skipped. One exact candidate,
  `XamlMcp.Maui.0.19.0-consumer.20260720110859.nupkg`
  (`692D96A44A145709F8C0B487FDF876E3C7F8EA4DD10F54FD159381D7D60D3FAC`), passed both
  fresh-consumer probes; see `docs/evidence/m19/fresh-consumers.md`. The physical lane is optional
  and remains unrun; the required closeout run is the API-26-or-later emulator workflow. The
  Windows, emulator, and both consumer lanes must all be rerun before these results become current.

- [ ] **Step 4: Audit all design exit gates and capability rows**

  For each design section 17 gate and section 18 statement, add the exact passing test/command and
  evidence path to this plan. Check every task only after its evidence exists. Verify every enabled
  capability has unit, live-agent, and real-MCP proof on both advertised platforms and every
  disabled method/mode/predicate has a typed-error proof.

  Reopened exit-gate audit (2026-07-20). Earlier passing results remain historical, but every gate
  below is pending current-tree evidence or final closeout work:

  | Gate | Status | Evidence |
  |---|---|---|
  | 1 package shape/API | Pending fresh Task 15 run | Repack and inspect the final binary; rerun both package-only consumers |
  | 2 platform gates | Pending fresh Task 15 run | Rerun the API-26-or-later emulator; physical Android validation remains optional and unrun |
  | 3 enabled capabilities | Pending fresh Task 15 run | Rerun Windows live, Android emulator live/MCP, and both consumers |
  | 4 typed disabled paths | Pending fresh Task 15 run | Rerun deterministic policy and live capability suites |
  | 5 Android security/cleanup | Pending fresh Task 15 run | Focused cleanup tests pass, but final emulator transport and full teardown evidence remain pending |
  | 6 fresh consumers | Pending fresh Task 15 run | The historical candidate `0.19.0-consumer.20260720110859` predates the final runtime changes |
  | 7 regression/live matrix | Pending fresh Task 15 run | Replace the historical 975/19 totals and both historical live results |
  | 8 documentation | Pending evidence refresh | Governance now records the reopened state; evidence files remain historical until Task 15 updates them |
  | 9 governance | Pending final audit | M15 remains immutable and Apple work remains future; rerun the final audit before closeout |
  | 10 closeout tag | Pending integration and annotated tag | `m19` remains absent; create it only after gates 1–9 pass, final review is clean, and the closeout commit is integrated |

- [ ] **Step 5: Run milestone reviews**

  Review the cumulative diff from the immutable M15 anchor:

  ```powershell
  git diff --check
  git diff --stat m15..HEAD
  git status --short
  ```

  Run both repository review gates over `git diff m15..HEAD`. Fix actionable findings or record a
  technically grounded rejection in this plan, then rerun affected gates.

  Historical review reconciliation (2026-07-20): the supplied major/minor review was checked
  against the current implementation. Actionable findings were fixed for catalog source isolation,
  transient Android identity retention, observation timeout budgeting, exact Windows foreground/focus and
  input units/bounds, Android teardown/disposal/lifecycle containment, selection-provider rules,
  and manifest fallback/incremental behavior. Focused recovery audits then passed for catalog,
  Android, and shared Windows input slices. Later cumulative review found additional listener
  cleanup and governance issues. Those fixes require a fresh cumulative review after Task 15.

- [ ] **Step 6: Scan for leaks, drafting markers, and governance errors**

  ```powershell
  rg -n "TO[D]O|TB[D]|placeholde[r]|10\.0\.51|m15 tag moves|docs/superpowers/specs" README.md docs src tests samples
  rg -n "Token|PipeName|devicePort|hostPort|private" src/XamlMcp.Server src/XamlMcp.Maui
  git tag --points-at HEAD
  git status --short
  ```

  Inspect each credential-related hit; no secret may cross logs/MCP/errors. Expected before close:
  no unfinished drafting marker or stale-governance text, no `m19` tag yet, and only preserved
  user-owned local configuration such as `.mcp.json` and `.claude/settings.local.json` remains
  untracked.

  Historical scan result (2026-07-20): no conflict markers, stale M19 evidence hashes, moved-tag
  wording, or M19 drafting placeholders remain. Broad placeholder hits are existing MAUI template
  manifests and historical design text. Credential-name hits were inspected; no token, descriptor path, or
  forwarded port value was added to MCP output, errors, logs, or evidence. `m19` is absent and
  `m15^{}` remains `d8897a4e0fa0bdf7ce333bfa1c58bed76faa947a`. Rerun this scan after
  evidence refresh and final review.

- [ ] **Step 7: Create the closeout commit; leave final integration and tag pending**

  The earlier closeout commit is superseded by subsequent packaged-runtime corrections. After
  Tasks 15.2 through 15.6 pass again, create a new closeout commit that marks the roadmap
  `done (2026-07-20)`. The optional physical-device lane remains unrun and non-governing. The
  controller must then complete the final cumulative review, integrate the new closeout commit,
  and create the immutable annotated `m19` tag:

  ```powershell
  git commit -m "docs(m19): close the MAUI multiplatform backbone"
  git tag -a m19 -m "M19 MAUI multiplatform backbone"
  git show --stat --oneline m19
  git rev-parse m15^{}
  ```

  At this reopened-gates point `m19` is intentionally absent and the roadmap is not done. After the
  controller's final cumulative review and integration, `m19` must point to the new closeout commit
  and `m15^{}` must still point to its original closeout commit.
