# M22 WinUI Input Backend Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Enable guarded raw click, move, wheel, key, and type input in the WinUI agent while sharing the Windows `SendInput` implementation with MAUI Windows.

**Architecture:** A new packable `XamlMcp.Windows.Input` library owns pure request planning and injectable Win32 guard/send logic. MAUI Windows and WinUI retain framework-specific target resolution, coordinate transforms, focus verification, and observation; both delegate exact-HWND foreground, pointer-destination, and partial-send handling to the shared core.

**Tech Stack:** C# 13, .NET 8/10, Windows App SDK 2.3.1, .NET MAUI 10.0.80, Win32 `SendInput`, xUnit 2.9.3.

## Global Constraints

- Protocol version remains 1; do not change `InputRequest` or `InputResult`.
- `XamlMcp.Windows.Input` targets `net8.0`, depends only on `XamlMcp.Protocol`, and is packable.
- The Windows App SDK stays at 2.3.1 and the Windows floor stays 10.0.17763.0.
- Only `mechanism: "raw"` is supported; routed WinUI input returns `unsupported-capability`.
- The exact request-owning top-level HWND must own the foreground immediately before injection.
- Pointer input requires the root HWND at the planned screen point to equal the request-owning HWND.
- Explicit key/type targets must accept programmatic focus and pass the focused-element postcondition.
- Cancellation or partial acceptance after any record is sent returns `outcome-indeterminate`.
- Touch, pen, routed-event emulation, WPF raw input, and control-matrix certification remain out of scope.

---

### Task 0: Record the main-design amendment before implementation

**Files:**
- Modify: `docs/specs/2026-07-11-avalonia-ai-inspector-design.md`
- Modify: `docs/specs/2026-07-20-winui-input-backend-design.md`

**Interfaces:**
- Produces: Amendment A7, which supersedes Amendment A4's disabled-input verdict.
- Produces: the exact-HWND, pointer-destination, raw-attribution, and residual-race constraints consumed by every implementation task.

- [x] **Step 1: Add Amendment A7 and align the focused input design**

Amendment A7 enables protocol-v1 raw WinUI input, requires exact owning-HWND foreground and pointer-destination checks, records explicit keyboard focus obligations, and documents the remaining non-atomic `SendInput` race.

- [x] **Step 2: Verify the docs-only prerequisite**

Run: `git diff --check -- docs/specs/2026-07-11-avalonia-ai-inspector-design.md docs/specs/2026-07-20-winui-input-backend-design.md`

Expected: no whitespace errors or contradictions with the focused design.

- [x] **Step 3: Commit before implementation code**

Completed by commit `a49402a` (`docs(winui): require exact input window ownership`). No production-code commit precedes it.

### Task 1: Extract the complete shared Windows input core without changing MAUI behavior

**Files:**
- Create: `src/XamlMcp.Windows.Input/XamlMcp.Windows.Input.csproj`
- Create: `src/XamlMcp.Windows.Input/Properties/AssemblyInfo.cs`
- Create: `src/XamlMcp.Windows.Input/IWindowsInputNative.cs`
- Create: `src/XamlMcp.Windows.Input/WindowsInputNative.cs`
- Create: `src/XamlMcp.Windows.Input/WindowsInputSender.cs`
- Create: `src/XamlMcp.Windows.Input/WindowsInputPlanner.cs`
- Modify: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiInputBackend.cs`
- Modify: `src/XamlMcp.Maui/XamlMcp.Maui.csproj`
- Modify: `tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj`
- Create: `tests/XamlMcp.WinUI.Tests/Interaction/WindowsInputPlannerTests.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj`
- Modify: `XamlMcp.slnx`
- Delete: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiInputPlanner.cs`
- Test: `tests/XamlMcp.Maui.Tests/Windows/WindowsMauiInputBackendTests.cs`

**Interfaces:**
- Produces: `WindowsInputPlanner.Plan(InputRequest, WindowsInputTarget?, WindowsVirtualScreen) -> WindowsInputPlan`.
- Produces: internal records `WindowsInputTarget`, `WindowsVirtualScreen`, `WindowsInputRecord`, and `WindowsInputPlan` in namespace `XamlMcp.Windows.Input`.
- Produces: `WindowsInputSender.Send(nint ownerHwnd, WindowsInputPlan plan, CancellationToken)` with the existing process-wide foreground behavior only.
- Preserves: `WindowsMauiInputBackend.SendAsync` behavior, error codes, messages, geometry, journal attribution, and result shape.

