# M11 — XamlMcp.Driver Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship the out-of-process native-dialog and window driver (`dialog-wait`, `dialog-act`, `window-list`, `window-act`) as designed in [2026-07-17-xamlmcp-driver-design.md](../specs/2026-07-17-xamlmcp-driver-design.md), gated behind `--enable-driver`.

**Architecture:** A new `XamlMcp.Driver` library (`net10.0-windows`, FlaUI.UIA3 for UIA only) holds Win32 enumeration, dialog matching, UIA adapters, and preflight; `XamlMcp.Server` multi-targets `net10.0;net10.0-windows` and reaches the driver only through an `IDriverHost` seam whose base-TFM implementation is a null host. Zero pipe-protocol changes: everything keys off the discovery file's pid + process start time.

**Tech Stack:** net10.0-windows, FlaUI.UIA3 5.0.0 (MIT), Win32 P/Invoke (user32/kernel32/advapi32), ModelContextProtocol SDK (existing).

**As-built note (M23):** the `stale-dialog`/`unsupported-dialog` slug vocabulary below (and the
string-returning `IDriverHost` shape further down) is what M11 shipped. M23 (findings 49/52, D6/D7
in the driver design doc's amendment) renamed `stale-dialog` to `stale-ref`/`not-attached`,
renamed the non-adapter uses of `unsupported-dialog` to `unsupported-action`/`act-failed`, and
switched `IDriverHost` to typed Contracts records serialized once in `DriverTools.Call`. This
document is left as a historical record of the original implementation steps.

## Global Constraints

- Zero pipe-protocol changes: no new agent RPCs, no capability flags on the agent, no DTO changes in `XamlMcp.Protocol` (design §Zero protocol changes).
- No synthesized keyboard or pointer input. UIA patterns remain primary; native file-name edits
  receive one targeted `EN_CHANGE` notification after `ValuePattern.SetValue` so the common dialog
  commits the absolute path.
- Driver tools exist only with `--enable-driver` AND on Windows; default state is off, and tests assert the tools' absence in the default state (design §Tool surface, §Testing).
- Driver never touches windows outside the attached process; every act revalidates HWND → pid → process start time (design §dialog-wait).
- `dialog-wait` results carry structure only — never control values, never password controls, never file-list item names (design §dialog-wait; spike F9).
- All selectors are AutomationId/ClassName/ControlType — never localized text (spike, locale-independence argument). AutomationId is never used alone (spike F4 caveat).
- UIA property reads must use graceful defaults (`Properties.X.ValueOrDefault`) — convenience accessors throw `PropertyNotSupportedException` on some Avalonia elements (spike F9).
- Nothing FlaUI-shaped in the driver's public API (design §Packaging).
- Error slugs are MCP-layer strings (`McpException`), following the server's existing `"invalid-query: …"` convention: `driver-unavailable`, `non-interactive-session`, `different-session`, `integrity-level-blocked`, `stale-dialog`, `unsupported-dialog`, `path-not-allowed`, `ambiguous-target`, `no-dialog`, `driver-busy`.
- Doc comments: single-line summaries; rationale only as compact `//` comments (repo convention).
- No AI attribution in commits.
- **Recorded deviation:** the spike matrix's Win10 and second-locale cells are still USER ACTIONs. Implementation proceeds on the user's explicit instruction (2026-07-18); both cells stay open validation items in the spike findings doc and do not block this plan. Selector design is locale-independent by construction.

## File Structure

```
src/XamlMcp.Driver/                        (new, net10.0-windows)
  XamlMcp.Driver.csproj
  Win32/NativeMethods.cs                   P/Invoke: EnumWindows, GetWindow, IsWindowVisible, GetClassNameW, GetWindowThreadProcessId, OpenProcess, ProcessIdToSessionId, OpenInputDesktop, GetTokenInformation
  Win32/WindowEnumerator.cs                IWindowEnumerator impl over NativeMethods
  IWindowEnumerator.cs                     abstraction for tests
  TopLevelWindow.cs                        readonly record struct (Hwnd, ClassName, IsVisible, Owner)
  DialogMatcher.cs                         pure baseline-delta + visibility + ownership logic
  Uia/IUiaSurface.cs + IUiaNode.cs         thin UIA abstraction (no FlaUI types)
  Uia/FlaUiSurface.cs                      FlaUI.UIA3 implementation
  Adapters/DialogAdapter.cs                base + DialogKind enum + DialogDescription DTOs
  Adapters/FileDialogAdapter.cs            selectors from spike F4/F5
  Adapters/MessageBoxAdapter.cs            selectors from spike F6
  Preflight/DriverPreflight.cs             session/desktop/integrity checks + typed results
  DriverOptions.cs                         file roots, timeouts
  DriverService.cs                         refs, generations, waits, acts, window ops, named mutex
  DriverException.cs                       (Slug, Message)
src/XamlMcp.Server/
  XamlMcp.Server.csproj                    multi-target net10.0;net10.0-windows; conditional ProjectReference
  IDriverHost.cs                           seam interface + NullDriverHost
  DriverHostFactory.cs                     #if WINDOWS returns WindowsDriverHost else NullDriverHost
  WindowsDriverHost.cs                     (compiled only on net10.0-windows) wraps DriverService
  Tools/DriverTools.cs                     MCP tools dialog-wait/dialog-act/window-list/window-act
  Program.cs                               --enable-driver / --driver-file-roots parsing, conditional tool registration
  Tools/InteractionTools.cs                NoteBaseline() before each mutating forward
  AgentSession.cs                          OnAttached/OnDetached driver notifications
tests/XamlMcp.Tests/Driver/
  DialogMatcherTests.cs
  FileDialogAdapterTests.cs + MessageBoxAdapterTests.cs (FakeUiaNode)
  PathRootsTests.cs
  PreflightTests.cs
  DriverRefLifecycleTests.cs
  DriverToolsGatingTests.cs                default-off assertions
tests/XamlMcp.Tests/Desktop/
  DriverLiveTests.cs                       [Trait("Category","Desktop")], excluded by default
tests/TestHost/MainWindow.axaml(.cs)       new "Open Save Dialog" button (SaveFilePickerAsync)
```

Execution model: **mixed** — `[inline]` for the TFM seam, UIA surface, DriverService, and server integration (real unknowns); `[subagent]` for scaffolding, adapters, and live-test wiring (well-specified by the spike).

---

### Task 1 [inline]: TFM seam verification gate (design §Packaging — MUST precede feature code)

**Files:**
- Modify: `src/XamlMcp.Server/XamlMcp.Server.csproj`

**Interfaces:** Produces the multi-target server every later task builds on; no code changes.

- [ ] **Step 1: Multi-target the server**

```xml
<TargetFrameworks>net10.0;net10.0-windows</TargetFrameworks>
```
(replacing `<TargetFramework>`), leaving everything else untouched.

- [ ] **Step 2: Prove pack + tool install works**

Run: `dotnet pack src/XamlMcp.Server -c Release -o artifacts/tfm-gate` then
`dotnet tool install --global --add-source artifacts/tfm-gate XamlMcp.Server` (uninstall first if present) and `xamlmcp` starts (responds on stdio; Ctrl-C).
Then inspect the package: `tar -tf artifacts/tfm-gate/*.nupkg | grep tools/` must list BOTH `tools/net10.0/any/` and `tools/net10.0-windows/any/` payloads.

- [x] **Step 3: Record the verdict**

**TFM gate: FAIL (2026-07-18).** `NETSDK1146` on the `net10.0-windows` inner pack; .NET 10
RID-specific tool packaging does not lift the restriction (Learn:
`dotnet/core/tools/rid-specific-tools`); FlaUI on plain net10.0 resolves only via NU1701
net4x fallback (rejected). Design §Packaging amended to the fallback: single-TFM server +
`XamlMcp.Driver.Contracts` (net10.0) seam + driver packed as content under
`tools/net10.0/any/driver/`, loaded via `AssemblyLoadContext.Default` on Windows.
Server csproj reverted to `<TargetFramework>net10.0</TargetFramework>`. Tasks 2 and 6
below are executed per the amended design: T2 additionally creates
`src/XamlMcp.Driver.Contracts` (IDriverHost + result records + DriverException move
there; DriverService implements IDriverHost directly in T5) and the dedicated
`tests/XamlMcp.Driver.Tests` (net10.0-windows) project; T6's factory loads the driver
assembly from `<server-dir>/driver/` instead of using a windows TFM, and the server
csproj packs the driver's publish output into `tools/net10.0/any/driver/`.

- [x] **Step 4: Full suite both lines, commit** (gate outcome + design amendment + plan update)

### Task 2 [subagent]: Driver scaffold, Win32 enumeration, DialogMatcher

**Files:**
- Create: `src/XamlMcp.Driver/XamlMcp.Driver.csproj`, `Win32/NativeMethods.cs`, `Win32/WindowEnumerator.cs`, `IWindowEnumerator.cs`, `TopLevelWindow.cs`, `DialogMatcher.cs`
- Test: `tests/XamlMcp.Tests/Driver/DialogMatcherTests.cs`
- Modify: `XamlMcp.slnx` (add project), `tests/XamlMcp.Tests/XamlMcp.Tests.csproj` (reference Driver; tests already target net10.0 — reference is `Condition="'$(OS)'=='Windows_NT'"`-free because tests run net10.0 on Windows only in this repo; keep unconditional)

**Interfaces:**
- Produces:
```csharp
public readonly record struct TopLevelWindow(nint Hwnd, string ClassName, bool IsVisible, nint Owner);
public interface IWindowEnumerator
{
    IReadOnlyList<TopLevelWindow> EnumerateTopLevel(int pid);  // all top-level HWNDs of pid
    bool IsWindowAlive(nint hwnd);                             // IsWindow && still this pid
}
public static class DialogMatcher
{
    // New, visible windows whose GW_OWNER chain reaches a baseline window.
    public static IReadOnlyList<TopLevelWindow> FindNewOwnedDialogs(
        IReadOnlyList<TopLevelWindow> baseline, IReadOnlyList<TopLevelWindow> current);
}
```

- [x] **Step 1: Write failing DialogMatcher tests** (pure logic, no Win32)

```csharp
public class DialogMatcherTests
{
    private static TopLevelWindow W(nint hwnd, string cls, bool visible, nint owner)
        => new(hwnd, cls, visible, owner);

    [Fact]
    public void A_New_Visible_Owned_Window_Should_Match()
    {
        var app = W(100, "Avalonia-abc", true, 0);
        var dialog = W(200, "#32770", true, 100);
        var found = DialogMatcher.FindNewOwnedDialogs([app], [app, dialog]);
        Assert.Equal(200, Assert.Single(found).Hwnd);
    }

    [Fact]
    public void Invisible_Helper_Windows_Should_Not_Match()
    {
        // Spike F3: IME/MSCTFIME/tooltips etc. appear in the delta but are invisible.
        var app = W(100, "Avalonia-abc", true, 0);
        var ime = W(300, "IME", false, 100);
        Assert.Empty(DialogMatcher.FindNewOwnedDialogs([app], [app, ime]));
    }

    [Fact]
    public void A_Window_Owned_By_The_Dialog_Should_Match_Through_The_Chain()
    {
        var app = W(100, "A", true, 0);
        var dialog = W(200, "#32770", true, 100);
        var comboPopup = W(300, "ComboLBox", true, 200);
        var found = DialogMatcher.FindNewOwnedDialogs([app], [app, dialog, comboPopup]);
        Assert.Contains(found, w => w.Hwnd == 200);
    }

    [Fact]
    public void An_Unowned_New_Window_Should_Not_Match()
    {
        var app = W(100, "A", true, 0);
        var stray = W(400, "#32770", true, 0);
        Assert.Empty(DialogMatcher.FindNewOwnedDialogs([app], [app, stray]));
    }

    [Fact]
    public void Baseline_Windows_Should_Never_Match()
    {
        var app = W(100, "A", true, 0);
        var old = W(200, "#32770", true, 100);
        Assert.Empty(DialogMatcher.FindNewOwnedDialogs([app, old], [app, old]));
    }
}
```

- [x] **Step 2: Run, verify FAIL** (`dotnet test --filter FullyQualifiedName~DialogMatcherTests`)

- [x] **Step 3: Implement**

Driver csproj: `<TargetFramework>net10.0-windows</TargetFramework>`, `<AllowUnsafeBlocks>false`, PackageReference FlaUI.UIA3 5.0.0 (added here so Task 3 needs no csproj edit). `DialogMatcher.FindNewOwnedDialogs`: build `HashSet<nint>` of baseline hwnds; result = current windows not in baseline, `IsVisible`, whose owner chain (follow `Owner` through the `current` list, cycle-capped at 16 hops) reaches a baseline hwnd. `NativeMethods`: `[LibraryImport]` for EnumWindows, GetWindowThreadProcessId, GetWindow(GW_OWNER=4), IsWindowVisible, IsWindow, GetClassNameW. `WindowEnumerator` composes them.

**Deviation found during implementation:** `<AllowUnsafeBlocks>false` does not compile —
`[LibraryImport]`-generated marshalling requires unsafe code (`SYSLIB1062`), confirmed by
building with the flag false first (5 `CS0227` errors from the generated
`LibraryImports.g.cs`). Set to `true` instead; this is inherent to the source generator, not a
signature choice, so there is no `false`-compatible alternative that still uses `[LibraryImport]`.

Executed per the Task 1 verdict amendment: scaffold split across three new projects instead of
the plan's original single-project/single-test-folder shape —
`src/XamlMcp.Driver.Contracts` (net10.0, zero deps: `DriverException`, the `DriverResults.cs`
record set, `IDriverHost`), `src/XamlMcp.Driver` (net10.0-windows: `TopLevelWindow`,
`IWindowEnumerator`, `DialogMatcher`, `Win32/NativeMethods.cs`, `Win32/WindowEnumerator.cs`), and
`tests/XamlMcp.Driver.Tests` (net10.0-windows, xunit only) holding `DialogMatcherTests`.

- [x] **Step 4: Run tests → PASS; full build; commit**
`git commit -m "feat(driver): scaffold, Win32 top-level enumeration, baseline-delta dialog matcher (M11 T2)"`
Commit `c96b419`.

### Task 3 [inline]: IUiaSurface + FlaUI implementation

**Files:**
- Create: `src/XamlMcp.Driver/Uia/IUiaSurface.cs`, `Uia/IUiaNode.cs`, `Uia/FlaUiSurface.cs`

**Interfaces:**
- Produces:
```csharp
public interface IUiaSurface : IDisposable
{
    IUiaNode? FromHwnd(nint hwnd);   // null when the HWND no longer resolves
}
public interface IUiaNode
{
    string ControlType { get; }       // UIA control type name, e.g. "Button", "Edit"
    string? AutomationId { get; }     // graceful null (spike F9)
    string? ClassName { get; }        // graceful null
    bool IsPassword { get; }
    bool SupportsInvoke { get; }
    bool SupportsValue { get; }
    bool SupportsWindowPattern { get; }
    IReadOnlyList<IUiaNode> Children { get; }                      // direct children only
    IUiaNode? FindDescendant(string controlType, string? className, string? automationId, int maxDepth);
    void Invoke();
    void SetValue(string value);
}
```

- [ ] **Step 1: Define the interfaces** exactly as above (no test yet — the fake in Task 4 is the consumer that proves the shape).
- [ ] **Step 2: Implement `FlaUiSurface`** — `UIA3Automation`, `automation.FromHandle(hwnd)`; every property via `FrameworkAutomationElement.Get*`/`Properties.X.ValueOrDefault(null)`; `IsPassword` via `Properties.IsPassword.ValueOrDefault(false)`; patterns via `Patterns.Invoke.IsSupported` etc. `FindDescendant` walks `FindAllChildren` breadth-first honoring `maxDepth` (FlaUI condition factories used internally only).
- [ ] **Step 3: Build (both server TFMs), commit** — `git commit -m "feat(driver): IUiaSurface abstraction + FlaUI.UIA3 implementation (M11 T3)"`. No unit tests for the FlaUI class itself (thin wrapper; exercised by the Desktop-category live tests in Task 7 — same rationale as the repo's Compat shim live coverage).

### Task 4 [subagent]: Dialog adapters + bounded structure description

**Files:**
- Create: `src/XamlMcp.Driver/Adapters/DialogAdapter.cs`, `Adapters/FileDialogAdapter.cs`, `Adapters/MessageBoxAdapter.cs`
- Test: `tests/XamlMcp.Tests/Driver/DialogAdapterTests.cs` (with `FakeUiaNode`)

**Interfaces:**
- Consumes: `IUiaNode` (Task 3).
- Produces:
```csharp
public enum DialogKind { FileDialog, MessageBox, Unsupported }
public sealed record DialogButton(string AutomationId, string ControlType);
public sealed record DialogDescription(   // structure only — never values (design §dialog-wait)
    DialogKind Kind, IReadOnlyList<DialogButton> Buttons, bool HasFileNameEdit, int DescribedControls, bool Truncated);
public static class DialogAdapters
{
    public static DialogDescription Describe(IUiaNode dialog);       // classify + bounded structure (cap: 40 controls)
    public static void SetFileName(IUiaNode dialog, string path);    // spike F4 selectors; DriverException("unsupported-dialog") when no edit
    public static void InvokeButton(IUiaNode dialog, string automationId);  // direct child Button by aid; "ambiguous-target" when several, "unsupported-dialog" when none
    public static void Accept(IUiaNode dialog);                      // InvokeButton "1"
    public static void Cancel(IUiaNode dialog);                      // InvokeButton "2"
}
```

- [x] **Step 1: Failing tests with a `FakeUiaNode`** (settable ControlType/ClassName/AutomationId/children; records `Invoked`/`SetValues`). Cover: (a) item-dialog shape — edit `aid='1001'` inside `FileNameControlHost` found by ControlType=Edit+ClassName=Edit, not by aid alone (a decoy ToolBar with `aid='1001'` present, per spike F4 caveat, must not be picked); (b) classic shape `aid='1148'`; (c) accept/cancel = *direct child* Buttons aid 1/2 (a nested ListItem with aid '1' must not match, F4 caveat); (d) msgbox Yes=6/No=7/Cancel=2 via `InvokeButton`; (e) no file-name edit → `DialogKind.MessageBox` when direct-child buttons exist, else `Unsupported`; (f) `Describe` never includes a password control and never reads `Name` off list items (FakeUiaNode throws on Name access to prove it isn't called); (g) two direct-child buttons with the same aid → `DriverException("ambiguous-target")`; (h) structure list capped at 40 with `Truncated=true`.

**Deviation:** `IUiaNode` has no `Name` property at all (see Task 3), so (f) is satisfied instead
by proving `Describe` never reads `ClassName` off arbitrary siblings — `FakeUiaNode` throws on
`ClassName` access when `ThrowOnClassNameAccess=true`, set on a `ListItem` sibling of the password
control. Tests live in `tests/XamlMcp.Driver.Tests/DialogAdapterTests.cs` (not
`tests/XamlMcp.Tests/Driver/`) with `FakeUiaNode` in its own file, per the amended T2/T3 project
split (Task 1 Step 3 verdict).
- [x] **Step 2: Run → FAIL.** (compile error: `DialogAdapters` did not exist)
- [x] **Step 3: Implement** per the spike's Draft v1 selector table (findings §Draft v1 adapter selectors) — file-name edit: `FindDescendant("Edit", className: "Edit", automationId: null, maxDepth: 4)` then filter by aid ∈ {"1001","1148"}; buttons: `Children.Where(c => c.ControlType == "Button")`. Implemented as a single `DialogAdapters` static class in `src/XamlMcp.Driver/Adapters/DialogAdapters.cs` (the plan's `DialogAdapter.cs`/`FileDialogAdapter.cs`/`MessageBoxAdapter.cs` split collapsed to one file matching the Interfaces block).
- [x] **Step 4: Run → PASS; commit** — `git commit -m "feat(driver): file-dialog and message-box adapters with bounded structure description (M11 T4)"`

### Task 5 [inline]: DriverService — refs, waits, acts, preflight, path roots, windows

**Files:**
- Create: `src/XamlMcp.Driver/DriverService.cs`, `DriverOptions.cs`, `DriverException.cs`, `Preflight/DriverPreflight.cs`
- Test: `tests/XamlMcp.Tests/Driver/PathRootsTests.cs`, `PreflightTests.cs`, `DriverRefLifecycleTests.cs`

**Interfaces:**
- Consumes: `IWindowEnumerator`, `DialogMatcher` (T2); `IUiaSurface` (T3); `DialogAdapters` (T4).
- Produces:
```csharp
public sealed record DriverOptions(IReadOnlyList<string> FileRoots, TimeSpan DefaultWait, TimeSpan MaxWait);
public sealed class DriverException(string Slug, string Message) : Exception;
public interface IDriverPreflight { string? Check(int targetPid); }   // null = pass, else slug
public sealed class DriverService : IDisposable
{
    public DriverService(IWindowEnumerator windows, IUiaSurface uia, IDriverPreflight preflight, DriverOptions options);
    public void OnAttached(int pid, DateTime processStartedUtc);   // increments generation, holds process handle
    public void OnDetached();
    public void NoteBaseline();                                    // snapshot top-level HWNDs
    public DialogWaitResult DialogWait(TimeSpan? timeout, CancellationToken ct);
    public DialogActResult DialogAct(string dialogRef, string action, string? path, string? automationId);
    public IReadOnlyList<WindowInfo> WindowList();
    public WindowActResult WindowAct(string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm);
}
public sealed record DialogWaitResult(string DialogRef, DialogDescription Description);
public sealed record DialogActResult(string State);               // "closed" | "still-open"
public sealed record WindowInfo(string WindowRef, string Title, string State, int X, int Y, int Width, int Height, bool CanMove, bool CanResize);
public sealed record WindowActResult(string State, int X, int Y, int Width, int Height);
```

- [ ] **Step 1: Failing unit tests** (fake enumerator/surface/preflight):
  - Path roots: `set-file-name` under a configured root passes; `C:\Windows\evil.txt` against default root (user profile) → `DriverException("path-not-allowed")`; relative paths and `..` segments rejected (resolve via `Path.GetFullPath` before the prefix check, ordinal-ignore-case, root must end at a directory boundary — `C:\Users\user-evil` must NOT pass a `C:\Users\user` root).
  - Ref lifecycle: `DialogWait` returns ref → `OnDetached()` → `DialogAct` with the old ref → `stale-dialog`; new `OnAttached` (generation bump) → old ref → `stale-dialog`; dialog HWND dies (fake `IsWindowAlive` false) → `stale-dialog`.
  - Preflight: fake returning `"different-session"` → `DialogWait` throws that slug before any enumeration (fake enumerator asserts it was never called).
  - `DialogWait` with no dialog and a 50 ms timeout (test-tuned) → `DriverException("no-dialog")`; timeout is clamped to `MaxWait`.
- [ ] **Step 2: Run → FAIL.**
- [ ] **Step 3: Implement.** Refs: `d<generation>-<hwnd>` opaque strings; generation int incremented on attach/detach. Revalidation on every act: parse ref → generation match → `IsWindowAlive(hwnd)` → preflight. Waits: poll `EnumerateTopLevel` + `DialogMatcher.FindNewOwnedDialogs` vs the last `NoteBaseline` snapshot every 200 ms. Serialization: `new Mutex(false, @"Local\xamlmcp-driver")` held for each mutating act (wait ≤ 2 s → `driver-busy`). `WindowsDriverPreflight` (in `Preflight/`): `ProcessIdToSessionId` both pids equal → else `different-session`; `OpenInputDesktop(0, false, DESKTOP_READOBJECTS)` non-null → else `non-interactive-session`; target token integrity (`OpenProcess` `PROCESS_QUERY_LIMITED_INFORMATION` → `OpenProcessToken` → `TokenIntegrityLevel`) ≤ ours → else `integrity-level-blocked`. Window ops: `WindowInfo` from Win32 (`GetWindowRect`, `GetWindowTextW`) + UIA `WindowPattern`/`TransformPattern` support flags; `activate` via `WindowPattern.SetFocus`-equivalent on the UIA node — **no SendInput**; `move`/`resize` via UIA `TransformPattern`; work-area validation via `SystemParametersInfo(SPI_GETWORKAREA)`; post-verify by re-reading bounds; `close` requires `confirm:true` (else `DriverException("confirmation-required")`) and reports `"closed"` / `"target-exited"` / `"confirmation-dialog-opened"` (a new owned dialog appeared within 500 ms).
- [ ] **Step 4: Run → PASS; both-line suites; commit** — `git commit -m "feat(driver): DriverService - generation-scoped refs, waits, acts, preflight, path roots, window ops (M11 T5)"`

### Task 6 [inline]: Server integration — seam, options, MCP tools, baseline hook

**Files:**
- Create: `src/XamlMcp.Server/IDriverHost.cs` (interface + `NullDriverHost`), `DriverHostFactory.cs`, `WindowsDriverHost.cs` (`#if WINDOWS`... actually: included via `<Compile Condition>` for net10.0-windows only), `Tools/DriverTools.cs`
- Modify: `src/XamlMcp.Server/XamlMcp.Server.csproj` (conditional `<ProjectReference>` to Driver for `net10.0-windows`), `Program.cs`, `Tools/InteractionTools.cs`, `AgentSession.cs`
- Test: `tests/XamlMcp.Tests/Driver/DriverToolsGatingTests.cs`, additions to `tests/XamlMcp.Tests/Mcp/ToolContractTests.cs`

**Interfaces:**
- Consumes: `DriverService` etc. (T5) — only from `WindowsDriverHost`.
- Produces:
```csharp
public interface IDriverHost
{
    bool Enabled { get; }
    void OnAttached(int pid, DateTime processStartedUtc);
    void OnDetached();
    void NoteBaseline();
    string DialogWait(int? timeoutMs, CancellationToken ct);     // JSON result or throws McpException("<slug>: …")
    string DialogAct(string dialogRef, string action, string? path, string? automationId);
    string WindowList();
    string WindowAct(string windowRef, string action, int? x, int? y, int? width, int? height, bool confirm);
}
public sealed class NullDriverHost : IDriverHost   // Enabled=false; every method throws McpException("driver-unavailable: …")
public static class DriverHostFactory { public static IDriverHost Create(bool enabled, IReadOnlyList<string> fileRoots); }
```

- [ ] **Step 1: Failing gating tests.** (a) Server built with default args → MCP `tools/list` contains NO `dialog-wait`/`dialog-act`/`window-list`/`window-act` (extend the existing ToolContractTests tool-name pin — the exact-list assertion must keep passing driver-off). (b) With `--enable-driver` on a non-Windows-TFM host the factory returns `NullDriverHost` and tool calls surface `driver-unavailable`. (c) `--driver-file-roots` parsing: missing → default user profile; multiple roots split on `;`.
- [ ] **Step 2: Run → FAIL.**
- [ ] **Step 3: Implement.** `Program.cs`: parse `--enable-driver` and `--driver-file-roots`; register `DriverTools` with the MCP builder ONLY when `driverHost.Enabled` (`.WithTools<DriverTools>()` conditional — tools statically advertised when enabled, per design §Capabilities). `DriverHostFactory` on net10.0-windows constructs `WindowsDriverHost` (wraps `DriverService` + `FlaUiSurface` + `WindowEnumerator` + `WindowsDriverPreflight`); base TFM file compiles `Create` returning `NullDriverHost` always (two factory files selected by `<Compile Include/Remove Condition="'$(TargetFramework)'...">`). `AgentSession`: call `driverHost.OnAttached(instance.Pid, instance.ProcessStartedUtc)` after successful attach, `OnDetached` on detach/dispose. `InteractionTools`: ctor gains `IDriverHost`; first line of `SetProp`/`PseudoClass`/`Input`/`Action`: `_driver.NoteBaseline();` (no-op when disabled — `NullDriverHost.NoteBaseline()` returns, does not throw). `DriverTools` `[Description]`s teach the choreography verbatim from design §canonical choreography (outcome-indeterminate → dialog-wait → dialog-act), mark `accept` and `close` destructive, and state the elevated/UAC and locale caveats.
- [ ] **Step 4: Run → PASS; both-line suites; commit** — `git commit -m "feat(server): IDriverHost seam, --enable-driver gating, driver MCP tools, mutation baseline hook (M11 T6)"`

### Task 7 [subagent]: TestHost dialog button + opt-in live desktop tests

**Files:**
- Modify: `tests/TestHost/MainWindow.axaml` + code-behind (add `<Button Name="OpenSaveDialogButton" Content="Save As…"/>` whose click handler runs `var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = "xamlmcp-live.txt" }); if (file is not null) await File.WriteAllTextAsync(file.Path.LocalPath, "driver-live");`)
- Create: `tests/XamlMcp.Tests/Desktop/DriverLiveTests.cs` with `[Trait("Category","Desktop")]`
- Modify: `tests/XamlMcp.Tests/XamlMcp.Tests.csproj` — nothing; exclusion is by filter convention: document `dotnet test --filter "Category!=Desktop"` is the default? NO — repo default `dotnet test` must stay green without a desktop; use `[Fact(Skip=…)]`-free approach: the test class self-skips via `Assert.Skip` (xunit v3 dynamic skip) when `Environment.UserInteractive` is false OR env `XAMLMCP_DESKTOP_TESTS!=1`; a skipped desktop test reports as skipped, never as pass (design §Testing).

**Interfaces:** Consumes the full stack end-to-end: MCP server process with `--enable-driver`, TestHost with agent attached.

- [ ] **Step 1: Failing-by-construction live test** (runs only with `XAMLMCP_DESKTOP_TESTS=1`): launch TestHost (existing live-test harness + `TempDiscoveryDirectory`), start server with `--enable-driver`, attach, `search` for `OpenSaveDialogButton`, `action invoke` it (RPC completes or `outcome-indeterminate` — assert either, per spike F7), `dialog-wait` → ref, `dialog-act set-file-name` to `<temp-root>\xamlmcp-live.txt` (temp root passed via `--driver-file-roots`), `dialog-act accept`, poll ≤5 s for the file to exist with content `driver-live`. Also: `dialog-act` with a path outside the root → `path-not-allowed`.
- [ ] **Step 2: Run WITH the env var on this interactive machine → PASS. Run default `dotnet test` → the class reports skipped, suite green.**
- [ ] **Step 3: Commit** — `git commit -m "test(driver): TestHost save-dialog button + opt-in desktop live choreography test (M11 T7)"`

### Task 8 [inline]: Milestone gates

- [ ] `dotnet test` + `dotnet test -p:AvaloniaTestVersion=12.1.0` green; desktop suite green with `XAMLMCP_DESKTOP_TESTS=1` on this machine.
- [ ] **verify gate:** real end-to-end against DedupAI — relaunch instrumented DedupAI, `--enable-driver` server, drive New Scan → Add folder → `dialog-wait`/`dialog-act` select `C:\Users\user\OneDrive\Pictures` → Start scan (the original user scenario; needs `--driver-file-roots` covering the OneDrive path).
- [ ] `/code-review` + `/codex-review` on `git diff m9..HEAD` driver-relevant commits; findings fixed or rejected with reasons recorded here.
- [ ] Docs: README tool table + driver section; design doc status line (“implemented M11”); spike findings Open items updated (Win10/locale cells remain open); roadmap row → `done`, tag `m11` on the closing commit.

## Self-review notes

- Spec coverage: tool surface (T5/T6), baseline-then-delta (T2/T5/T6 hook), adapters (T4), preflight + capabilities gating (T5/T6), concurrency mutex (T5), packaging seam + gate (T1/T6), testing incl. driver-off default and opt-in desktop (T6/T7), non-goals respected (no SendInput anywhere; no digests from driver tools; no protocol changes).
- Deviation from design recorded in Global Constraints (Win10/locale spike cells open).
- `window-list`/`window-act` kept in v1 per design; implemented in T5/T6 alongside dialogs.

## T8 review disposition (2026-07-19)

Reviews run on the cumulative milestone diff (`d17d34b^..HEAD`): /code-review (8 finder
angles → 6 grouped adversarial verifiers) and /codex-review (10 findings). Every candidate
was verified against the code before acting.

**Fixed** (failing tests in `eabbdbf`, fixes in `0a40885`, cleanups in `e43c823`):

- OnAttached discarding `TryOpen`'s result (A1/Codex H3) — failed pin now leaves the driver detached.
- No HWND-ownership re-check before acts (Codex B2) — ResolveRef re-checks `GetWindowPid == pid`.
- Ref validation before mutex left a detach/re-attach TOCTOU (Codex H4) — generation re-checked post-acquire.
- Untyped `InvalidOperationException`/UIA faults crossing the MCP boundary (C2/Codex M8) — one `Act()` mapper; `act-failed` slug added.
- Work-area validation promised by the design but unimplemented, window-act path untested (A3/Codex M10) — clamp implemented, unit tests added.
- First-match-then-check file-name-edit selection (Codex M7/ALT1) — selects by allowed aid among all `Edit`/class-`Edit` matches; allow-list retained as the safety net.
- Fake/production `FindDescendant` depth off-by-one (A5) — fake now shares the BFS semantics; boundary pinned by tests.
- `Describe` re-enumerating children 3× cross-process (E2) — single read.
- Lexical-only path validation escapable via junctions + untyped invalid configured roots (Codex H5) — final-path resolution on both sides; malformed roots skipped.
- Preflight failing open when the server's own integrity RID is unreadable (A2) — fails closed.
- EnumWindows callback delegate not kept alive (Codex H6) — `GC.KeepAlive` added.
- `DriverService.Dispose` leaking the UIA surface (Codex M9) — disposed.
- `DriverJson` diverging from the wire profile, enums as bare numbers (R2) — aligned.
- Broken driver payload crashing the whole server (C1) — degrades to NullDriverHost.
- `confirmation-required`/`act-failed` missing from the IDriverHost slug contract (C5) — documented.
- Cleanups: shared detach helper (S3), baseline chokepoint (ALT2), default-roots hoist (S4), live-test helper dedup (R1), `ReadNativeString` (R3), `s_` naming + XML docs (conventions).

**Rejected, with reasons:**

- Codex B1 (`--enable-driver` breaks `Host.CreateApplicationBuilder` startup): refuted — driver args are parsed from the raw array before hosting; the config provider skips orphan tokens; empirically the server runs with exactly those args (live tests + this session).
- A4 (integrity slug conflated with process exit): refuted — the stale-dialog and session checks fire first on every path; only a narrow TOCTOU remains.
- S5 (preflight try/finally nesting leaks on early return): refuted — three levels, every return sits inside the owning finally.
- E1 (NoteBaseline too eager): the baseline must precede the mutating call or dialog-wait's delta can never contain the dialog (design §dialog-wait); one EnumWindows pass per mutating call is the accepted cost.
- E3 (200 ms poll loop): spike-approved bounded polling; `SetWinEventHook` needs a message-loop thread — disproportionate.
- E4 (per-call named Mutex): per-call construction is correct for a thread-affine, cross-process named mutex; a lifetime field risks `ReleaseMutex` thread-affinity faults.
- R4 (DriverTools.Call duplicates ToolCall's mapping): different error domains (driver vs agent-pipe); merging would couple them for one format string.
- C4 (nested MSBuild vs solution build race): plausible but low-severity and empirically silent across the milestone; the ProjectReference hardening would reintroduce the T1 cross-TFM NETSDK1146 landmine, so deliberately not taken.
- S2 (SnapshotAttached helper): marginal — the third site diverges (baseline capture), blunting the payoff.
