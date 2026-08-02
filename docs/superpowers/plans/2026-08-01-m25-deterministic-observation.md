# M25 Deterministic Observation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add deterministic waiting and same-capture screenshot maps on Avalonia/WPF, plus ordered coordinate hit-testing on all four frameworks.

**Architecture:** Extend protocol v2 with bounded DTOs and two methods. Reuse M24 resolution through a non-throwing locator probe, keep polling delays outside framework dispatchers, and give Avalonia/WPF one coordinate helper each for hit-testing and screenshot maps.

**Tech Stack:** C# 13, .NET 10, xUnit, MCP SDK, Avalonia 11/12, WPF

## Global Constraints

- Add no protocol-v1 or flat-target compatibility path.
- Avalonia and WPF support every M25 feature; WinUI and MAUI support hit-testing and expose typed wait/node-map gaps.
- Wait timeouts are 1–30,000 ms; poll intervals are 10–1,000 ms and no greater than the timeout.
- Coordinate traversals inspect at most 10,000 unique nodes.
- One hit-test or mapped screenshot creates exactly one snapshot.
- Screenshot byte and pixel ceilings remain unchanged.

---

### Task 1: Protocol and MCP surface

**Files:**
- Create: `src/XamlMcp.Protocol/WaitDtos.cs`
- Create: `src/XamlMcp.Protocol/CoordinateDtos.cs`
- Modify: `src/XamlMcp.Protocol/ProtocolMethods.cs`
- Modify: `src/XamlMcp.Protocol/ScreenshotDtos.cs`
- Modify: `src/XamlMcp.Server/Tools/InspectionTools.cs`
- Modify: `tests/XamlMcp.Tests/Protocol/DtoSerializationTests.cs`
- Modify: `tests/XamlMcp.Tests/Mcp/ToolContractTests.cs`

**Interfaces:**
- Produces: `WaitForRequest`, `WaitForResult`, `WaitObservedStateDto`, `WaitTimeoutDetailsDto`.
- Produces: `HitTestRequest`, `HitTestResult`, `RectDto`, `VisualMapEntryDto`, `CaptureGapDto`.
- Produces: `ProtocolMethods.WaitFor` and `ProtocolMethods.HitTest`.

- [x] Add failing DTO serialization and MCP forwarding tests for `wait-for`, `hit-test`, and `screenshot(includeNodeMap)`.
- [x] Run the two focused test classes and confirm missing types/methods fail compilation.
- [x] Add the exact protocol records and wire methods from the design. Model condition and operator as camel-case JSON enums.
- [x] Add MCP methods:

```csharp
[McpServerTool(Name = "wait-for")]
public Task<string> WaitFor(TargetDto target, WaitCondition condition,
    WaitPropertyPredicateDto? property = null, int timeoutMs = 5000,
    int pollIntervalMs = 50, CancellationToken cancellationToken = default);

[McpServerTool(Name = "hit-test")]
public Task<string> HitTest(double x, double y, TargetDto? root = null,
    CancellationToken cancellationToken = default);
```

- [x] Extend screenshot metadata output with `snapshotId`, `nodeMap`, and `gaps` when returned.
- [x] Rerun protocol and MCP contract tests.

### Task 2: Non-throwing locator probes and deterministic wait coordinator

**Files:**
- Modify: `src/XamlMcp.Agent.Hosting/TargetResolver.cs`
- Create: `src/XamlMcp.Agent.Hosting/WaitForCoordinator.cs`
- Modify: `tests/XamlMcp.Tests/Nodes/TargetResolverTests.cs`
- Create: `tests/XamlMcp.Tests/Observation/WaitForCoordinatorTests.cs`

**Interfaces:**
- Produces: `TargetProbeResult<TNode> TargetResolver<TNode>.ProbeLocator(TargetDto target)`.
- Produces: `Task<WaitForResult> WaitForCoordinator.RunAsync(WaitForRequest, Func<CancellationToken, Task<WaitObservedStateDto>>, CancellationToken)`.