- [ ] **Step 1: Point the MAUI planner tests at the wished-for shared namespace and class**

```csharp
using XamlMcp.Windows.Input;

var click = WindowsInputPlanner.Plan(
    new InputRequest { Kind = "click", Mechanism = "raw", Button = "right" },
    new WindowsInputTarget(10, 20, 30, 40),
    new WindowsVirtualScreen(0, 0, 1920, 1080));
```

Add the same representative click/wheel, modifier/key, Unicode text, invalid-coordinate, and unsupported-mechanism assertions to `WindowsInputPlannerTests` in the WinUI test assembly. These tests exercise only the shared planner and contain no WinUI production code.

- [ ] **Step 2: Run the focused tests and verify RED**

Run: `dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0 --filter FullyQualifiedName~WindowsMauiInputBackendTests`

Run: `dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WindowsInputPlannerTests`

Expected: compilation fails because `XamlMcp.Windows.Input` and `WindowsInputPlanner` do not exist.

- [ ] **Step 3: Add the shared project and move planner/native/sender code without hardening it**

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <IsPackable>true</IsPackable>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <Description>Shared guarded Win32 raw-input planning and injection for XamlMcp Windows agents.</Description>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\XamlMcp.Protocol\XamlMcp.Protocol.csproj" />
  </ItemGroup>
</Project>
```

```csharp
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("XamlMcp.Maui")]
[assembly: InternalsVisibleTo("XamlMcp.WinUI")]
[assembly: InternalsVisibleTo("XamlMcp.Maui.Tests")]
[assembly: InternalsVisibleTo("XamlMcp.WinUI.Tests")]
```

Rename `WindowsMauiInputPlanner` to `WindowsInputPlanner`; preserve every validation branch, key mapping, normalization rule, and record shape from the source file. Move the existing MAUI native structs, marshalling, `OwnsForeground`, `TryAcquireForeground`, virtual-screen metrics, `ClientToScreen`, and partial-send classification into the shared project. Do not add `WindowFromPoint`, `GetAncestor`, exact-HWND comparison, or focus logic in this task.

- [ ] **Step 4: Switch MAUI to the behavior-equivalent shared core and add project references**

Add `XamlMcp.Windows.Input` to `XamlMcp.slnx`; reference it from MAUI production/tests only when the target platform identifier is `windows`, and reference it unconditionally from WinUI tests. Replace MAUI's embedded planner/native/send code with calls to the shared types while retaining the process-wide foreground predicate and the original order of cancellation, acquisition, send, journal, and result steps. Confirm the project remains unsigned so plain `InternalsVisibleTo` names are valid, and confirm `Directory.Build.props` contributes the repository README and package metadata during `dotnet pack`.

- [ ] **Step 5: Verify the behavior-preserving extraction**

Run: `dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0 --filter FullyQualifiedName~WindowsMauiInputBackendTests`

Run: `dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0`

Run: `dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WindowsInputPlannerTests`

Expected: planner tests and the complete MAUI Windows suite pass with no behavior changes.

- [ ] **Step 6: Commit the extraction alone**

```powershell
git add XamlMcp.slnx src/XamlMcp.Windows.Input src/XamlMcp.Maui/Platforms/Windows/WindowsMauiInputBackend.cs src/XamlMcp.Maui/Platforms/Windows/WindowsMauiInputPlanner.cs src/XamlMcp.Maui/XamlMcp.Maui.csproj tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj tests/XamlMcp.Maui.Tests/Windows/WindowsMauiInputBackendTests.cs tests/XamlMcp.WinUI.Tests/Interaction/WindowsInputPlannerTests.cs tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj
git commit -m "refactor(input): extract shared Windows input core"
```

### Task 2: Harden the shared sender with exact-window guards

**Files:**
- Modify: `src/XamlMcp.Windows.Input/IWindowsInputNative.cs`
- Modify: `src/XamlMcp.Windows.Input/WindowsInputNative.cs`
- Modify: `src/XamlMcp.Windows.Input/WindowsInputSender.cs`
- Create: `tests/XamlMcp.WinUI.Tests/Interaction/WindowsInputSenderTests.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj`

**Interfaces:**
- Produces: `WindowsInputSender.EnsureForeground(nint ownerHwnd)`.
- Produces: `WindowsInputSender.Send(nint ownerHwnd, WindowsInputPlan plan, CancellationToken) -> void`.
- Changes: process-wide foreground acceptance to exact root-HWND acceptance for MAUI and future WinUI consumers.
- Adds: exact root-HWND `WindowFromPoint` rejection for every pointer plan.

- [ ] **Step 1: Write sender tests with a deterministic fake native surface**

```csharp
[Fact]
public void Send_Should_Reject_A_Same_Process_Sibling_At_The_Pointer_Point()
{
    var native = new FakeWindowsInputNative
    {
        ForegroundRoot = (nint)10,
        PointRoot = (nint)20,
    };
    var sender = new WindowsInputSender(native);
    var plan = new WindowsInputPlan([new(WindowsInputRecordKind.Move)], 100, 200);

    var error = Assert.Throws<InspectorRpcException>(
        () => sender.Send((nint)10, plan, CancellationToken.None));

    Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
    Assert.Equal(0, native.SendCalls);
}

