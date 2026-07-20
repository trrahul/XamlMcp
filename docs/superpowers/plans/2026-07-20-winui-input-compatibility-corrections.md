# WinUI Input Compatibility Corrections Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Correct the merged WinUI raw-input backend so it preserves routed defaults on other frameworks, accepts owned WinUI popup HWNDs safely, targets composite controls, emits correct Win32 keyboard records, and keeps primary-window order stable.

**Architecture:** The bare `XamlMcp.Windows.Input` library retains Win32 planning and sending. A single WinUI-XAML-aware source helper is compiled into both WinUI and MAUI Windows, while additive capability flags let the MCP server choose a mechanism without changing protocol version 1. The same bounded HWND ownership predicate protects foreground and pointer-destination checks.

**Tech Stack:** C# 13, .NET 8/10, Windows App SDK 2.3.1, .NET MAUI 10.0.80, Win32 `SendInput`, xUnit 2.9.3.

## Global Constraints

- Main-design Amendments A7 and A8 already precede implementation in commits `f80829a` and `76638ee`.
- Protocol version remains 1; `input-routed` is an additive `CapabilitiesDto.Tools` key.
- `XamlMcp.Windows.Input` remains `net8.0`, packable, and free of `Microsoft.UI.Xaml` references.
- WinUI and MAUI Windows accept raw input only; WPF, Avalonia, and MAUI Android continue to accept routed input.
- An HWND is acceptable only when it is the registered owner or a same-process top-level window whose owner chain reaches that owner within 32 owner hops; cycles fail closed.
- The ownership predicate protects both foreground verification and `WindowFromPoint` verification.
- The MAUI linked XAML helper is compiled only for a Windows target framework.
- Explicit keyboard focus is verified by walking upward from `FocusManager.GetFocusedElement` with `VisualTreeHelper.GetParent`.
- BMP text emits down/up; supplementary text emits high-down, low-down, high-up, low-up; lone surrogates fail before injection.
- Navigation and Windows-logo key records carry `KEYEVENTF_EXTENDEDKEY`; Unicode records never do.
- M19 landed separately in commit `c9cad12`; do not reopen its catalog, ADB cache, Android lifecycle, or Android action work.
- The current worktree still contains an unrelated `ActionServiceTests` edit and `.mcp.json`. Inspect every diff, stage only named paths, and never run `git add .`.

---

### Task 1: Advertise routed-input support independently

**Files:**
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs`
- Modify: `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`
- Modify: `src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs`
- Modify: `src/XamlMcp.Maui/MauiInspectorEndpoint.cs`
- Modify: `tests/XamlMcp.Tests/InspectorServiceTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Endpoint/WpfInspectorEndpointTests.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Endpoint/WinUiInspectorEndpointTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Endpoint/MauiInspectorEndpointTests.cs`
- Modify exact capability-key expectations in: `tests/XamlMcp.Wpf.Tests/Live/LiveWpfAgentTests.cs`, `tests/XamlMcp.WinUI.Tests/Live/LiveWinUiAgentTests.cs`, `tests/XamlMcp.Maui.Tests/Live/LiveMauiWindowsCapabilityTests.cs`, `tests/XamlMcp.Maui.Tests/Live/LiveMauiAndroidCapabilityTests.cs`

**Interfaces:**
- Produces: `CapabilitiesDto.Tools["input-routed"]`.
- Preserves: `input-raw` as an independent raw-pipeline signal.
- MAUI derives routed support from `IMauiInputBackend.Mechanism`; no Android backend code changes.

- [x] **Step 1: Add failing capability assertions**

Add direct assertions to each endpoint suite:

```csharp
Assert.True(avaloniaCapabilities.Tools["input-routed"]);
Assert.True(wpfCapabilities.Tools["input-routed"]);
Assert.False(winUiCapabilities.Tools["input-routed"]);
Assert.Equal(
    string.Equals(platform.Input.Mechanism, "routed", StringComparison.Ordinal),
    mauiCapabilities.Tools["input-routed"]);
```

Add `"input-routed"` to every exact capability-key list. Assert `true` for MAUI Android and `false` for MAUI Windows.

- [x] **Step 2: Run the endpoint tests and verify RED**

Run:

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter FullyQualifiedName~InspectorServiceTests
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter FullyQualifiedName~WpfInspectorEndpointTests
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WinUiInspectorEndpointTests
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0 --filter FullyQualifiedName~MauiInspectorEndpointTests
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0 --filter FullyQualifiedName~MauiInspectorEndpointTests
```

Expected: assertions fail because `input-routed` is absent.

- [x] **Step 3: Publish the additive flag**

Add these assignments next to `input-raw`:

```csharp
// Avalonia and WPF
tools["input-routed"] = tools["input"];

// WinUI
tools["input-routed"] = false;

// MAUI descriptor list
Flag(
    "input-routed",
    _platform.InputAvailable
        && string.Equals(_platform.Input.Mechanism, "routed", StringComparison.Ordinal)),
```

Do not add `SupportsRouted` to `IMauiInputBackend`; `Mechanism` already expresses the active backend contract and avoids changes to M19 Android files.

- [x] **Step 4: Re-run the endpoint tests and verify GREEN**

Run the five commands from Step 2.

Expected: all focused endpoint tests pass and all exact key lists include `input-routed`.

- [x] **Step 5: Commit only capability hunks**

```powershell
git add src/XamlMcp.Avalonia/InspectorService.cs src/XamlMcp.Wpf/WpfInspectorEndpoint.cs src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs tests/XamlMcp.Tests/InspectorServiceTests.cs tests/XamlMcp.Wpf.Tests/Endpoint/WpfInspectorEndpointTests.cs tests/XamlMcp.Wpf.Tests/Live/LiveWpfAgentTests.cs tests/XamlMcp.WinUI.Tests/Endpoint/WinUiInspectorEndpointTests.cs tests/XamlMcp.WinUI.Tests/Live/LiveWinUiAgentTests.cs
git add src/XamlMcp.Maui/MauiInspectorEndpoint.cs tests/XamlMcp.Maui.Tests/Endpoint/MauiInspectorEndpointTests.cs tests/XamlMcp.Maui.Tests/Live/LiveMauiWindowsCapabilityTests.cs tests/XamlMcp.Maui.Tests/Live/LiveMauiAndroidCapabilityTests.cs
git diff --cached --check
git commit -m "feat(protocol): advertise routed input support"
```

Before committing, inspect `git diff --cached` and confirm no unrelated file is staged.

### Task 2: Select the MCP input default from capabilities

**Files:**
- Modify: `src/XamlMcp.Server/Tools/InteractionTools.cs`
- Modify: `tests/XamlMcp.Tests/Mcp/ToolContractTests.cs`