- [x] Add failing resolver tests for zero, unique, indexed, scoped, and ambiguous non-throwing probes. Probes must retain M24 bounds and use the shared 10,000-node budget.
- [x] Add fake-clock coordinator tests for immediate success, delayed success, deterministic timeout details, and cancellation.
- [x] Run the focused tests and record the expected failures.
- [x] Refactor locator matching so `Resolve` and `ProbeLocator` share traversal and candidate construction. `ProbeLocator` returns zero matches instead of `invalid-query`; malformed targets still fail.
- [x] Implement the coordinator so every probe is awaited separately and every delay occurs between probes:

```csharp
while (true)
{
    var observed = await probe(cancellationToken).ConfigureAwait(false);
    if (WaitConditions.IsSatisfied(request, observed)) return WaitForResult.Success(observed);
    if (clock.Elapsed >= timeout) throw WaitTimeout(request, polls, observed);
    await clock.Delay(nextDelay, cancellationToken).ConfigureAwait(false);
}
```

- [x] Rerun both focused test classes.

### Task 3: Avalonia and WPF waiting

**Files:**
- Create: `src/XamlMcp.Avalonia/Observation/WaitForService.cs`
- Create: `src/XamlMcp.Wpf/Observation/WpfWaitForService.cs`
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs`
- Modify: `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`
- Modify: `tests/XamlMcp.Tests/InspectorServiceTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Endpoint/WpfInspectorEndpointTests.cs`

**Interfaces:**
- Consumes: `TargetResolver<TNode>.ProbeLocator` and `WaitForCoordinator`.
- Produces: framework probes for existence, visibility, enabled, focused, and property comparisons.

- [x] Add failing endpoint tests where dispatcher-scheduled changes satisfy `exists`, `visible`, and a property predicate after at least one poll.
- [x] Add timeout tests that assert final existence/property state and candidate details.
- [x] Run Avalonia and WPF endpoint filters and confirm failures.
- [x] Implement framework state reads with public APIs (`Visual.IsVisible`, `InputElement.IsEnabled`, focus state, and existing property enumeration/value conversion).
- [x] Route each probe through a fresh dispatcher call. Do not hold the dispatcher while delaying.
- [x] Advertise `wait-for: true` on Avalonia and WPF.
- [x] Rerun the endpoint tests.

### Task 4: Ordered hit testing

**Files:**
- Create: `src/XamlMcp.Avalonia/Observation/CoordinateService.cs`
- Create: `src/XamlMcp.Wpf/Observation/WpfCoordinateService.cs`
- Create: `src/XamlMcp.WinUI/Observation/WinUiCoordinateService.cs`
- Create: `src/XamlMcp.Maui/Observation/MauiCoordinateService.cs`
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs`
- Modify: `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`
- Modify: `src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs`
- Modify: `src/XamlMcp.Maui/MauiInspectorEndpoint.cs`
- Create: `tests/XamlMcp.Tests/Observation/CoordinateServiceTests.cs`
- Create: `tests/XamlMcp.Wpf.Tests/Observation/WpfCoordinateServiceTests.cs`
- Create: `tests/XamlMcp.WinUI.Tests/Observation/WinUiCoordinateServiceTests.cs`
- Create: `tests/XamlMcp.Maui.Tests/Observation/MauiCoordinateServiceTests.cs`

**Interfaces:**
- Produces: `HitTestResult HitTest(HitTestRequest request)` and shared map helpers per framework.

- [x] Add failing tests for deepest-first stacks, out-of-bounds empty results, locator roots, multi-root ambiguity, finite-coordinate validation, one snapshot, and unchanged observation digest on all four frameworks.
- [x] Run all four focused coordinate test classes and confirm failures.
- [x] Implement root selection and local coordinate validation. Avalonia/WPF use native hit-testing and parent walks; WinUI/MAUI enumerate containing visual bounds with a 10,000-node cap and order by depth then area, following the local Ailoha 0.2.4 reference.
- [x] Begin one snapshot after root resolution and record every returned node into it.
- [x] Add endpoint routes and advertise `hit-test: true` on all four frameworks.
- [x] Rerun coordinate and endpoint tests.