[Fact]
public void EnsureForeground_Should_Acquire_And_Recheck_The_Exact_Owner()
{
    var native = new FakeWindowsInputNative { ForegroundRoot = (nint)20 };
    native.AfterAcquire = hwnd => native.ForegroundRoot = hwnd;

    new WindowsInputSender(native).EnsureForeground((nint)10);

    Assert.Equal((nint)10, native.AcquiredWindow);
}

[Fact]
public void Send_Should_Classify_Partial_Acceptance_As_Indeterminate()
{
    var native = new FakeWindowsInputNative
    {
        ForegroundRoot = (nint)10,
        PointRoot = (nint)10,
        AcceptedRecords = 1,
    };
    var plan = new WindowsInputPlan(
        [new(WindowsInputRecordKind.LeftDown), new(WindowsInputRecordKind.LeftUp)], 10, 10);

    var error = Assert.Throws<InspectorRpcException>(
        () => new WindowsInputSender(native).Send((nint)10, plan, CancellationToken.None));

    Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, error.Code);
}
```

Add a companion test where `ForegroundRoot` is a same-process sibling HWND; assert one acquisition attempt followed by `cannot-execute`. The fake records acquisition/send calls and treats HWND identity independently of process ownership.

- [ ] **Step 2: Run sender tests and verify RED**

Run: `dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WindowsInputSenderTests`

Expected: tests fail because the extracted sender still accepts process-wide foreground ownership and has no pointer-destination check.

- [ ] **Step 3: Implement the native seam and sender**

```csharp
internal interface IWindowsInputNative
{
    nint ForegroundRoot();
    nint RootWindowFromPoint(int x, int y);
    void TryAcquireForeground(nint window);
    int Send(IReadOnlyList<WindowsInputRecord> records);
}

internal sealed class WindowsInputSender(IWindowsInputNative native)
{
    public WindowsInputSender() : this(WindowsInputNative.Instance) { }

    public void EnsureForeground(nint ownerHwnd)
    {
        if (ownerHwnd == 0) throw Cannot("the target window has no HWND");
        if (native.ForegroundRoot() == ownerHwnd) return;
        native.TryAcquireForeground(ownerHwnd);
        if (native.ForegroundRoot() != ownerHwnd)
            throw Cannot("Windows did not grant foreground ownership to the target window");
    }

    public void Send(nint ownerHwnd, WindowsInputPlan plan, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureForeground(ownerHwnd);
        if (plan.ScreenX is { } x && plan.ScreenY is { } y
            && native.RootWindowFromPoint(checked((int)Math.Round(x)), checked((int)Math.Round(y))) != ownerHwnd)
            throw Cannot("another window covers the raw input destination");
        cancellationToken.ThrowIfCancellationRequested();
        var sent = native.Send(plan.Records);
        if (sent != plan.Records.Count)
            throw sent > 0
                ? new InspectorRpcException(InspectorErrorCode.OutcomeIndeterminate,
                    "Windows accepted only part of the raw input sequence; its outcome is indeterminate.")
                : Cannot("Windows rejected the raw input sequence");
        if (cancellationToken.IsCancellationRequested)
            throw new InspectorRpcException(InspectorErrorCode.OutcomeIndeterminate,
                "Raw input was sent before cancellation; its outcome is indeterminate.");
    }