**Interfaces:**
- Produces: `InteractionTools.Input(..., string? mechanism = null, ...)`.
- Consumes: `AgentSession.Require().Capabilities.Tools["input-routed"]`.
- Preserves: every explicit mechanism string without rewriting or normalization.

- [x] **Step 1: Add failing default and explicit-mechanism tests**

```csharp
[Theory]
[InlineData(true, "routed")]
[InlineData(false, "raw")]
public async Task Input_Should_Select_An_Omitted_Mechanism_From_Capabilities(
    bool routedSupported,
    string expected)
{
    using var temp = new TempDiscoveryDirectory();
    var tools = new Dictionary<string, bool>
    {
        ["input"] = true,
        ["input-routed"] = routedSupported,
        ["input-raw"] = true,
    };
    await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities() with { Tools = tools });
    agent.Handle("input", request => new InputResult(
        request!.Value.GetProperty("mechanism").GetString()!, "click", null, null));
    agent.Start();
    McpTestSupport.WriteInstance(temp.Path, agent.Instance);
    await using var session = new AgentSession(temp.Path);
    await session.AttachAsync(agent.Instance.Pid);

    await new InteractionTools(session).Input(kind: "click", snapshotId: 1, nodeId: 2);

    Assert.Equal(expected, agent.LastParams("input")!.Value.GetProperty("mechanism").GetString());
}

[Theory]
[InlineData("routed")]
[InlineData("raw")]
public async Task Input_Should_Preserve_An_Explicit_Mechanism(string mechanism)
{
    using var temp = new TempDiscoveryDirectory();
    var capabilityTools = new Dictionary<string, bool>
    {
        ["input"] = true,
        ["input-routed"] = false,
        ["input-raw"] = true,
    };
    await using var agent = new FakeAgent(
        McpTestSupport.SampleCapabilities() with { Tools = capabilityTools });
    agent.Handle("input", _ => new InputResult(mechanism, "click", null, null));
    agent.Start();
    McpTestSupport.WriteInstance(temp.Path, agent.Instance);
    await using var session = new AgentSession(temp.Path);
    await session.AttachAsync(agent.Instance.Pid);

    await new InteractionTools(session).Input(
        kind: "click", snapshotId: 1, nodeId: 2, mechanism: mechanism);

    Assert.Equal(
        mechanism,
        agent.LastParams("input")!.Value.GetProperty("mechanism").GetString());
}
```

- [x] **Step 2: Run the tests and verify RED**

Run:

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~Input_Should_Select_An_Omitted_Mechanism_From_Capabilities|FullyQualifiedName~Input_Should_Preserve_An_Explicit_Mechanism"
```

Expected: the omitted WinUI-style case forwards `routed` instead of `raw`.

- [x] **Step 3: Resolve only omitted mechanisms**

Change the public tool parameter and request assignment:

```csharp
[Description("Omit to select routed when input-routed is advertised, otherwise raw; explicit routed or raw wins.")]
string? mechanism = null,
```

```csharp
Mechanism = mechanism ?? DefaultInputMechanism(),
```

Add:

```csharp
private string DefaultInputMechanism()
{
    var capabilities = _session.Require().Capabilities.Tools;
    return capabilities.TryGetValue("input-routed", out var routed) && routed
        ? "routed"
        : "raw";
}
```

Do not wrap the input mutation or observation cancellation path in this task.

- [x] **Step 4: Re-run the tests and verify GREEN**

Run:

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~ToolContractTests|FullyQualifiedName~AgentSessionTests"
```

Expected: all tool-contract and session tests pass.

- [x] **Step 5: Commit**

```powershell
git add src/XamlMcp.Server/Tools/InteractionTools.cs tests/XamlMcp.Tests/Mcp/ToolContractTests.cs
git diff --cached --check
git commit -m "fix(server): select compatible input default"
```

### Task 3: Generalize both HWND guards to bounded ownership

**Files:**
- Create: `tests/XamlMcp.WinUI.Tests/Interaction/FakeWindowsInputNative.cs`
- Modify: `src/XamlMcp.Windows.Input/IWindowsInputNative.cs`
- Modify: `src/XamlMcp.Windows.Input/WindowsInputNative.cs`
- Modify: `src/XamlMcp.Windows.Input/WindowsInputSender.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Interaction/WindowsInputSenderTests.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Interaction/WinUiInputServiceTests.cs`

**Interfaces:**
- Produces: `IWindowsInputNative.WindowProcessId(nint) -> uint`.
- Produces: `IWindowsInputNative.OwnerWindow(nint) -> nint`.
- Produces: one shared `FakeWindowsInputNative` for the WinUI test assembly.
- Preserves: cancellation and partial-send classification.

- [x] **Step 1: Consolidate the fake without behavior changes**

Move the two nested fakes into `FakeWindowsInputNative.cs`. Give it configurable properties and maps:

```csharp
internal sealed class FakeWindowsInputNative : IWindowsInputNative
{
    public nint ForegroundRootValue { get; set; }
    public nint PointRootValue { get; set; }
    public uint DefaultProcessId { get; set; } = 1;
    public Dictionary<nint, uint> ProcessIds { get; } = [];
    public Dictionary<nint, nint> Owners { get; } = [];
    public int AcceptedRecords { get; set; } = int.MaxValue;
    public nint AcquiredWindow { get; private set; }
    public int SendCalls { get; private set; }
    public Action<nint>? AfterAcquire { get; set; }
    public Action? AfterSend { get; set; }

    public uint WindowProcessId(nint window)
        => ProcessIds.TryGetValue(window, out var value) ? value : DefaultProcessId;
    public nint OwnerWindow(nint window)
        => Owners.TryGetValue(window, out var owner) ? owner : 0;

    public bool TryGetClientOrigin(nint window, out WindowsInputPoint point)
    {
        _ = window;
        point = default;
        return true;
    }

    public WindowsVirtualScreen GetVirtualScreen()
        => new(-100_000, -100_000, 200_000, 200_000);
    public nint ForegroundRoot() => ForegroundRootValue;
    public nint RootWindowFromPoint(int x, int y)
    {
        _ = x;
        _ = y;
        return PointRootValue;
    }

    public void TryAcquireForeground(nint window)
    {
        AcquiredWindow = window;
        AfterAcquire?.Invoke(window);
    }

    public int Send(IReadOnlyList<WindowsInputRecord> records)
    {
        SendCalls++;
        AfterSend?.Invoke();
        return Math.Min(records.Count, AcceptedRecords);
    }
}
```

Replace both nested classes with this shared fake, run the two test classes, and confirm they remain green before changing production behavior.

- [x] **Step 2: Add failing ownership tests for both guards**