### Task 5: Same-capture screenshot node maps

**Files:**
- Modify: `src/XamlMcp.Avalonia/Values/ScreenshotService.cs`
- Modify: `src/XamlMcp.Wpf/Values/WpfScreenshotService.cs`
- Modify: `tests/XamlMcp.Tests/Values/ScreenshotServiceTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Values/WpfScreenshotServiceTests.cs`

**Interfaces:**
- Consumes: framework coordinate/map helpers from Task 4.
- Produces: `ScreenshotResult.NodeMap`, `SnapshotId`, and `Gaps` when requested.

- [x] Add failing tests that map clipped descendant bounds, preserve front-to-back order, reuse one snapshot, and report native-host gaps while retaining PNG data.
- [x] Add a mapped-reference round-trip assertion through `props` and `action` without `tree` or `search`.
- [x] Run both screenshot test classes and confirm failures.
- [x] Resolve one capture root, begin one snapshot, collect map/gaps, and render the existing PNG from that same root.
- [x] Detect Avalonia `NativeControlHost` and WPF `HwndHost` as `native-surface` gaps. Report transform/render failures per node and continue.
- [x] Advertise `screenshot.nodeMap: true` on Avalonia/WPF and rerun screenshot tests.

### Task 6: Capability gaps, live MCP gate, and closeout

**Files:**
- Modify: `src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs`
- Modify: `src/XamlMcp.Maui/MauiInspectorEndpoint.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Endpoint/WinUiInspectorEndpointTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Endpoint/MauiInspectorEndpointTests.cs`
- Modify: `tests/XamlMcp.Tests/EndToEnd/LiveMcpTests.cs`
- Modify: `docs/roadmap.md`

**Interfaces:**
- Produces: false wait/node-map capability flags and typed `unsupported-capability` routes on WinUI/MAUI.
- Produces: one real MCP flow using wait, hit-test, and mapped screenshot references.

- [x] Add failing WinUI/MAUI tests for enabled hit-test, false wait/node-map flags, and typed direct-call rejections for the unsupported features.
- [x] Add a real MCP test that waits for asynchronous state, hit-tests a point, captures a node map, and calls `props`/`action` with returned references without discovery calls.
- [x] Implement the disabled routes and finish MCP wiring.
- [x] Run focused protocol, resolver, wait, coordinate, screenshot, endpoint, and live MCP tests.
- [x] Run the default Avalonia and Avalonia 12.1.0 suites, then WPF, WinUI, and both MAUI targets serially.
- [x] Request code review, fix every Critical/Important finding, and rerun affected tests.
- [x] Update M25 to done in `docs/roadmap.md`, run `git diff --check`, audit every design requirement, and commit with `feat: implement M25 deterministic observation`.

### Closeout evidence

- Full post-review matrix: Avalonia 11.3.18 and 12.1.0 each 692 passed / 3 environment-gated skips; WPF 166 / 2; WinUI 153 / 6; MAUI `net10.0` 223 / 11; MAUI Windows 15 / 0.
- Real MCP coverage waits for asynchronous state, hit-tests a logical point, captures a mapped screenshot, and round-trips returned references through `props` and `action` without discovery calls.
- Both final reviews reported no Critical findings. Every Important finding was fixed and scoped re-review passed: bounded dispatcher-inclusive deadlines, exact-ref live detachment, scoped ambiguity, session cancellation, MAUI scale/root identity, hidden-subtree pruning, single-snapshot screenshot roots, ancestor clipping, and atomic-render gaps.
- Deferred Minor refactors: framework resolver/child-enumeration wiring remains duplicated, and coordinate/screenshot collectors share root resolution but retain framework-specific transform and clipping code. The behaviors are pinned by cross-framework regression tests; consolidating them now would add integration risk without changing the M25 wire contract or user-visible semantics.