    private static InspectorRpcException Cannot(string message)
        => new(InspectorErrorCode.CannotExecute, message);
}
```

Extend the extracted `WindowsInputNative` with `WindowFromPoint` and `GetAncestor(GA_ROOT)`; both `ForegroundRoot()` and `RootWindowFromPoint()` return root HWNDs. This task changes no focus behavior.

- [ ] **Step 4: Run sender and planner tests and verify GREEN**

Run: `dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WindowsInputSenderTests`

Run: `dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0 --filter FullyQualifiedName~WindowsMauiInputBackendTests`

Expected: sender tests pass, and MAUI planner/input tests remain green while inheriting the exact-window behavior.

- [ ] **Step 5: Commit the guarded sender**

```powershell
git add src/XamlMcp.Windows.Input tests/XamlMcp.WinUI.Tests
git commit -m "fix(input): require exact Windows input destination"
```

### Task 3: Add the MAUI explicit-keyboard focus hardening

**Files:**
- Modify: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiInputBackend.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Windows/WindowsMauiInputBackendTests.cs`

**Interfaces:**
- Consumes: `WindowsInputPlanner`, `WindowsInputNative`, and `WindowsInputSender`.
- Preserves: `IMauiInputBackend.SendAsync(MauiPlatformViewLease?, InputRequest, CancellationToken)`.
- Adds: `WindowsMauiInputBackend.EnsureKeyboardTarget(FrameworkElement?, InputRequest)`.

- [ ] **Step 1: Add focus-policy tests before changing the backend**

```csharp
[Theory]
[InlineData("key")]
[InlineData("type")]
public void SendAsync_Should_Reject_An_Explicit_Keyboard_Target_That_Is_Not_A_Control(string kind)
{
    var request = new InputRequest
    {
        Kind = kind,
        Mechanism = "raw",
        Key = kind == "key" ? "A" : null,
        Text = kind == "type" ? "text" : null,
    };

    var error = Assert.Throws<InspectorRpcException>(
        () => WindowsMauiInputBackend.EnsureKeyboardTarget(new Border(), request));

    Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
}
```

This test uses only `Microsoft.UI.Xaml.Controls.Border` and the existing MAUI test assembly's `InternalsVisibleTo` access. Focus-success coverage uses `WindowsMauiTestObjects` and the MAUI-linked `WinUiDispatcherFixture`; do not reference the WinUI test project.

- [ ] **Step 2: Run the focus tests and verify RED**

Run: `dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0 --filter FullyQualifiedName~WindowsMauiInputBackendTests`

Expected: compilation fails because `EnsureKeyboardTarget` does not exist.

- [ ] **Step 3: Replace embedded interop with the shared core and enforce focus**

```csharp
internal static void EnsureKeyboardTarget(FrameworkElement? element, InputRequest request)
{
    if (element is null || request.Kind is not ("key" or "type")) return;
    if (element is not Control control || !control.Focus(FocusState.Programmatic)
        || !ReferenceEquals(FocusManager.GetFocusedElement(element.XamlRoot), element))
    {
        throw new InspectorRpcException(
            InspectorErrorCode.CannotExecute,
            "the explicit MAUI keyboard target could not receive focus");
    }
}
```

The backend keeps the shared-core pipeline from Tasks 1–2. It calls `sender.EnsureForeground(hwnd)`, then `EnsureKeyboardTarget`, then `sender.Send(hwnd, plan, token)`. No extraction or exact-window behavior belongs in this commit.

- [ ] **Step 4: Verify the MAUI Windows regression net**

Run: `dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0`

Expected: all MAUI Windows tests pass.

- [ ] **Step 5: Commit the MAUI refactor**

```powershell
git add src/XamlMcp.Maui/Platforms/Windows/WindowsMauiInputBackend.cs tests/XamlMcp.Maui.Tests/Windows/WindowsMauiInputBackendTests.cs
git commit -m "fix(maui): require focused raw keyboard targets"
```

### Task 4: Implement WinUI target resolution and input service

**Files:**
- Create: `src/XamlMcp.WinUI/Interaction/WinUiInputService.cs`
- Create: `tests/XamlMcp.WinUI.Tests/Interaction/WinUiInputServiceTests.cs`
- Modify: `src/XamlMcp.WinUI/Windows/WinUiWindowRegistry.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Windows/WinUiWindowRegistryTests.cs`
- Modify: `src/XamlMcp.WinUI/XamlMcp.WinUI.csproj`