```csharp
[Fact]
public void EnsureForeground_Should_Accept_An_Owned_Same_Process_Popup()
{
    var native = new FakeWindowsInputNative { ForegroundRootValue = (nint)20 };
    native.Owners[(nint)20] = (nint)10;

    new WindowsInputSender(native).EnsureForeground((nint)10);

    Assert.Equal(0, native.AcquiredWindow);
}

[Fact]
public void Send_Should_Accept_An_Owned_Same_Process_Popup_At_The_Point()
{
    var native = new FakeWindowsInputNative
    {
        ForegroundRootValue = (nint)20,
        PointRootValue = (nint)20,
    };
    native.Owners[(nint)20] = (nint)10;
    var plan = new WindowsInputPlan(
        [new WindowsInputRecord(WindowsInputRecordKind.Move)], 100, 200);

    new WindowsInputSender(native).Send((nint)10, plan, CancellationToken.None);

    Assert.Equal(1, native.SendCalls);
}
```

Add rejection tests for: an unowned same-process sibling, a foreign-process popup, an owner cycle, and a chain requiring 33 owner hops. Each rejection must assert `CannotExecute` and `SendCalls == 0` for the destination path.

- [x] **Step 3: Run the sender tests and verify RED**

Run:

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WindowsInputSenderTests
```

Expected: owned-popup foreground and destination cases fail under exact-HWND comparison.

- [x] **Step 4: Add Win32 owner/process queries and one predicate**

Extend the interface:

```csharp
uint WindowProcessId(nint window);
nint OwnerWindow(nint window);
```

Implement them in `WindowsInputNative`:

```csharp
private const uint GwOwner = 4;

public uint WindowProcessId(nint window)
{
    _ = GetWindowThreadProcessId(window, out var processId);
    return processId;
}

public nint OwnerWindow(nint window) => GetWindow(window, GwOwner);

[LibraryImport("user32.dll")]
private static partial nint GetWindow(nint window, uint command);
```

Add and reuse this sender predicate:

```csharp
private bool IsAcceptableWindow(nint owner, nint candidate)
{
    if (owner == 0 || candidate == 0) return false;
    var processId = _native.WindowProcessId(owner);
    if (processId == 0) return false;

    var visited = new HashSet<nint>();
    var current = candidate;
    for (var ownerHops = 0; ownerHops <= 32; ownerHops++)
    {
        if (!visited.Add(current) || _native.WindowProcessId(current) != processId) return false;
        if (current == owner) return true;
        if (ownerHops == 32) return false;
        current = _native.OwnerWindow(current);
        if (current == 0) return false;
    }
    return false;
}
```

Use it in both places:

```csharp
if (IsAcceptableWindow(window, _native.ForegroundRoot())) return;
_native.TryAcquireForeground(window);
if (!IsAcceptableWindow(window, _native.ForegroundRoot()))
    throw Cannot("Windows did not grant foreground ownership to the target window or an owned popup");
```

```csharp
if (plan.ScreenX is { } screenX && plan.ScreenY is { } screenY
    && !IsAcceptableWindow(ownerHwnd, _native.RootWindowFromPoint(
        checked((int)Math.Round(screenX)), checked((int)Math.Round(screenY)))))
{
    throw Cannot("another window covers the raw input destination");
}
```

- [x] **Step 5: Run focused tests and verify GREEN**

Run:

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter "FullyQualifiedName~WindowsInputSenderTests|FullyQualifiedName~WinUiInputServiceTests"
```

Expected: exact owner and owned popup pass; sibling, foreign, cyclic, and over-depth chains fail; cancellation tests remain green.

- [x] **Step 6: Commit**

```powershell
git add src/XamlMcp.Windows.Input/IWindowsInputNative.cs src/XamlMcp.Windows.Input/WindowsInputNative.cs src/XamlMcp.Windows.Input/WindowsInputSender.cs tests/XamlMcp.WinUI.Tests/Interaction/FakeWindowsInputNative.cs tests/XamlMcp.WinUI.Tests/Interaction/WindowsInputSenderTests.cs tests/XamlMcp.WinUI.Tests/Interaction/WinUiInputServiceTests.cs
git diff --cached --check
git commit -m "fix(windows): accept bounded owned input windows"
```

### Task 4: Extract shared Windows-XAML targeting without changing behavior

**Files:**
- Create: `src/XamlMcp.WinUI/Interaction/WindowsXamlInputTargeting.cs`
- Modify: `src/XamlMcp.WinUI/Interaction/WinUiInputService.cs`
- Modify: `src/XamlMcp.Maui/Platforms/Windows/WindowsMauiInputBackend.cs`
- Modify: `src/XamlMcp.Maui/XamlMcp.Maui.csproj`
- Modify: `tests/XamlMcp.Maui.Tests/Windows/WindowsMauiInputBackendTests.cs`

**Interfaces:**
- Produces: `WindowsXamlInputTargeting.Translate(FrameworkElement root, FrameworkElement? element, WindowsInputPoint origin, InputRequest request)`.
- Produces: `WindowsXamlInputTargeting.FocusKeyboardTarget(FrameworkElement?, InputRequest)`.
- Preserves in this task: exact focused-element identity, current coordinate formula, and current error classification.

- [x] **Step 1: Record the green characterization baseline**

Run:

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WinUiInputServiceTests
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0 --filter FullyQualifiedName~WindowsMauiInputBackendTests
```

Expected: current translation, exact-focus, and rejection tests pass before extraction.

- [x] **Step 2: Create the linked helper with existing semantics**

Use namespace `XamlMcp.Windows.Xaml`. Move raster-scale validation, `TransformToVisual(root)`, client-origin translation, and exact focus verification into:

```csharp
internal static class WindowsXamlInputTargeting
{
    public static (InputRequest Request, WindowsInputTarget? Target) Translate(
        FrameworkElement root,
        FrameworkElement? element,
        WindowsInputPoint origin,
        InputRequest request)
    {
        var scale = root.XamlRoot?.RasterizationScale ?? 0;
        if (!double.IsFinite(scale) || scale <= 0)
            throw Invalid("the owning Windows XAML window has no valid rasterization scale");

        WindowsInputTarget? target = null;
        if (element is not null)
        {
            var point = element.TransformToVisual(root).TransformPoint(new Windows.Foundation.Point());
            target = new WindowsInputTarget(
                origin.X + point.X * scale,
                origin.Y + point.Y * scale,
                element.ActualWidth * scale,
                element.ActualHeight * scale);
        }

        return (request with
        {
            X = request.X is { } x ? origin.X + x * scale : null,
            Y = request.Y is { } y ? origin.Y + y * scale : null,
        }, target);
    }