**Interfaces:**
- Produces: `WinUiWindowRegistry.ResolveInputOwner(FrameworkElement?) -> WinUiInputOwner`.
- Produces: `WinUiInputService.Input(InputRequest, CancellationToken) -> InputResult`.

- [ ] **Step 1: Write registry and service tests**

```csharp
[Fact]
public async Task ResolveInputOwner_Should_Select_The_Elements_Registered_Window()
{
    await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
    {
        var secondRoot = new Grid();
        var second = new Window { Content = secondRoot };
        second.Activate();
        var registry = new WinUiWindowRegistry(window.DispatcherQueue);
        using var firstRegistration = registry.Register(window);
        using var secondRegistration = registry.Register(second);
        try
        {
            var owner = registry.ResolveInputOwner(secondRoot);
            Assert.Same(second, owner.Window);
            Assert.NotEqual(0, owner.Hwnd);
        }
        finally { second.Close(); }
        return true;
    });
}

[Fact]
public void Input_Should_Reject_Routed_Mechanism()
{
    var error = Assert.Throws<InspectorRpcException>(() => fixture.Service.Input(
        new InputRequest { Kind = "click", Mechanism = "routed" }, CancellationToken.None));
    Assert.Equal(InspectorErrorCode.UnsupportedCapability, error.Code);
}

[Theory]
[InlineData("key")]
[InlineData("type")]
public async Task Input_Should_Reject_An_Unfocusable_Explicit_Keyboard_Target(string kind)
{
    var fixture = await WinUiInputTestFixture.CreateAsync(new Border { Name = "notFocusable" });
    var request = new InputRequest
    {
        Ref = fixture.TargetRef,
        Kind = kind,
        Mechanism = "raw",
        Key = kind == "key" ? "A" : null,
        Text = kind == "type" ? "text" : null,
    };

    var error = Assert.Throws<InspectorRpcException>(
        () => fixture.Service.Input(request, CancellationToken.None));
    Assert.Equal(InspectorErrorCode.CannotExecute, error.Code);
}
```

Construct the service with an injectable `WindowsInputSender` fake path so unit tests never inject global input.

- [ ] **Step 2: Run the new tests and verify RED**

Run: `dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter "FullyQualifiedName~WinUiInputServiceTests|FullyQualifiedName~WinUiWindowRegistryTests"`

Expected: compilation fails because `WinUiInputService` and `ResolveInputOwner` do not exist.

- [ ] **Step 3: Add owner resolution and the input service**

```csharp
internal sealed record WinUiInputOwner(Window Window, nint Hwnd, FrameworkElement Root);

internal WinUiInputOwner ResolveInputOwner(FrameworkElement? element)
{
    var window = element is null
        ? PrimaryWindow ?? throw Invalid("no registered WinUI input window is available")
        : _entries.Keys.SingleOrDefault(candidate => candidate.Content is FrameworkElement root
            && ReferenceEquals(root.XamlRoot, element.XamlRoot))
          ?? throw Invalid("the WinUI target has no registered owning window");
    var root = window.Content as FrameworkElement
        ?? throw Invalid("the owning WinUI window has no root");
    var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
    if (hwnd == 0) throw Invalid("the owning WinUI window has no HWND");
    return new(window, hwnd, root);
}
```

`WinUiInputService` resolves `request.Ref` as `FrameworkElement`, computes client origin plus `TransformToVisual(root)` and `RasterizationScale`, translates explicit root coordinates, calls `EnsureForeground`, enforces explicit key/type focus, plans, sends, and returns `new InputResult("raw", request.Kind, target?.GetType().Name, target?.Name)`.

- [ ] **Step 4: Run the focused WinUI tests and verify GREEN**

Run: `dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter "FullyQualifiedName~WinUiInputServiceTests|FullyQualifiedName~WinUiWindowRegistryTests|FullyQualifiedName~WindowsInputSenderTests"`

Expected: all focused tests pass without sending OS input.

- [ ] **Step 5: Commit the WinUI input service**

```powershell
git add src/XamlMcp.WinUI tests/XamlMcp.WinUI.Tests/Interaction/WinUiInputServiceTests.cs tests/XamlMcp.WinUI.Tests/Windows/WinUiWindowRegistryTests.cs
git commit -m "feat(winui): add guarded raw input service"
```

### Task 5: Make observation cancellation mutation-safe and route input

**Files:**
- Modify: `src/XamlMcp.WinUI/Observation/WinUiObservationService.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Observation/WinUiObservationServiceTests.cs`
- Modify: `src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Endpoint/WinUiInspectorEndpointTests.cs`

**Interfaces:**
- Consumes: `WinUiInputService.Input`.
- Preserves: `RunObservedAsync<T>` signature.
- Changes: cancellation during settle/diff after `mutate()` returns becomes `outcome-indeterminate`; cancellation thrown by `mutate()` remains the mutation's own classification.

- [ ] **Step 1: Add RED tests for post-mutation cancellation and endpoint capability/routing**

```csharp
[Fact]
public async Task RunObservedAsync_Should_Classify_Cancellation_After_Mutation_As_Indeterminate()
{
    using var cancellation = new CancellationTokenSource();
    var error = await Assert.ThrowsAsync<InspectorRpcException>(() => service.RunObservedAsync(
        new ObserveOptionsDto { SettleMs = 100 }, null,
        () => { cancellation.Cancel(); return 42; }, cancellation.Token));
    Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, error.Code);
}

[Fact]
public async Task RunObservedAsync_Should_Preserve_Cancellation_Thrown_By_The_Mutation()
{
    using var cancellation = new CancellationTokenSource();
    cancellation.Cancel();

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunObservedAsync<int>(
        new ObserveOptionsDto { SettleMs = 100 }, null,
        () => Task.FromCanceled<int>(cancellation.Token), CancellationToken.None));
}

[Fact]
public async Task Composed_Endpoint_Should_Advertise_Raw_Input_And_Reject_Routed_Input()
{
    Assert.True(endpoint.BuildCapabilities().Tools["input"]);
    Assert.True(endpoint.BuildCapabilities().Tools["input-raw"]);
    var error = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
        Request("input", new InputRequest { Kind = "click", Mechanism = "routed" }),
        CancellationToken.None));
    Assert.Equal(InspectorErrorCode.UnsupportedCapability, error.Code);
}
```

- [ ] **Step 2: Run the tests and verify RED**

Run: `dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter "FullyQualifiedName~WinUiObservationServiceTests|FullyQualifiedName~WinUiInspectorEndpointTests"`

Expected: post-mutation settle cancellation escapes as `OperationCanceledException`; mutation-thrown cancellation already passes through; composed input remains disabled.

- [ ] **Step 3: Scope indeterminate cancellation to the post-mutation observation phase and compose input**

```csharp
var result = await mutate();
try
{
    if (settleMs > 0)
    {
        await Task.Delay(settleMs, cancellationToken);
    }
    cancellationToken.ThrowIfCancellationRequested();
    await Task.Yield();

    // The existing roots-after capture, diff, optional hash, and snapshot code remains here.
}
catch (OperationCanceledException)
{
    throw new InspectorRpcException(
        InspectorErrorCode.OutcomeIndeterminate,
        "The WinUI mutation completed before observation was cancelled; its outcome is indeterminate.");
}
```

Do not wrap `await mutate()` in this catch. `WindowsInputSender` preserves pre-send cancellation and returns `outcome-indeterminate` itself only after records were accepted.

Compose `_input = new WinUiInputService(nodes, windows)`, replace `Disabled("input")` with a `ServiceMethod`, add `ObservedInput`, and set `tools["input-raw"] = tools["input"]`.

- [ ] **Step 4: Run endpoint and observation tests and verify GREEN**

Run: `dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter "FullyQualifiedName~WinUiObservationServiceTests|FullyQualifiedName~WinUiInspectorEndpointTests"`

Expected: focused tests pass.

- [ ] **Step 5: Commit routing and cancellation semantics**

```powershell
git add src/XamlMcp.WinUI/Observation src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs tests/XamlMcp.WinUI.Tests/Observation tests/XamlMcp.WinUI.Tests/Endpoint
git commit -m "feat(winui): route observed raw input"
```

### Task 6: Prove all advertised kinds on an interactive WinUI desktop

**Files:**
- Modify: `tests/WinUiTestHost/MainWindow.xaml`
- Modify: `tests/WinUiTestHost/MainWindow.xaml.cs`
- Create: `tests/XamlMcp.WinUI.Tests/Live/LiveWinUiInputTests.cs`
- Create: `tests/XamlMcp.WinUI.Tests/Live/ForeignOverlayWindow.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Live/LiveWinUiMcpTests.cs`
- Modify: `tests/WinUiAttachProbe/run-consumer-proof.ps1`