    public static void FocusKeyboardTarget(FrameworkElement? element, InputRequest request)
    {
        if (element is null || request.Kind is not ("key" or "type")) return;
        if (element.XamlRoot is not { } xamlRoot
            || element is not Control control
            || !control.Focus(FocusState.Programmatic)
            || !ReferenceEquals(FocusManager.GetFocusedElement(xamlRoot), element))
        {
            throw Cannot("the explicit Windows XAML keyboard target could not receive focus");
        }
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
    private static InspectorRpcException Cannot(string message)
        => new(InspectorErrorCode.CannotExecute, message);
}
```

- [x] **Step 3: Link it only into MAUI Windows and switch both adapters**

Inside the existing Windows-conditioned `ItemGroup` in `XamlMcp.Maui.csproj`, add:

```xml
<Compile Include="..\XamlMcp.WinUI\Interaction\WindowsXamlInputTargeting.cs"
         Link="Platforms\Windows\WindowsXamlInputTargeting.cs"
         Condition="$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'windows'" />
```

In both adapters, replace duplicated translation with:

```csharp
var translated = WindowsXamlInputTargeting.Translate(
    root, element, _sender.GetClientOrigin(hwnd), request);
var plan = WindowsInputPlanner.Plan(
    translated.Request, translated.Target, _sender.GetVirtualScreen());
WindowsXamlInputTargeting.FocusKeyboardTarget(element, request);
```

Delete both adapter-local focus methods. Keep the existing foreground, lease-current, cancellation, send, journal, and result ordering.

Replace the MAUI tests that called the removed static focus method with this adapter-contract test:

```csharp
[Fact]
public void Backend_Should_Declare_The_Raw_Mechanism()
{
    var journal = new WindowsMauiPlatformJournal();
    var backend = new WindowsMauiInputBackend(
        new WindowsMauiWindowRegistry(journal),
        journal);

    Assert.True(backend.SupportsRaw);
    Assert.Equal("raw", backend.Mechanism);
}
```

- [x] **Step 4: Verify both Windows and non-Windows target compilation**

Run:

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WinUiInputServiceTests
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0 --filter FullyQualifiedName~WindowsMauiInputBackendTests
dotnet build src/XamlMcp.Maui/XamlMcp.Maui.csproj -f net10.0
```

Expected: characterization tests pass and the plain `net10.0` target never compiles the Microsoft.UI.Xaml helper.

- [x] **Step 5: Commit the behavior-preserving extraction**

```powershell
git add src/XamlMcp.WinUI/Interaction/WindowsXamlInputTargeting.cs src/XamlMcp.WinUI/Interaction/WinUiInputService.cs src/XamlMcp.Maui/Platforms/Windows/WindowsMauiInputBackend.cs
git add src/XamlMcp.Maui/XamlMcp.Maui.csproj tests/XamlMcp.Maui.Tests/Windows/WindowsMauiInputBackendTests.cs
git diff --cached --check
git commit -m "refactor(windows): share WinUI XAML input targeting"
```

### Task 5: Accept descendant keyboard focus

**Files:**
- Modify: `src/XamlMcp.WinUI/Interaction/WindowsXamlInputTargeting.cs`
- Create: `tests/XamlMcp.WinUI.Tests/Interaction/WindowsXamlInputTargetingTests.cs`

**Interfaces:**
- Changes: `FocusKeyboardTarget` accepts the requested element or any visual descendant.

- [x] **Step 1: Add a failing composite-control test**

```csharp
[Theory]
[InlineData("key")]
[InlineData("type")]
public async Task FocusKeyboardTarget_Should_Accept_A_Focused_Template_Descendant(string kind)
{
    await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
    {
        var root = Assert.IsType<Grid>(window.Content);
        var child = new TextBox();
        var target = new ContentControl { IsTabStop = true, Content = child };
        target.GotFocus += (_, _) => child.Focus(FocusState.Programmatic);
        root.Children.Add(target);
        try
        {
            root.UpdateLayout();
            var request = new InputRequest
            {
                Kind = kind,
                Mechanism = "raw",
                Key = kind == "key" ? "A" : null,
                Text = kind == "type" ? "text" : null,
            };

            WindowsXamlInputTargeting.FocusKeyboardTarget(target, request);

            Assert.Same(child, FocusManager.GetFocusedElement(target.XamlRoot));
        }
        finally { root.Children.Remove(target); }
        return true;
    });
}
```

Keep the existing unfocusable and unrelated-target rejection tests.

- [x] **Step 2: Run the test and verify RED**

Run:

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WindowsXamlInputTargetingTests
```

Expected: exact identity rejects the focused child.

- [x] **Step 3: Walk from focused element to requested control**

```csharp
private static bool IsTargetOrDescendant(DependencyObject? focused, FrameworkElement target)
{
    for (var current = focused; current is not null; current = VisualTreeHelper.GetParent(current))
    {
        if (ReferenceEquals(current, target)) return true;
    }
    return false;
}
```

Replace the exact identity clause with:

```csharp
|| !IsTargetOrDescendant(FocusManager.GetFocusedElement(xamlRoot) as DependencyObject, element)
```

Import `Microsoft.UI.Xaml.Media`; do not enumerate the target's descendants.

- [x] **Step 4: Run focused WinUI and MAUI Windows tests**

Run:

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter "FullyQualifiedName~WindowsXamlInputTargetingTests|FullyQualifiedName~WinUiInputServiceTests"
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0 --filter FullyQualifiedName~WindowsMauiInputBackendTests
```

Expected: composite focus succeeds and rejection paths remain green.

- [x] **Step 5: Commit the focus hardening separately**

```powershell
git add src/XamlMcp.WinUI/Interaction/WindowsXamlInputTargeting.cs tests/XamlMcp.WinUI.Tests/Interaction/WindowsXamlInputTargetingTests.cs
git commit -m "fix(windows): accept descendant keyboard focus"
```

### Task 6: Correct keyboard records and consolidate planner coverage

**Files:**
- Modify: `src/XamlMcp.Windows.Input/WindowsInputPlanner.cs`
- Modify: `src/XamlMcp.Windows.Input/WindowsInputNative.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Interaction/WindowsInputPlannerTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Windows/WindowsMauiInputBackendTests.cs`

**Interfaces:**
- Changes: `WindowsInputRecord` gains `bool Extended = false`.
- Produces: `WindowsInputNative.KeyboardFlags(WindowsInputRecord) -> uint` as an internal pure mapping used by native conversion and tests.

- [x] **Step 1: Fold divergent MAUI planner assertions into the canonical suite**

Before deleting any MAUI planner tests, add these missing cases to `WindowsInputPlannerTests`:

```csharp
var unsupportedKey = Assert.Throws<InspectorRpcException>(() => WindowsInputPlanner.Plan(
    new InputRequest { Kind = "key", Mechanism = "raw", Key = "not-a-key" },
    null,
    new WindowsVirtualScreen(0, 0, 1920, 1080)));
Assert.Equal(InspectorErrorCode.UnsupportedCapability, unsupportedKey.Code);

AssertInvalid(
    new InputRequest { Kind = "click", Mechanism = "raw" },
    target: null);
```

Run the canonical planner tests and confirm these assertions pass. Then remove only the four planner test methods and their private `AssertInvalid` helper from `WindowsMauiInputBackendTests`; retain MAUI adapter tests.

- [x] **Step 2: Add failing extended-key, Unicode-order, and malformed-text tests**

```csharp
[Theory]
[InlineData("pageUp")]
[InlineData("pageDown")]
[InlineData("end")]
[InlineData("home")]
[InlineData("left")]
[InlineData("up")]
[InlineData("right")]
[InlineData("down")]
[InlineData("insert")]
[InlineData("delete")]
[InlineData("meta")]
public void Plan_Should_Mark_Enhanced_Keys_Extended(string key)
{
    var plan = WindowsInputPlanner.Plan(
        new InputRequest { Kind = "key", Mechanism = "raw", Key = key },
        null,
        new WindowsVirtualScreen(0, 0, 1920, 1080));
    Assert.All(plan.Records, record => Assert.True(record.Extended));
}

[Fact]
public void Plan_Should_Emit_Supplementary_Text_In_Paired_Down_Then_Up_Order()
{
    var plan = WindowsInputPlanner.Plan(
        new InputRequest { Kind = "type", Mechanism = "raw", Text = "😀" },
        null,
        new WindowsVirtualScreen(0, 0, 1920, 1080));
    Assert.Equal(
        [
            new WindowsInputRecord(WindowsInputRecordKind.UnicodeDown, 0xD83D),
            new WindowsInputRecord(WindowsInputRecordKind.UnicodeDown, 0xDE00),
            new WindowsInputRecord(WindowsInputRecordKind.UnicodeUp, 0xD83D),
            new WindowsInputRecord(WindowsInputRecordKind.UnicodeUp, 0xDE00),
        ],
        plan.Records);
}

[Theory]
[InlineData("\uD83D")]
[InlineData("\uDE00")]
public void Plan_Should_Reject_Unpaired_Surrogates(string text)
{
    var error = Assert.Throws<InspectorRpcException>(() => WindowsInputPlanner.Plan(
        new InputRequest { Kind = "type", Mechanism = "raw", Text = text },
        null,
        new WindowsVirtualScreen(0, 0, 1920, 1080)));
    Assert.Equal(InspectorErrorCode.InvalidQuery, error.Code);
}

[Fact]
public void KeyboardFlags_Should_Combine_Extended_And_KeyUp_But_Not_Unicode()
{
    Assert.Equal(0x0001u, WindowsInputNative.KeyboardFlags(
        new WindowsInputRecord(WindowsInputRecordKind.KeyDown, 0x25, Extended: true)));
    Assert.Equal(0x0003u, WindowsInputNative.KeyboardFlags(
        new WindowsInputRecord(WindowsInputRecordKind.KeyUp, 0x25, Extended: true)));
    Assert.Equal(0x0004u, WindowsInputNative.KeyboardFlags(
        new WindowsInputRecord(WindowsInputRecordKind.UnicodeDown, 0xD83D, Extended: true)));
}
```

Also assert ordinary letters, function keys, control, shift, and alt have `Extended == false`; assert `meta` modifier down/up records are extended while the modified letter is not.

- [x] **Step 3: Run planner tests and verify RED**

Run:

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WindowsInputPlannerTests
```

Expected: extended metadata is absent, supplementary ordering differs, and lone surrogates are accepted.

- [x] **Step 4: Implement key metadata and scalar-aware text planning**

Extend the record without changing existing positional arguments:

```csharp
internal sealed record WindowsInputRecord(
    WindowsInputRecordKind Kind,
    ushort Value = 0,
    int Data = 0,
    int NormalizedX = 0,
    int NormalizedY = 0,
    bool Extended = false);
```

Change key entries to a value plus extended metadata:

```csharp
private readonly record struct WindowsKey(ushort VirtualKey, bool Extended = false);

private static readonly IReadOnlyDictionary<string, WindowsKey> s_keys =
    new Dictionary<string, WindowsKey>(StringComparer.OrdinalIgnoreCase)
    {
        ["backspace"] = new(0x08), ["tab"] = new(0x09), ["enter"] = new(0x0D),
        ["shift"] = new(0x10), ["control"] = new(0x11), ["alt"] = new(0x12),
        ["escape"] = new(0x1B), ["space"] = new(0x20),
        ["pageUp"] = new(0x21, true), ["pageDown"] = new(0x22, true),
        ["end"] = new(0x23, true), ["home"] = new(0x24, true),
        ["left"] = new(0x25, true), ["up"] = new(0x26, true),
        ["right"] = new(0x27, true), ["down"] = new(0x28, true),
        ["insert"] = new(0x2D, true), ["delete"] = new(0x2E, true),
        ["meta"] = new(0x5B, true),
    };
```

Make `MapKey` return `WindowsKey`, make `ParseModifiers` return `List<WindowsKey>`, and construct key records as:

```csharp
records.Add(new(WindowsInputRecordKind.KeyDown, modifier.VirtualKey,
    Extended: modifier.Extended));
records.Add(new(WindowsInputRecordKind.KeyDown, key.VirtualKey, Extended: key.Extended));
records.Add(new(WindowsInputRecordKind.KeyUp, key.VirtualKey, Extended: key.Extended));
records.Add(new(WindowsInputRecordKind.KeyUp, modifiers[index].VirtualKey,
    Extended: modifiers[index].Extended));
```

For a single letter, digit, or function key, return `new WindowsKey(value)` so it remains non-extended. Map modifier tokens through `s_keys["control"]`, `s_keys["shift"]`, `s_keys["alt"]`, and `s_keys["meta"]`, and deduplicate the resulting `WindowsKey` values.

Use this text loop:

```csharp
for (var index = 0; index < request.Text.Length; index++)
{
    var first = request.Text[index];
    if (char.IsLowSurrogate(first))
        throw Invalid("type text contains an unpaired UTF-16 surrogate");
    if (!char.IsHighSurrogate(first))
    {
        records.Add(new(WindowsInputRecordKind.UnicodeDown, first));
        records.Add(new(WindowsInputRecordKind.UnicodeUp, first));
        continue;
    }
    if (++index >= request.Text.Length || !char.IsLowSurrogate(request.Text[index]))
        throw Invalid("type text contains an unpaired UTF-16 surrogate");
    var second = request.Text[index];
    records.Add(new(WindowsInputRecordKind.UnicodeDown, first));
    records.Add(new(WindowsInputRecordKind.UnicodeDown, second));
    records.Add(new(WindowsInputRecordKind.UnicodeUp, first));
    records.Add(new(WindowsInputRecordKind.UnicodeUp, second));
}
```

Add `KeyEventExtendedKey = 0x0001` and use:

```csharp
internal static uint KeyboardFlags(WindowsInputRecord record)
{
    var unicode = record.Kind is WindowsInputRecordKind.UnicodeDown
        or WindowsInputRecordKind.UnicodeUp;
    return (unicode ? KeyEventUnicode : record.Extended ? KeyEventExtendedKey : 0)
        | (record.Kind is WindowsInputRecordKind.KeyUp or WindowsInputRecordKind.UnicodeUp
            ? KeyEventKeyUp
            : 0);
}
```

Assign `KeyboardInput.Flags = KeyboardFlags(record)` in `ToNative`.

- [x] **Step 5: Run canonical and MAUI adapter tests**

Run:

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WindowsInputPlannerTests
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0 --filter FullyQualifiedName~WindowsMauiInputBackendTests
```

Expected: the canonical suite contains all former MAUI planner assertions plus the new record cases; MAUI retains adapter-only coverage.

- [x] **Step 6: Commit**

```powershell
git add src/XamlMcp.Windows.Input/WindowsInputPlanner.cs tests/XamlMcp.WinUI.Tests/Interaction/WindowsInputPlannerTests.cs tests/XamlMcp.Maui.Tests/Windows/WindowsMauiInputBackendTests.cs
git add src/XamlMcp.Windows.Input/WindowsInputNative.cs
git diff --cached --check
git commit -m "fix(windows): emit correct keyboard input records"
```

### Task 7: Ignore deactivation when selecting the primary WinUI window

**Files:**
- Modify: `src/XamlMcp.WinUI/Windows/WinUiWindowRegistry.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Windows/WinUiWindowRegistryTests.cs`

**Interfaces:**
- Produces: `WinUiWindowRegistry.RecordActivation(Window, WindowActivationState)` as an internal event-policy seam.

- [x] **Step 1: Add a failing activation-order test**

```csharp
[Fact]
public async Task Deactivated_Window_Should_Not_Become_Primary()
{
    await Fixture.InvokeAsync(window =>
    {
        var registry = new WinUiWindowRegistry(window.DispatcherQueue);
        using var primaryRegistration = registry.Register(window);
        var secondary = new Window { Content = new Grid() };
        secondary.Activate();
        using var secondaryRegistration = registry.Register(secondary);
        try
        {
            registry.RecordActivation(window, WindowActivationState.CodeActivated);
            Assert.Same(window, registry.PrimaryWindow);

            registry.RecordActivation(secondary, WindowActivationState.Deactivated);

            Assert.Same(window, registry.PrimaryWindow);
        }
        finally { secondary.Close(); }
        return true;
    });
}
```

- [x] **Step 2: Run the test and verify RED**

Run:

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~Deactivated_Window_Should_Not_Become_Primary
```

Expected: the policy seam is absent; after adding a direct extraction that still increments every event, the assertion fails.

- [x] **Step 3: Separate root rebinding from activation ordering**

```csharp
private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
{
    if (sender is Window window)
        RecordActivation(window, args.WindowActivationState);
}

internal void RecordActivation(Window window, WindowActivationState state)
{
    if (!_entries.TryGetValue(window, out var entry)) return;
    if (state is WindowActivationState.CodeActivated or WindowActivationState.PointerActivated)
        entry.ActivationSequence = ++_activationSequence;
    BindRoot(window, entry);
    Changed?.Invoke(this, EventArgs.Empty);
}
```

Add a companion assertion that `PointerActivated` advances the sequence.

- [x] **Step 4: Run registry tests and verify GREEN**

Run:

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WinUiWindowRegistryTests
```

Expected: activated windows become primary; deactivated windows do not.

- [x] **Step 5: Commit**

```powershell
git add src/XamlMcp.WinUI/Windows/WinUiWindowRegistry.cs tests/XamlMcp.WinUI.Tests/Windows/WinUiWindowRegistryTests.cs
git commit -m "fix(winui): preserve primary window on deactivation"
```

### Task 8: Prove windowed popup geometry, ownership, and live defaults

**Files:**
- Modify: `tests/WinUiTestHost/MainWindow.xaml`
- Modify: `tests/WinUiTestHost/MainWindow.xaml.cs`
- Create: `tests/XamlMcp.WinUI.Tests/Live/OwnedPopupWindowProbe.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Live/LiveWinUiInputTests.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Live/LiveWinUiMcpTests.cs`

**Interfaces:**
- Produces host nodes: `windowedPopupCombo`, `windowedPopupItem`, and `popupStatus`.
- Produces test-only Win32 probes for cursor position, `WindowFromPoint`, owner-chain traversal, process identity, and foreground root.

- [x] **Step 1: Add the popup fixture and failing live workflow**

Add to the host stack:

```xml
<TextBlock x:Name="popupStatus" Text="popup-idle" />
<ComboBox x:Name="windowedPopupCombo" SelectionChanged="WindowedPopupCombo_SelectionChanged">
    <ComboBoxItem Content="first" />
    <ComboBoxItem x:Name="windowedPopupItem" Content="popup target" />
</ComboBox>
```

Add:

```csharp
private void WindowedPopupCombo_SelectionChanged(object sender, SelectionChangedEventArgs args)
{
    _ = sender;
    _ = args;
    popupStatus.Text = windowedPopupCombo.SelectedItem is ComboBoxItem item
        ? $"selected:{item.Content}"
        : "popup-idle";
}
```

Add `using Microsoft.UI.Xaml.Controls;` to `MainWindow.xaml.cs` for `ComboBoxItem` and `SelectionChangedEventArgs`.

The live test must:

1. Raw-click `windowedPopupCombo` to open its dropdown.
2. Refresh the tree and resolve `windowedPopupItem` from the new snapshot.
3. Find the host process's visible owned popup HWND and assert its owner chain reaches the main HWND within 32 hops.
4. Put that popup in the foreground and assert the foreground root is the popup HWND.
5. Raw-move to `windowedPopupItem`.
6. Read the cursor position, assert `GetAncestor(WindowFromPoint(cursor), GA_ROOT)` equals the popup HWND, and reassert the owner chain reaches the main HWND.
7. Raw-click `windowedPopupItem` and assert `popupStatus == "selected:popup target"`.

This sequence proves the helper's actual computed point because `SendInput` moves the real cursor to it before the test calls `WindowFromPoint`.

Implement that sequence as:

```csharp
[WinUiDesktopFact]
public async Task Raw_Input_Should_Drive_An_Owned_Windowed_Popup()
{
    await using var host = await WinUiProcessFixture.StartAsync(hidden: false);
    var tree = await host.CallResultAsync("getTree", new TreeRequest());
    var snapshot = tree.GetProperty("snapshotId").GetInt64();
    var combo = new NodeRef(snapshot, RequireNodeId(tree, "windowedPopupCombo"));

    await host.CallResultAsync("input", new InputRequest
    {
        Ref = combo,
        Kind = "click",
        Mechanism = "raw",
        Observe = DisabledObservation,
    });

    JsonElement popupTree = default;
    int? popupItemId = null;
    var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
    while (DateTime.UtcNow < deadline && popupItemId is null)
    {
        popupTree = await host.CallResultAsync("getTree", new TreeRequest());
        popupItemId = TryNodeId(popupTree, "windowedPopupItem");
        if (popupItemId is null) await Task.Delay(50);
    }
    Assert.True(popupItemId.HasValue, "The windowed ComboBox popup did not enter the tree.");
    var popupSnapshot = popupTree.GetProperty("snapshotId").GetInt64();
    var popupItem = new NodeRef(popupSnapshot, popupItemId.Value);
    var popupStatus = new NodeRef(
        popupSnapshot,
        RequireNodeId(popupTree, "popupStatus"));

    host.Process.Refresh();
    var owner = host.Process.MainWindowHandle;
    var popup = OwnedPopupWindowProbe.FindVisibleOwnedPopup(host.Process.Id, owner);
    Assert.True(OwnedPopupWindowProbe.OwnerChainReaches(popup, owner));
    OwnedPopupWindowProbe.MakeForeground(popup);
    Assert.Equal(popup, OwnedPopupWindowProbe.ForegroundRoot());

    await host.CallResultAsync("input", new InputRequest
    {
        Ref = popupItem,
        Kind = "move",
        Mechanism = "raw",
        Observe = DisabledObservation,
    });
    Assert.Equal(popup, OwnedPopupWindowProbe.RootWindowFromCursor());
    Assert.True(OwnedPopupWindowProbe.OwnerChainReaches(
        OwnedPopupWindowProbe.RootWindowFromCursor(), owner));

    await host.CallResultAsync("input", new InputRequest
    {
        Ref = popupItem,
        Kind = "click",
        Mechanism = "raw",
    });
    Assert.Equal(
        "selected:popup target",
        await WaitForPropertyText(host, popupStatus, "Text", "selected:popup target"));
}
```

- [x] **Step 2: Add the Win32 live probe**

`OwnedPopupWindowProbe` uses `EnumWindows`, `GetWindowThreadProcessId`, `IsWindowVisible`, `GetWindow(GW_OWNER)`, `GetAncestor(GA_ROOT)`, `GetCursorPos`, `WindowFromPoint`, `GetForegroundWindow`, and `SetForegroundWindow`. Its public test API is:

```csharp
internal static nint FindVisibleOwnedPopup(int processId, nint owner);
internal static bool OwnerChainReaches(nint candidate, nint owner, int maxOwnerHops = 32);
internal static nint RootWindowFromCursor();
internal static nint ForegroundRoot();
internal static void MakeForeground(nint window);
```

`FindVisibleOwnedPopup` excludes the owner itself, requires the requested process ID, and returns only a top-level HWND whose bounded owner chain reaches `owner`; it throws a descriptive `InvalidOperationException` if none appears within five seconds.

Implement the probe with these bounded operations:

```csharp
internal static class OwnedPopupWindowProbe
{
    private const uint GaRoot = 2;
    private const uint GwOwner = 4;

    public static nint FindVisibleOwnedPopup(int processId, nint owner)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        do
        {
            nint result = 0;
            _ = EnumWindows((window, _) =>
            {
                _ = GetWindowThreadProcessId(window, out var candidateProcessId);
                if (window != owner
                    && candidateProcessId == (uint)processId
                    && IsWindowVisible(window)
                    && OwnerChainReaches(window, owner))
                {
                    result = window;
                    return false;
                }
                return true;
            }, 0);
            if (result != 0) return result;
            Thread.Sleep(50);
        } while (DateTime.UtcNow < deadline);
        throw new InvalidOperationException("No visible owned popup HWND appeared for the WinUI host.");
    }

    public static bool OwnerChainReaches(nint candidate, nint owner, int maxOwnerHops = 32)
    {
        var visited = new HashSet<nint>();
        var current = candidate;
        for (var hops = 0; hops <= maxOwnerHops; hops++)
        {
            if (current == 0 || !visited.Add(current)) return false;
            if (current == owner) return true;
            if (hops == maxOwnerHops) return false;
            current = GetWindow(current, GwOwner);
        }
        return false;
    }

    public static nint RootWindowFromCursor()
    {
        if (!GetCursorPos(out var point))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GetCursorPos failed.");
        return GetAncestor(WindowFromPoint(point), GaRoot);
    }

    public static nint ForegroundRoot() => GetAncestor(GetForegroundWindow(), GaRoot);

    public static void MakeForeground(nint window)
    {
        _ = SetForegroundWindow(window);
        if (!SpinWait.SpinUntil(() => ForegroundRoot() == window, TimeSpan.FromSeconds(3)))
            throw new InvalidOperationException("The owned popup HWND did not become foreground.");
    }

    private delegate bool EnumWindowsCallback(nint window, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsCallback callback, nint parameter);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(NativePoint point);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X; public int Y; }
}
```

- [x] **Step 3: Run the popup live test and verify RED**

Run:

```powershell
$env:XAMLMCP_DESKTOP_TESTS='1'
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~Raw_Input_Should_Drive_An_Owned_Windowed_Popup
```

Expected before Tasks 3-5: foreground or destination verification rejects the popup; after those tasks, all HWND and click assertions pass.

- [x] **Step 4: Strengthen existing live input and MCP-default coverage**

Keep the existing TextBox clear between key and type. Change the type payload to `"winui-input😀"` and assert the exact final text. Retain live focus rejection and foreign-overlay rejection.

In the non-desktop MCP test, make the unsupported routed request explicit:

```csharp
["kind"] = "key", ["key"] = "Enter", ["mechanism"] = "routed", ["settleMs"] = 0,
```

In `Real_Mcp_Client_Should_Send_Guarded_Raw_Input`, omit `mechanism`:

```csharp
var input = await CallText(client, "input", Ref(snapshotId, increment, new()
{
    ["kind"] = "click",
    ["settleMs"] = 0,
}));
Assert.Contains("\"mechanism\":\"raw\"", input.Replace(" ", ""), StringComparison.Ordinal);
```

- [x] **Step 5: Run all live input gates**

Run:

```powershell
$env:XAMLMCP_DESKTOP_TESTS='1'
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter "FullyQualifiedName~LiveWinUiInputTests|FullyQualifiedName~Real_Mcp_Client_Should_Send_Guarded_Raw_Input"
```

Expected: five input kinds, supplementary text, composite focus policy, owned popup foreground/destination/click, foreign overlay rejection, and omitted WinUI mechanism all pass live.

- [x] **Step 6: Commit the live proof**

```powershell
git add tests/WinUiTestHost/MainWindow.xaml tests/WinUiTestHost/MainWindow.xaml.cs tests/XamlMcp.WinUI.Tests/Live/OwnedPopupWindowProbe.cs tests/XamlMcp.WinUI.Tests/Live/LiveWinUiInputTests.cs tests/XamlMcp.WinUI.Tests/Live/LiveWinUiMcpTests.cs
git diff --cached --check
git commit -m "test(winui): prove owned popup raw input"
```

### Task 9: Update the capability ledger and run final verification

**Files:**
- Modify: `docs/specs/2026-07-19-m10-contract-ledger.md`
- Modify: `docs/superpowers/plans/2026-07-20-winui-input-compatibility-corrections.md`

**Interfaces:**
- Documents: `input-routed` as independent from `input-raw`.
- Records: final focused, live, build, and pack evidence.

- [x] **Step 1: Update the contract ledger**

Add `input-routed` to the capability-key inventory and add this rule:

```markdown
| `input-routed` | True when the agent accepts `mechanism="routed"`; independent of `input-raw` | WPF/Avalonia true; WinUI/MAUI Windows false; MAUI Android true | Additive protocol-v1 capability | The MCP tool defaults to routed when true and raw otherwise; explicit mechanisms win | Endpoint capability tests plus MCP forwarding tests |
```

Do not edit the dirty M19 plan, Android evidence, catalog findings, README, or feature matrix in this remediation commit.

- [x] **Step 2: Run focused automated suites**

Run:

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0
```

Expected: every command exits 0 with no failed tests.

- [x] **Step 3: Run build and packaging gates project by project**

Run:

```powershell
dotnet build XamlMcp.slnx -c Release -m:1
dotnet pack src/XamlMcp.Windows.Input/XamlMcp.Windows.Input.csproj -c Release
dotnet pack src/XamlMcp.WinUI/XamlMcp.WinUI.csproj -c Release
dotnet pack src/XamlMcp.Maui/XamlMcp.Maui.csproj -c Release
```

Expected: build and all three packs exit 0. Project-by-project packing avoids the repository's known multi-project pack limitation.

- [x] **Step 4: Re-run the interactive live gate**

Run:

```powershell
$env:XAMLMCP_DESKTOP_TESTS='1'
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter "FullyQualifiedName~LiveWinUiInputTests|FullyQualifiedName~LiveWinUiMcpTests"
```

Expected: all live input and MCP tests pass on an interactive desktop.

- [x] **Step 5: Audit scope and mark the plan complete**

Run:

```powershell
git diff --check
git status --short
git log --oneline -12
```

Confirm the implementation commits cover: routed capability selection, both HWND guards, linked helper extraction before focus hardening, extended keys, surrogate ordering, folded planner assertions, activation order, popup coordinate/owner evidence, and rejection gates. Confirm no M19 catalog, ADB cache, Android lifecycle, or Android action hunk appears in any remediation commit. Mark each completed checkbox in this plan.

- [x] **Step 6: Commit the ledger and execution record**

```powershell
git add docs/specs/2026-07-19-m10-contract-ledger.md docs/superpowers/plans/2026-07-20-winui-input-compatibility-corrections.md
git diff --cached --check
git commit -m "docs(input): record WinUI compatibility verification"
```

## Execution Record

Final verification ran on 2026-07-20 from corrected implementation HEAD `a3263b0`. The follow-up
commit made the sample gallery's routed rejection explicit after the initial Task 9 WinUI suite
correctly exposed the omitted mechanism. Independent re-review reported specification PASS and
quality PASS, with only the existing low-severity `GetCursorPos` diagnostic concern retained below.

Focused automated suites:

| Command | Result |
|---|---|
| `dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj` | 491 passed, 2 skipped, 0 failed; 493 total |
| `dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj` | 130 passed, 1 skipped, 0 failed; 131 total |
| `dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj` | 130 passed, 6 skipped, 0 failed; 136 total |
| `dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0` | 185 passed, 11 skipped, 0 failed; 196 total |
| `dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -f net10.0-windows10.0.26100.0` | 12 passed, 0 skipped, 0 failed; 12 total |

Build, packaging, and live gates:

| Command | Result |
|---|---|
| `dotnet build XamlMcp.slnx -c Release -m:1` | Exit 0; 0 warnings, 0 errors |
| `dotnet pack src/XamlMcp.Windows.Input/XamlMcp.Windows.Input.csproj -c Release` | Exit 0; created `XamlMcp.Windows.Input.0.1.0-dev.nupkg` |
| `dotnet pack src/XamlMcp.WinUI/XamlMcp.WinUI.csproj -c Release` | Exit 0; created `XamlMcp.WinUI.0.1.0-dev.nupkg` |
| `dotnet pack src/XamlMcp.Maui/XamlMcp.Maui.csproj -c Release` | Exit 0; created `XamlMcp.Maui.0.1.0-dev.nupkg` |
| `$env:XAMLMCP_DESKTOP_TESTS='1'; dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter "FullyQualifiedName~LiveWinUiInputTests\|FullyQualifiedName~LiveWinUiMcpTests"` | 5 passed, 0 skipped, 0 failed |

The live gate left no matching `WinUiTestHost`, `WinUiSampleApp`, `XamlMcp.Server`, `testhost`, or
`dotnet` process from this worktree. `git diff --check` passed. The remediation history is ordered
as `4f089bb`, `1c2dc1c`, `e3d2e56`, `f00b09b`, `89f8779`, `5b69828`, `fe5dcda`, `010803e`, and
`a3263b0`, covering routed capability/default selection, both HWND guards, linked helper extraction
before focus hardening, extended keys, surrogate ordering, folded planner assertions, activation
order, popup coordinate/owner evidence, and explicit rejection gates. The remediation range has no
M19 catalog, ADB cache, Android lifecycle, or Android action path.

Final branch review follow-up:

- The sender now receives an opaque registered-window predicate from each Windows XAML registry.
  It rejects a non-target registered HWND both as the candidate and at any earlier owner-chain hop,
  for the foreground and destination guards. Regression tests cover a registered secondary window
  natively owned by the target and an intermediate registered owner.
- The ownership suite now proves that exactly 32 owner hops are accepted while 33 are rejected.
- The Task 4 report now records that exact-focus was characterized in the pre-extraction MAUI
  baseline, no retained positive post-refactor unit case existed, and later Task 5/live evidence
  covers focus behavior. The popup probe captures `GetCursorPos` failures with
  `SetLastError = true`.
- Production summaries describe the guarded registered-window/owned-popup behavior.

The deterministic follow-up suites, Release solution build, and all three packs passed except for
one WPF transient-popup journal timing assertion. That same assertion reproduced from a detached,
unchanged `bfc156e` worktree, while the earlier Task 9 run at `bfc156e` passed it, establishing a
pre-existing environment-sensitive race outside this WinUI input change. The interactive follow-up
gate is **blocked, not passed**: diagnostics identified Windows `LockApp` as the foreign foreground
process on the locked desktop, so the guarded sender correctly refused injection. The live gate
must be rerun on an unlocked interactive desktop before final completion is claimed.