**Interfaces:**
- Produces fixture status nodes `pointerStatus`, `wheelStatus`, and `keyStatus`.
- Verifies real RPC results for click, move, wheel, key, and type.
- Verifies live `cannot-execute` for an explicit unfocusable target.
- Verifies live `cannot-execute` when a topmost no-activate HWND from the test-runner process covers the requested root point.

- [ ] **Step 1: Add the live workflow and change the MCP expectation from disabled to enabled**

```csharp
[WinUiDesktopFact]
public async Task Raw_Input_Should_Drive_Every_Advertised_Kind()
{
    await using var host = await WinUiProcessFixture.StartAsync(hidden: false);
    var tree = await host.CallResultAsync("getTree", new TreeRequest());
    var snapshot = tree.GetProperty("snapshotId").GetInt64();
    NodeRef Ref(string name) => new(snapshot, RequireNodeId(tree, name));

    var click = await host.CallResultAsync("input", new InputRequest
        { Ref = Ref("incrementButton"), Kind = "click", Mechanism = "raw" });
    Assert.Equal("raw", click.GetProperty("mechanism").GetString());
    Assert.Equal("1", await PropertyText(host, Ref("counterText"), "Text"));

    await host.CallResultAsync("input", new InputRequest
        { X = 1, Y = 1, Kind = "move", Mechanism = "raw", Observe = Disabled });
    await host.CallResultAsync("input", new InputRequest
        { Ref = Ref("renderProbe"), Kind = "move", Mechanism = "raw" });
    Assert.Equal("pointer-moved", await PropertyText(host, Ref("pointerStatus"), "Text"));

    await host.CallResultAsync("input", new InputRequest
        { Ref = Ref("rootScroll"), Kind = "wheel", DeltaY = -120, Mechanism = "raw" });
    Assert.StartsWith("wheel:", await PropertyText(host, Ref("wheelStatus"), "Text"));

    await host.CallResultAsync("input", new InputRequest
        { Ref = Ref("incrementButton"), Kind = "key", Key = "A", Mechanism = "raw" });
    Assert.Contains("A", await PropertyText(host, Ref("keyStatus"), "Text"));

    await host.CallResultAsync("setProp", new SetPropRequest
    {
        Ref = Ref("inputText"),
        Name = "Text",
        Value = new ValueDto(ValueKind.String, "", null, null, false),
        Observe = new ObserveOptionsDto { Enabled = false },
    });
    var typed = await host.CallResultAsync("input", new InputRequest
        { Ref = Ref("inputText"), Kind = "type", Text = "winui-input", Mechanism = "raw" });
    Assert.Equal("raw", typed.GetProperty("mechanism").GetString());
    Assert.True(typed.TryGetProperty("digest", out _));
    Assert.Equal("winui-input", await PropertyText(host, Ref("inputText"), "Text"));
}

[WinUiDesktopFact]
public async Task Raw_Input_Should_Reject_Live_Focus_And_Foreign_Overlay_Failures()
{
    await using var host = await WinUiProcessFixture.StartAsync(hidden: false);
    var tree = await host.CallResultAsync("getTree", new TreeRequest());
    var snapshot = tree.GetProperty("snapshotId").GetInt64();
    var renderProbe = new NodeRef(snapshot, RequireNodeId(tree, "renderProbe"));

    var focusError = await host.CallErrorAsync("input", new InputRequest
        { Ref = renderProbe, Kind = "key", Key = "A", Mechanism = "raw" });
    Assert.Equal((int)InspectorErrorCode.CannotExecute, focusError.GetProperty("code").GetInt32());

    using var overlay = ForeignOverlayWindow.CoverClientPoint(
        host.Process.MainWindowHandle, clientX: 5, clientY: 5);
    var overlayError = await host.CallErrorAsync("input", new InputRequest
        { X = 5, Y = 5, Kind = "move", Mechanism = "raw" });
    Assert.Equal((int)InspectorErrorCode.CannotExecute, overlayError.GetProperty("code").GetInt32());
}
```

In `LiveWinUiMcpTests`, call raw input against a ref and assert success plus `"mechanism":"raw"`; keep a routed call and assert `unsupported-capability`.

- [ ] **Step 2: Run the live test with desktop opt-in and verify RED**

Run: `$env:XAMLMCP_DESKTOP_TESTS='1'; dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~LiveWinUiInputTests`

Expected: the five-kind test fails because the host lacks the status probes; the rejection test fails because the focus and foreign-overlay live paths are not yet proven.

- [ ] **Step 3: Add host event probes and complete the live assertions**

```xml
<TextBlock x:Name="pointerStatus" Text="pointer-idle" />
<TextBlock x:Name="wheelStatus" Text="wheel-idle" />
<TextBlock x:Name="keyStatus" Text="key-idle" />
```

```csharp
Root.PointerMoved += (_, _) => pointerStatus.Text = "pointer-moved";
rootScroll.PointerWheelChanged += (_, args) =>
    wheelStatus.Text = $"wheel:{args.GetCurrentPoint(rootScroll).Properties.MouseWheelDelta}";
Root.KeyDown += (_, args) => keyStatus.Text = $"key:{args.Key}";
```

`ForeignOverlayWindow` converts the host HWND's `(5,5)` client point with `ClientToScreen`, creates a `STATIC` `WS_POPUP` HWND in the xUnit process with `WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`, positions it over that point, and destroys it on dispose. The foreign process identity makes this a real `WindowFromPoint` rejection, not a fake-native unit assertion.

Update the package proof pack list to include `XamlMcp.Windows.Input` before packing `XamlMcp.WinUI`.

- [ ] **Step 4: Run live and package gates**

Run: `$env:XAMLMCP_DESKTOP_TESTS='1'; dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter "FullyQualifiedName~LiveWinUiInputTests|FullyQualifiedName~LiveWinUiMcpTests"`

Run: `powershell -ExecutionPolicy Bypass -File tests/WinUiAttachProbe/run-consumer-proof.ps1`

Expected: every raw kind passes on an interactive foreground-grantable desktop; live unfocusable-target and foreign-overlay requests return `cannot-execute`; clean package consumption succeeds.

- [ ] **Step 5: Commit the live proof**

```powershell
git add tests/WinUiTestHost tests/XamlMcp.WinUI.Tests/Live tests/WinUiAttachProbe/run-consumer-proof.ps1
git commit -m "test(winui): prove raw input over MCP"
```

### Task 7: Close M22 documentation and regression gates

**Files:**
- Modify: `docs/roadmap.md`
- Modify: `docs/framework-feature-matrix.md`
- Modify: `README.md`
- Modify: `docs/plans/M22-winui-input-backend.md`

**Interfaces:**
- Documents: WinUI `input` and `input-raw` as conditional/raw-only and foreground-dependent.
- Documents: M22 status and exact completion gates.

- [ ] **Step 1: Update public capability documentation**

Add M22 to the roadmap, link the approved design and this plan, change WinUI `input` and `input-raw` from **U** to **C**, and describe exact-window foreground/destination checks plus the residual non-atomic race. Update README capability tables or prose that still calls WinUI input unsupported.

- [ ] **Step 2: Run the complete automated regression matrix**

Run: `dotnet test XamlMcp.slnx`

Run: `dotnet build XamlMcp.slnx -c Release`

Expected: both commands exit 0 with no failures or warnings treated as errors.

- [ ] **Step 3: Run packaging and targeted live verification**

Run: `dotnet pack src/XamlMcp.Windows.Input/XamlMcp.Windows.Input.csproj -c Release`

Run: `dotnet pack src/XamlMcp.WinUI/XamlMcp.WinUI.csproj -c Release`

Run: `dotnet pack src/XamlMcp.Maui/XamlMcp.Maui.csproj -c Release -f net10.0-windows10.0.26100.0`

Run: `$env:XAMLMCP_DESKTOP_TESTS='1'; dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~LiveWinUiInputTests`

Expected: all packages build and the five-kind live input proof passes.

- [ ] **Step 4: Audit the specification requirement by requirement**

Confirm the diff proves: shared packable core; MAUI extraction; exact foreground root; exact pointer destination root; explicit keyboard focus in both consumers; WinUI owner/coordinate resolution; observation indeterminate cancellation; endpoint/capability wiring; five live kinds; package consumption; roadmap/matrix/README updates. Mark every completed plan checkbox.

- [ ] **Step 5: Commit M22 closure**

```powershell
git add docs/roadmap.md docs/framework-feature-matrix.md README.md docs/plans/M22-winui-input-backend.md
git commit -m "docs(m22): close WinUI input backend milestone"
```
