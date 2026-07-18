# M6: Input, Actions, Assets Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> for `[subagent]` tasks and superpowers:executing-plans for `[inline]` tasks (mixed
> execution per the roadmap status table). Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** Implement the design §8.3 interaction surface — `input` (mechanism A routed-event
injection, mechanism B raw fallback behind the existing `RawInput` capability flag),
`invokeAction` (mechanism C automation patterns + explicit command slots), and
`getAssets`/`openAsset` — exposed through the existing JSON-RPC dispatch with capability
keys, headless tests on both Avalonia lines, and a live e2e extension.

**Architecture:** Three new agent services (`Interaction/InputService`,
`Interaction/ActionService`, `Assets/AssetService`) composed inside `InspectorService`
like the existing ones, sharing `NodeRegistry`/`IRootsProvider`/`AvaloniaCompat`.
Mechanism A constructs public pointer/key/text event args and `RaiseEvent`s on the
hit-tested element; mechanism B reuses the M2 shim delegates verbatim. Mechanism C is
`ControlAutomationPeer.CreatePeerForElement` + `peer.GetProvider<T>()` probes plus
property-registry command-slot discovery shared with `props`.

**Tech Stack:** .NET 8 agent (compiles vs Avalonia 11.3.18, runs on 11.3+/12.x), xunit on
net10.0, Avalonia.Headless with real Skia.

## Global Constraints

- **Both Avalonia legs** before every commit that touches `src/XamlMcp.Avalonia` or
  `tests/`: `dotnet test` **and** `dotnet test -p:AvaloniaTestVersion=12.1.0`.
- **Namespace shadowing:** inside `namespace XamlMcp.Avalonia.*`, a qualified `Avalonia.X`
  resolves to `XamlMcp.Avalonia.X`. `using Avalonia.*;` directives above the file-scoped
  namespace are safe; any qualified reference in code bodies must be `global::Avalonia.*`.
- **Tier-U comment rule (coding-guidelines):** the pointer-event-args constructors are
  `[Unstable]` on the 11.x line (compile as `CS0618`) and stabilized (attribute removed) on
  master. Every suppression must carry the fork comment shown in Task 3 verbatim.
- **`TreatWarningsAsErrors` is on in Release** — the `#pragma warning disable CS0618`
  blocks are mandatory, not cosmetic.
- **Test naming:** `Calling_Foo_Should_Increment_Bar` style (coding-guidelines).
- **No AI signatures/trailers in commit messages or PR text — ever.** Applies to subagents.
- **ProtocolVersion stays 1**: new tools are additive + capability-keyed (rename design:
  "additive fields and new capability-gated tools do not bump the version").
- Error codes `CannotExecute = 1007`, `AmbiguousCommand = 1008`, `TooLarge = 1005`,
  `UnsupportedCapability = 1012`, `InvalidQuery = 1010` already exist in
  `src/XamlMcp.Protocol/InspectorErrorCode.cs` — never renumber, never add duplicates.
- Verified API facts used below (both lines checked in `_reference/`, 2026-07-18):
  `InputExtensions.InputHitTest` public and identical; `PointerPressedEventArgs`/
  `PointerReleasedEventArgs`/`PointerWheelEventArgs` public ctors ([Unstable] 11.x only)
  that bake in their `RoutedEvent`; `PointerEventArgs` public ctor takes the `RoutedEvent`
  (use for moves); `KeyEventArgs`/`TextInputEventArgs` have parameterless ctors +
  settable/init properties (Tier P both lines); `Pointer(int, PointerType, bool)` +
  `Pointer.GetNextFreeId()` public; `ControlAutomationPeer.CreatePeerForElement(Control)`
  and `AutomationPeer.GetProvider<T>()` public and identical; the seven provider
  interfaces in `Avalonia.Automation.Provider` are public and byte-identical across lines;
  `AssetLoader` static class byte-identical, `GetAssets(new Uri("avares://Asm/"), null)`
  enumerates every resource of an assembly; `Button.CommandProperty` is
  `StyledProperty<ICommand?>`, `MenuItem` AddOwners it.

## File structure

- Create: `src/XamlMcp.Protocol/InputDtos.cs`, `ActionDtos.cs`, `AssetDtos.cs`
- Modify: `src/XamlMcp.Protocol/PropertyDtos.cs` (PropsResult gains Patterns/CommandSlots)
- Create: `src/XamlMcp.Avalonia/Interaction/InputService.cs` (mechanisms A+B),
  `Interaction/ActionService.cs` (mechanism C), `Interaction/CommandSlots.cs` (shared
  discovery), `src/XamlMcp.Avalonia/Assets/AssetService.cs`
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs` (dispatch cases + Tools keys),
  `src/XamlMcp.Avalonia/Values/PropertyService.cs` (patterns/slots in props)
- Modify: `tests/TestHost/TestHostApp.cs` + `tests/TestHost/TestHost.csproj` (fixtures/asset)
- Create: `tests/XamlMcp.Tests/Protocol/InteractionDtoTests.cs`,
  `tests/XamlMcp.Tests/Interaction/InputServiceTests.cs`, `Interaction/ActionServiceTests.cs`,
  `tests/XamlMcp.Tests/Assets/AssetServiceTests.cs`
- Modify: `tests/XamlMcp.Tests/EndToEnd/LiveAttachTests.cs`

---

### Task 0: Preflight `[inline]`

- [x] Confirm `git tag --list m5.5` shows the tag and `git status` is clean (only this plan
  file new).
- [x] Run both legs; expected 227/227 each:
  `dotnet test` and `dotnet test -p:AvaloniaTestVersion=12.1.0`.
- [x] Commit this plan: `git add docs/plans/M6-input-actions-assets.md docs/roadmap.md`
  (set the M6 row to `plan written`) →
  `git commit -m "docs(m6): input/actions/assets implementation plan"`.

---

### Task 1: Protocol DTOs `[subagent]`

**Files:**
- Create: `src/XamlMcp.Protocol/InputDtos.cs`, `src/XamlMcp.Protocol/ActionDtos.cs`,
  `src/XamlMcp.Protocol/AssetDtos.cs`
- Modify: `src/XamlMcp.Protocol/PropertyDtos.cs`, `src/XamlMcp.Avalonia/Values/PropertyService.cs`
  (compile fix only: pass empty lists)
- Test: `tests/XamlMcp.Tests/Protocol/InteractionDtoTests.cs`

**Interfaces (produced — later tasks depend on these exact shapes):**

```csharp
// InputDtos.cs — namespace XamlMcp.Protocol
public sealed record InputRequest
{
    public NodeRef? Ref { get; init; }            // target node; null = position on the primary root
    public string Kind { get; init; } = "";       // click | move | wheel | key | type
    public double? X { get; init; }               // root coords; required when Ref is null for click/move/wheel
    public double? Y { get; init; }
    public string Button { get; init; } = "left"; // click: left | right | middle
    public int ClickCount { get; init; } = 1;     // click: baked into the press args (no repeat loop)
    public double DeltaX { get; init; }           // wheel
    public double DeltaY { get; init; }
    public string? Key { get; init; }             // key: Avalonia Key enum name, e.g. "Enter"
    public string Direction { get; init; } = "press"; // key: down | up | press (= down+up)
    public string? Text { get; init; }            // type
    public string Modifiers { get; init; } = "";  // comma list of control|shift|alt|meta
    public string Mechanism { get; init; } = "routed"; // routed | raw (raw is capability-gated)
}
public sealed record InputResult(string Mechanism, string Kind, string? TargetType, string? TargetName);

// ActionDtos.cs — namespace XamlMcp.Protocol
public sealed record ActionRequest
{
    public NodeRef Ref { get; init; }
    public string Pattern { get; init; } = "";    // invoke | toggle | value | rangeValue | expand |
                                                  // collapse | select | addToSelection |
                                                  // removeFromSelection | scroll | command
    public ValueDto? Args { get; init; }          // value: Text; rangeValue: Text parsed as double;
                                                  // command: optional parameter override (Text)
    public string? CommandProperty { get; init; } // command-slot selection when ambiguous
    public string? CommandOwner { get; init; }
    public double? ScrollHorizontal { get; init; } // scroll: percent 0..100; null = no scroll (-1)
    public double? ScrollVertical { get; init; }
}
public sealed record ActionResult(string Pattern, ValueDto? State);
public sealed record CommandSlotDto(string OwnerType, string CommandProperty,
    string? ParameterProperty, bool CanExecute);

// AssetDtos.cs — namespace XamlMcp.Protocol
public sealed record AssetsResult(IReadOnlyList<string> Assets); // sorted avares:// URIs
public sealed record OpenAssetRequest
{
    public string Uri { get; init; } = "";
    public int MaxBytes { get; init; } = 2 * 1024 * 1024; // server ceiling still applies
}
public sealed record OpenAssetResult(string Uri, string ContentType, long Length, byte[] Data);
```

`PropertyDtos.cs` — `PropsResult` becomes (additive wire fields; existing callers updated):

```csharp
public sealed record PropsResult(
    IReadOnlyList<PropertyInfoDto> Properties,
    IReadOnlyList<string> Patterns,
    IReadOnlyList<CommandSlotDto> CommandSlots);
```

**Steps:**

- [x] **Step 1: Write failing serialization tests** in
  `tests/XamlMcp.Tests/Protocol/InteractionDtoTests.cs` (namespace
  `XamlMcp.Tests.Protocol`). Round-trip each request/result through
  `InspectorJson.Options` and assert camelCase wire names and omission-defaults:

```csharp
using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

public class InteractionDtoTests
{
    private static T RoundTrip<T>(T value)
        => JsonSerializer.Deserialize<T>(
            JsonSerializer.Serialize(value, InspectorJson.Options), InspectorJson.Options)!;

    [Fact]
    public void Deserializing_A_Minimal_Click_Should_Apply_Defaults()
    {
        var request = JsonSerializer.Deserialize<InputRequest>(
            """{"kind":"click","x":10,"y":20}""", InspectorJson.Options)!;
        Assert.Equal("click", request.Kind);
        Assert.Equal("left", request.Button);
        Assert.Equal(1, request.ClickCount);
        Assert.Equal("routed", request.Mechanism);
        Assert.Null(request.Ref);
    }

    [Fact]
    public void RoundTripping_An_ActionRequest_Should_Preserve_Slot_Selection()
    {
        var request = new ActionRequest
        {
            Ref = new NodeRef(3, 7), Pattern = "command",
            CommandOwner = "Button", CommandProperty = "Command",
        };
        var back = RoundTrip(request);
        Assert.Equal("command", back.Pattern);
        Assert.Equal("Button", back.CommandOwner);
    }

    [Fact]
    public void RoundTripping_An_OpenAssetResult_Should_Preserve_Bytes_As_Base64()
    {
        var result = new OpenAssetResult("avares://TestHost/Assets/sample.txt",
            "text/plain", 4, new byte[] { 1, 2, 3, 4 });
        var json = JsonSerializer.Serialize(result, InspectorJson.Options);
        Assert.Contains("\"data\":\"AQIDBA==\"", json);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, RoundTrip(result).Data);
    }

    [Fact]
    public void Serializing_A_PropsResult_Should_Emit_Patterns_And_CommandSlots()
    {
        var result = new PropsResult([], ["invoke"],
            [new CommandSlotDto("Button", "Command", "CommandParameter", true)]);
        var json = JsonSerializer.Serialize(result, InspectorJson.Options);
        Assert.Contains("\"patterns\":[\"invoke\"]", json);
        Assert.Contains("\"commandProperty\":\"Command\"", json);
    }
}
```

- [x] **Step 2: Run to verify failure** —
  `dotnet test --filter "FullyQualifiedName~InteractionDtoTests"` fails to compile
  (types missing). That is the expected RED.
- [x] **Step 3: Create the three DTO files** exactly as in Interfaces above, each type with
  a one-sentence XML doc referencing design §8.3 (input/action) or §7 (assets), matching
  the doc style of `PseudoClassDtos.cs`.
- [x] **Step 4: Update `PropsResult`** in `PropertyDtos.cs` and fix its single construction
  site — `src/XamlMcp.Avalonia/Values/PropertyService.cs` `GetProps` returns
  `new PropsResult(rows, [], [])` for now (Task 5 fills them). Fix any test compile
  breaks by adding the two `[], []` arguments.
- [x] **Step 5: Run both legs** — full suites green, new tests pass.
- [x] **Step 6: Commit** —
  `git commit -m "feat(protocol): input, action, and asset DTOs; props patterns/command-slot fields"`.

---

### Task 2: TestHost interaction fixtures + embedded asset `[subagent]`

**Files:**
- Modify: `tests/TestHost/TestHostApp.cs`, `tests/TestHost/TestHost.csproj`
- Create: `tests/TestHost/Assets/sample.txt` (content exactly `xamlmcp-test-asset`, no newline)

**Interfaces (produced — Task 7's live test depends on these exact names):** window gains
`inputText` (TextBox), `optionCheck` (CheckBox), `commandStatus` (TextBlock, initial
`"idle"`), `commandButton` (Button whose `Command` sets `commandStatus.Text` to
`"ran:" + parameter`, `CommandParameter` `"42"`); the assembly embeds
`avares://TestHost/Assets/sample.txt`.

- [x] **Step 1: Add the controls** to the `StackPanel` in `CreateMainWindow()`
  (`tests/TestHost/TestHostApp.cs`), after the existing three children:

```csharp
var inputText = new TextBox { Name = "inputText", Width = 200 };
var optionCheck = new CheckBox { Name = "optionCheck", Content = "Option" };
var commandStatus = new TextBlock { Name = "commandStatus", Text = "idle" };
var commandButton = new Button
{
    Name = "commandButton",
    Content = "Run command",
    Command = new DelegateCommand(parameter => commandStatus.Text = $"ran:{parameter}"),
    CommandParameter = "42",
};
```

  and append all four to the panel's `Children`. Add the minimal command type in the same
  file (bottom, same namespace):

```csharp
/// <summary>Minimal ICommand for automation/command-slot tests; always executable.</summary>
internal sealed class DelegateCommand(Action<object?> execute) : System.Windows.Input.ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute(parameter);
}
```

- [x] **Step 2: Embed the asset** — create `tests/TestHost/Assets/sample.txt` and add to
  `TestHost.csproj`: `<ItemGroup><AvaloniaResource Include="Assets/**" /></ItemGroup>`.
- [x] **Step 3: Verify manually** — `dotnet build tests/TestHost` then run
  `dotnet tests/TestHost/bin/Debug/net10.0/TestHost.dll --headless` with `XAML_MCP=1` and
  a scratch `XAML_MCP_DIR`; confirm it still starts and writes discovery (kill after).
- [x] **Step 4: Run both legs** (TestHost compiles under the pivot; LiveAttachTests must
  stay green).
- [x] **Step 5: Commit** —
  `git commit -m "test(testhost): interaction fixtures (command button, checkbox, textbox) and embedded asset"`.

---

### Task 3: Mechanism A — routed-event injection `[inline]`

**Files:**
- Create: `src/XamlMcp.Avalonia/Interaction/InputService.cs`
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs`
- Test: `tests/XamlMcp.Tests/Interaction/InputServiceTests.cs`

**Interfaces:**
- Consumes: `NodeRegistry.Resolve/BeginSnapshot/Record`, `IRootsProvider.GetRoots()`,
  Task 1 DTOs.
- Produces: `internal sealed class InputService(NodeRegistry nodes, IRootsProvider roots,
  AvaloniaCompat compat)` with `public InputResult Input(InputRequest request)`; wire
  method `"input"`; Tools key `"input" = true`.

**Behavioral contract:**
- Target resolution: `Ref` set → resolve (must be a `Visual` attached to a `TopLevel`,
  else `InvalidQuery`); pointer kinds aim at the node's center translated to root coords
  via `TranslatePoint`. `Ref` null → pointer kinds require `X`/`Y` (root coords, primary
  root = `GetRoots()[0]`), key/type target the root itself.
- Pointer kinds hit-test with `InputHitTest(point)` and `RaiseEvent` on the hit element
  (`InvalidQuery` when nothing hit-testable); key/type raise directly on the resolved
  target. Attribution (amended during Task 3): the result reports the **ref'd node** when
  a ref was given (hit-testing lands on template internals like `AccessText` — events
  bubble through the ref'd node either way), else the innermost hit element.
- `click` = one press (`ClickCount` baked in) + one release with real
  `(ulong)Environment.TickCount64` timestamps and a fresh disposed `Pointer` per call.
- `Modifiers` parses case-insensitively into `KeyModifiers`; unknown token →
  `InvalidQuery`. Unknown `Kind`/`Button`/`Direction`/`Key` → `InvalidQuery`.

- [x] **Step 1: Write the failing tests** in
  `tests/XamlMcp.Tests/Interaction/InputServiceTests.cs`. Pattern (headless, render tick
  before pointer work exactly as `InputCompatTests` does):

```csharp
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Interaction;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Interaction;

public class InputServiceTests
{
    private static (InputService Service, NodeRegistry Registry) CreateService(Window window)
    {
        var registry = new NodeRegistry();
        return (new InputService(registry, new ListRootsProvider(window), AvaloniaCompat.Create()),
            registry);
    }

    private static NodeRef Snapshot(NodeRegistry registry, global::Avalonia.AvaloniaObject node)
    {
        registry.BeginSnapshot();
        return new NodeRef(registry.CurrentSnapshotId, registry.Record(node));
    }

    private static void RenderTick()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task Calling_Input_Click_On_A_Button_Ref_Should_Raise_Click()
        => HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Width = 120, Height = 32, Content = "go" };
            var clicks = 0;
            button.Click += (_, _) => clicks++;
            var window = new Window { Width = 200, Height = 100, Content = button };
            window.Show();
            RenderTick();
            var (service, registry) = CreateService(window);
            var result = service.Input(new InputRequest
                { Ref = Snapshot(registry, button), Kind = "click" });
            Assert.Equal(1, clicks);
            Assert.Equal("routed", result.Mechanism);
            Assert.Equal("Button", result.TargetType);
            window.Close();
            return true;
        });

    [Fact]
    public Task Calling_Input_Type_On_A_TextBox_Should_Insert_Text()
        => HeadlessFixture.Dispatch(() =>
        {
            var textBox = new TextBox { Width = 160 };
            var window = new Window { Width = 200, Height = 100, Content = textBox };
            window.Show();
            RenderTick();
            textBox.Focus();
            var (service, registry) = CreateService(window);
            service.Input(new InputRequest
                { Ref = Snapshot(registry, textBox), Kind = "type", Text = "hello" });
            Assert.Equal("hello", textBox.Text);
            window.Close();
            return true;
        });

    [Fact]
    public Task Calling_Input_Click_By_Position_Should_Hit_Test_The_Root()
        => HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Content = "go" }; // fills the window content area
            var clicks = 0;
            button.Click += (_, _) => clicks++;
            var window = new Window { Width = 200, Height = 100, Content = button };
            window.Show();
            RenderTick();
            var (service, _) = CreateService(window);
            var result = service.Input(new InputRequest { Kind = "click", X = 100, Y = 50 });
            Assert.Equal(1, clicks);
            Assert.Equal("Button", result.TargetType);
            window.Close();
            return true;
        });

    [Fact]
    public Task Calling_Input_Key_Press_Should_Raise_KeyDown_And_KeyUp()
        => HeadlessFixture.Dispatch(() =>
        {
            var textBox = new TextBox { Width = 160 };
            var downs = new List<global::Avalonia.Input.Key>();
            var ups = new List<global::Avalonia.Input.Key>();
            textBox.KeyDown += (_, e) => downs.Add(e.Key);
            textBox.KeyUp += (_, e) => ups.Add(e.Key);
            var window = new Window { Width = 200, Height = 100, Content = textBox };
            window.Show();
            RenderTick();
            var (service, registry) = CreateService(window);
            service.Input(new InputRequest
                { Ref = Snapshot(registry, textBox), Kind = "key", Key = "A", Direction = "press" });
            Assert.Equal([global::Avalonia.Input.Key.A], downs);
            Assert.Equal([global::Avalonia.Input.Key.A], ups);
            window.Close();
            return true;
        });

    [Fact]
    public Task Calling_Input_With_An_Unknown_Kind_Should_Report_Invalid_Query()
        => HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 200, Height = 100 };
            window.Show();
            var (service, _) = CreateService(window);
            var exception = Assert.Throws<InspectorRpcException>(
                () => service.Input(new InputRequest { Kind = "hover", X = 10, Y = 10 }));
            Assert.Equal(InspectorErrorCode.InvalidQuery, exception.ErrorCode);
            window.Close();
            return true;
        });

    [Fact]
    public Task Calling_Input_By_Position_Without_Coordinates_Should_Report_Invalid_Query()
        => HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 200, Height = 100 };
            window.Show();
            var (service, _) = CreateService(window);
            var exception = Assert.Throws<InspectorRpcException>(
                () => service.Input(new InputRequest { Kind = "click" }));
            Assert.Equal(InspectorErrorCode.InvalidQuery, exception.ErrorCode);
            window.Close();
            return true;
        });
}
```

  (If `InspectorRpcException`'s code property is named differently, match the existing
  usage in `tests/XamlMcp.Tests` — e.g. `SetPropTests` asserts the same way.)
- [x] **Step 2: Run to verify RED** —
  `dotnet test --filter "FullyQualifiedName~InputServiceTests"` (compile failure: no
  `InputService`).
- [x] **Step 3: Implement `InputService`** in
  `src/XamlMcp.Avalonia/Interaction/InputService.cs`. Core (complete except symmetrical
  branches; keep the fork comment verbatim):

```csharp
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Interaction;

/// <summary>Implements the input RPC (design §8.3): mechanism A routed-event injection as
/// the primary path, mechanism B raw injection via the M2 shim behind the RawInput flag.</summary>
internal sealed class InputService(NodeRegistry nodes, IRootsProvider roots, AvaloniaCompat compat)
{
    public InputResult Input(InputRequest request)
        => request.Mechanism switch
        {
            "routed" => RoutedInput(request),
            "raw" => RawInput(request),
            _ => throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                $"Unknown input mechanism '{request.Mechanism}'; expected 'routed' or 'raw'."),
        };

    private InputResult RoutedInput(InputRequest request)
    {
        var (root, point, target) = ResolveTarget(request);
        var modifiers = ParseModifiers(request.Modifiers);
        switch (request.Kind)
        {
            case "click":
            {
                var hit = HitTest(root, point);
                var button = ParseButton(request.Button);
                using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
                // Tier U (11.x fork): PointerPressed/Released/WheelEventArgs constructors are
                // [Unstable] on the 11.x line ("might be removed in 12.0") and stabilized
                // (attribute removed) on the 12.x line - both lines bake the RoutedEvent into
                // the base ctor, so construct-and-RaiseEvent is the whole mechanism.
#pragma warning disable CS0618
                var press = new PointerPressedEventArgs(hit, pointer, (Visual)root, point,
                    (ulong)Environment.TickCount64,
                    new PointerPointProperties(ToPressedModifier(button) | ToRawModifiers(modifiers), ToPressedKind(button)),
                    modifiers, request.ClickCount);
                (hit as Interactive)?.RaiseEvent(press);
                var release = new PointerReleasedEventArgs(hit, pointer, (Visual)root, point,
                    (ulong)Environment.TickCount64,
                    new PointerPointProperties(ToRawModifiers(modifiers), ToReleasedKind(button)),
                    modifiers, button);
                (hit as Interactive)?.RaiseEvent(release);
#pragma warning restore CS0618
                return Describe("routed", request.Kind, hit);
            }
            case "move": /* PointerEventArgs(InputElement.PointerMovedEvent, hit, pointer, root,
                point, timestamp, new PointerPointProperties(ToRawModifiers(modifiers),
                PointerUpdateKind.Other), modifiers) on the hit element - same pragma block */
            case "wheel": /* PointerWheelEventArgs(hit, pointer, root, point, timestamp,
                properties, modifiers, new Vector(request.DeltaX, request.DeltaY)) */
            case "key":
            {
                var key = ParseKey(request.Key);
                var receiver = (Interactive?)target ?? (Interactive)root;
                if (request.Direction is "down" or "press")
                    receiver.RaiseEvent(new KeyEventArgs
                        { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });
                if (request.Direction is "up" or "press")
                    receiver.RaiseEvent(new KeyEventArgs
                        { RoutedEvent = InputElement.KeyUpEvent, Key = key, KeyModifiers = modifiers });
                if (request.Direction is not ("down" or "up" or "press"))
                    throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                        $"Unknown key direction '{request.Direction}'.");
                return Describe("routed", request.Kind, receiver);
            }
            case "type":
            {
                var receiver = (Interactive?)target ?? (Interactive)root;
                receiver.RaiseEvent(new TextInputEventArgs
                    { RoutedEvent = InputElement.TextInputEvent, Text = request.Text ?? "" });
                return Describe("routed", request.Kind, receiver);
            }
            default:
                throw new InspectorRpcException(InspectorErrorCode.InvalidQuery,
                    $"Unknown input kind '{request.Kind}'.");
        }
    }
    // ResolveTarget: Ref != null → nodes.Resolve + TopLevel.GetTopLevel + center via
    // TranslatePoint (InvalidQuery when detached); Ref == null → roots.GetRoots()
    // FirstOrDefault (InvalidQuery when empty) + X/Y required for pointer kinds.
    // HitTest: ((IInputElement)root).InputHitTest(point) ?? throw InvalidQuery.
    // ParseButton/ParseKey/ParseModifiers: case-insensitive, InvalidQuery on unknown.
    // ToRawModifiers: KeyModifiers → RawInputModifiers (Alt/Control/Shift/Meta, explicit map).
    // Describe: new InputResult(mechanism, kind, element type short name, (element as StyledElement)?.Name).
}
```

  Wire into `InspectorService.HandleAsync`:
  `"input" => RunOnUiThread<object?>(() => _input.Input(Params<InputRequest>(request)), cancellationToken),`
  construct `_input = new InputService(nodes, roots, compat)` in the ctor, and add
  `["input"] = true` to the `Tools` dictionary in `BuildCapabilities`.
- [x] **Step 4: Run to verify GREEN**, then run **both full legs**.
- [x] **Step 5: Commit** —
  `git commit -m "feat(input): mechanism A routed-event injection (click/move/wheel/key/type)"`.

---

### Task 4: Mechanism B — raw injection behind the capability flag `[inline]`

**Files:**
- Modify: `src/XamlMcp.Avalonia/Interaction/InputService.cs`
- Test: `tests/XamlMcp.Tests/Interaction/InputServiceTests.cs` (append)

**Interfaces:**
- Consumes: `compat.Capabilities.RawInput`, `compat.GetInputRoot/CreatePointerEvent/
  CreateKeyEvent/CreateTextEvent/SendRawInput` (`.Require()`), `RawPointerKind`/`RawKeyKind`.
- Produces: `Mechanism = "raw"` execution + `UnsupportedCapability` gating; result
  attribution `Mechanism == "raw"`.

**Behavioral contract:** `Mechanism = "raw"` throws
`InspectorRpcException(InspectorErrorCode.UnsupportedCapability, "input-raw ...")` when
`!compat.Capabilities.RawInput`. Kinds map to shim calls on the target's `TopLevel`:
`click` → `LeftButtonDown`+`LeftButtonUp` (per `Button`) at the resolved point; `move` →
`Move`; `key` → `KeyDown`/`KeyUp` per `Direction` (parse `PhysicalKey` via `Enum.TryParse`
on the same name, fall back to `PhysicalKey.None`); `type` → text event. `wheel` under raw
→ `UnsupportedCapability` naming the reason (the M2 shim has no raw-wheel constructor).
Timestamps: real `(ulong)Environment.TickCount64` per event — the shim's caller contract
(constant timestamps turn independent clicks into double-clicks). `TargetType`/`TargetName`
report the `TopLevel`, since raw events route through the real pipeline, not a chosen element.

- [x] **Step 1: Write the failing tests** (append to `InputServiceTests`):
  `Calling_Raw_Click_Should_Go_Through_The_Real_Input_Pipeline` (button in window,
  `Mechanism="raw"`, `Kind="click"` at the button's center by position; assert `clicks == 1`
  and `result.Mechanism == "raw"` — requires the render tick first);
  `Calling_Raw_Wheel_Should_Report_Unsupported_Capability`;
  `Calling_Raw_Input_When_The_Shim_Is_Unresolved_Should_Report_Unsupported_Capability`
  (construct the service with a compat whose input members failed — if `AvaloniaCompat`
  offers no seam to force that, assert the guard by reflection-free means: extract the
  gate into a testable check `InputService` performs against `CompatCapabilities`, and
  test with `new CompatCapabilities(version, RawInput: false, ...)` — implementer picks
  the smallest honest seam, no public-surface changes).
- [x] **Step 2: RED run** of the new tests.
- [x] **Step 3: Implement `RawInput(request)`** per the contract; reuse `ResolveTarget`.
- [x] **Step 4: GREEN + both full legs.**
- [x] **Step 5: Commit** —
  `git commit -m "feat(input): mechanism B raw injection behind the input-raw capability flag"`.

---

### Task 5: Mechanism C — automation patterns + command slots `[subagent]`

**Files:**
- Create: `src/XamlMcp.Avalonia/Interaction/ActionService.cs`,
  `src/XamlMcp.Avalonia/Interaction/CommandSlots.cs`
- Modify: `src/XamlMcp.Avalonia/Values/PropertyService.cs`,
  `src/XamlMcp.Avalonia/InspectorService.cs`
- Test: `tests/XamlMcp.Tests/Interaction/ActionServiceTests.cs`

**Interfaces:**
- Consumes: Task 1 DTOs; `NodeRegistry`; `ValueCodec.Encode(object?)`.
- Produces: `internal sealed class ActionService(NodeRegistry nodes)` with
  `public ActionResult InvokeAction(ActionRequest request)`;
  `internal static class CommandSlots` with
  `public static IReadOnlyList<(AvaloniaProperty Command, AvaloniaProperty? Parameter)> Discover(global::Avalonia.AvaloniaObject node)`
  and `public static CommandSlotDto Describe(global::Avalonia.AvaloniaObject node, (AvaloniaProperty Command, AvaloniaProperty? Parameter) slot)`;
  wire method `"invokeAction"`; Tools keys `"action" = true`, `"action.command" = true`;
  `props` now returns real `Patterns`/`CommandSlots`.

**Behavioral contract:**
- Node must resolve to a `Control`, else `InvalidQuery`.
- Non-command patterns: `ControlAutomationPeer.CreatePeerForElement(control)` then
  `peer.GetProvider<T>()`; a null provider → `CannotExecute` naming the pattern and node
  type. Mapping: `invoke` → `IInvokeProvider.Invoke()`, state `null`; `toggle` →
  `IToggleProvider.Toggle()`, state = encoded post-toggle `ToggleState`; `value` →
  `IValueProvider` (`CannotExecute` when `IsReadOnly`), `SetValue(request.Args?.Text)`,
  state = encoded `Value`; `rangeValue` → `IRangeValueProvider`, parse `Args.Text` with
  `double.TryParse` invariant (`InvalidQuery` on failure), state = encoded `Value`;
  `expand`/`collapse` → `IExpandCollapseProvider`, state = encoded `ExpandCollapseState`;
  `select`/`addToSelection`/`removeFromSelection` → `ISelectionItemProvider`, state =
  encoded `IsSelected`; `scroll` → `IScrollProvider.SetScrollPercent(request.ScrollHorizontal ?? -1,
  request.ScrollVertical ?? -1)` (−1 is UIA "no scroll"), state `null`. Unknown pattern
  string → `InvalidQuery`.
- `command` pattern: `CommandSlots.Discover` = union of
  `AvaloniaPropertyRegistry.Instance.GetRegistered(node)` and
  `GetRegisteredAttached(node.GetType())`, deduplicated, filtered to
  `typeof(System.Windows.Input.ICommand).IsAssignableFrom(p.PropertyType)`; the parameter
  pair is the property in the same union named `slot.Name + "Parameter"` with the same
  `OwnerType` (`Command` → `CommandParameter`, `FooCommand` → `FooCommandParameter`).
  Filter by `CommandOwner`/`CommandProperty` when provided. Zero slots →
  `CannotExecute("no command slot")`; more than one after filtering → `AmbiguousCommand`
  whose message lists every slot as `Owner.Property`. Command value null →
  `CannotExecute`. Parameter: `Args` present → `Args.Text` (string), else the bound
  parameter-property value, else null. `CanExecute` false → `CannotExecute`; otherwise
  `Execute`, state `null`.
- `props` integration: for `Control` nodes `PropertyService.GetProps` fills `Patterns`
  (probe the seven providers, names `invoke`, `toggle`, `value`, `rangeValue`,
  `expandCollapse`, `selectionItem`, `scroll`, plus `command` when ≥1 slot) and
  `CommandSlots` via `CommandSlots.Describe` (with live `CanExecute`); non-controls get
  empty lists.

- [x] **Step 1: Write the failing tests** in
  `tests/XamlMcp.Tests/Interaction/ActionServiceTests.cs` (same headless pattern as
  `InputServiceTests`, service = `new ActionService(registry)`):
  - `Calling_Invoke_On_A_Button_Should_Raise_Click` (Button + Click handler;
    `Pattern="invoke"`; peers require no render tick).
  - `Calling_Toggle_On_A_CheckBox_Should_Flip_IsChecked` (assert `IsChecked == true` and
    `State.Text == "On"`).
  - `Calling_Value_On_A_TextBox_Should_Set_Text` (`Args = new ValueDto(ValueKind.String,
    "abc", null, null, false)`; assert `textBox.Text == "abc"`).
  - `Calling_Command_Should_Execute_The_Bound_Command` (Button with a test
    `DelegateCommand` capturing the parameter, `CommandParameter = "42"`; assert executed
    with `"42"`).
  - `Calling_Command_When_CanExecute_Is_False_Should_Report_Cannot_Execute` (command with
    `CanExecute => false`; assert `InspectorErrorCode.CannotExecute` and that it did NOT
    execute).
  - `Calling_Command_With_Two_Slots_Should_Report_Ambiguous_Command` — define in the test
    file `private sealed class TwoCommandControl : Button { public static readonly
    StyledProperty<System.Windows.Input.ICommand?> ExtraCommandProperty =
    AvaloniaProperty.Register<TwoCommandControl, System.Windows.Input.ICommand?>("ExtraCommand"); }`
    and assert `InspectorErrorCode.AmbiguousCommand`; then
    `Calling_Command_With_A_Slot_Selector_Should_Disambiguate`
    (`CommandProperty = "Command"` executes).
  - `Calling_An_Unsupported_Pattern_Should_Report_Cannot_Execute` (`toggle` on a
    `TextBlock`... note: `TextBlock` has no peer-provider for toggle; if
    `CreatePeerForElement` returns a peer without the provider the error is
    `CannotExecute` — assert that).
  - `Getting_Props_On_A_Command_Button_Should_List_The_Slot_And_Patterns` (via
    `PropertyService`; assert `Patterns` contains `"invoke"` and `"command"`, and one
    `CommandSlotDto("Button", "Command", "CommandParameter", true)`).
- [x] **Step 2: RED run.**
- [x] **Step 3: Implement** `CommandSlots` then `ActionService` per the contract; wire
  `"invokeAction"` into the dispatch switch (UI-thread wrapped) and the two Tools keys;
  extend `PropertyService.GetProps`.
- [x] **Step 4: GREEN + both full legs.**
- [x] **Step 5: Commit** —
  `git commit -m "feat(action): automation-peer patterns and explicit command slots (mechanism C)"`.

---

### Task 6: Assets `[subagent]`

**Files:**
- Create: `src/XamlMcp.Avalonia/Assets/AssetService.cs`
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs`
- Test: `tests/XamlMcp.Tests/Assets/AssetServiceTests.cs`

**Interfaces:**
- Produces: `internal sealed class AssetService` with `public AssetsResult GetAssets()`
  and `public OpenAssetResult OpenAsset(OpenAssetRequest request)`; wire methods
  `"getAssets"`/`"openAsset"` — **dispatched directly, not via `RunOnUiThread`** (no
  Avalonia-object access; `AssetLoader` reads embedded resources thread-safely);
  Tools keys `"assets" = true`, `"open-asset" = true`.

**Behavioral contract:**
- `GetAssets`: for every non-dynamic `AppDomain.CurrentDomain.GetAssemblies()` assembly
  with a non-empty simple name, `AssetLoader.GetAssets(new Uri($"avares://{name}/"), null)`
  inside `try/catch (Exception)` (assemblies without Avalonia resources may throw —
  skip them); collect `uri.ToString()`, sort ordinal, distinct.
- `OpenAsset`: parse `request.Uri` (`InvalidQuery` on malformed/non-avares);
  `AssetLoader.Exists` false → `InvalidQuery` naming the URI. Cap =
  `Math.Min(request.MaxBytes, ServerMaxBytes)` with
  `internal const int ServerMaxBytes = 8 * 1024 * 1024;` — read the stream up to cap+1
  bytes; over cap → `InspectorRpcException(InspectorErrorCode.TooLarge, ...)` naming both
  sizes. `ContentType` inferred from the extension: `.png` → `image/png`, `.jpg`/`.jpeg` →
  `image/jpeg`, `.gif` → `image/gif`, `.bmp` → `image/bmp`, `.ico` → `image/x-icon`,
  `.svg` → `image/svg+xml`, `.axaml`/`.xaml` → `application/xaml+xml`, `.txt` →
  `text/plain`, else `application/octet-stream` (case-insensitive).
- [x] **Step 1: Write the failing tests** in `tests/XamlMcp.Tests/Assets/AssetServiceTests.cs`.
  The test assembly itself needs an embedded asset: add
  `tests/XamlMcp.Tests/Assets/fixture.txt` (content `xamlmcp-tests-fixture`) and
  `<ItemGroup><AvaloniaResource Include="Assets/**" /></ItemGroup>` to
  `tests/XamlMcp.Tests/XamlMcp.Tests.csproj`. Tests (inside `HeadlessFixture.Dispatch` so
  the Avalonia platform — and thus the registered asset loader — exists):
  `Calling_GetAssets_Should_List_The_Embedded_Fixture` (result contains
  `avares://XamlMcp.Tests/Assets/fixture.txt`);
  `Calling_OpenAsset_Should_Return_Bytes_And_ContentType` (round-trip content equals
  `xamlmcp-tests-fixture`, `ContentType == "text/plain"`, `Length` matches);
  `Calling_OpenAsset_Over_The_Cap_Should_Report_Too_Large` (`MaxBytes = 4`);
  `Calling_OpenAsset_With_An_Unknown_Uri_Should_Report_Invalid_Query`.
- [x] **Step 2: RED run.**
- [x] **Step 3: Implement + wire** (`"getAssets"`, `"openAsset"` direct
  `Task.FromResult<object?>(...)` cases; two Tools keys).
- [x] **Step 4: GREEN + both full legs.**
- [x] **Step 5: Commit** —
  `git commit -m "feat(assets): enumerate and read avares assets with size caps"`.

---

### Task 7: Live e2e + milestone closeout `[inline]`

**Files:**
- Modify: `tests/XamlMcp.Tests/EndToEnd/LiveAttachTests.cs`, `docs/roadmap.md`, this plan.

- [x] **Step 1: Extend the live test** (after the M5 screenshot block, ids 6+): `input`
  click on `incrementButton` by ref (find id via `FindNodeIdByName`) → re-`getProps`
  `counterText` `Text` and assert it changed to `"1"` (the click handler increments);
  `invokeAction` `{pattern:"command"}` on `commandButton` → `getProps` `commandStatus`
  asserts `"ran:42"`; `getAssets` asserts the list contains
  `avares://TestHost/Assets/sample.txt`; `openAsset` on it asserts the base64 payload
  decodes to `xamlmcp-test-asset`. NOTE: the tree snapshot taken at step `getTree` is
  invalidated by any later `getTree`-style snapshot — reuse the ORIGINAL `snapshotId`
  refs throughout (no new snapshots are taken by input/action in M6).
- [x] **Step 2: Run the e2e** on both legs; then the full suites on both legs.
- [x] **Step 3: /verify gate** — manually launch TestHost with `XAML_MCP=1` and drive
  one `input` click + one `invokeAction` command + `openAsset` over a real pipe client.
- [x] **Step 4: Review gates** — `/code-review` and `/codex-review` on
  `git diff m5.5..HEAD`; triage findings into fixes or explicit rejections recorded in
  this plan file under a `## Review triage (m5.5..HEAD)` section.
- [x] **Step 5: Closeout commit + tag** — set the M6 roadmap row to `done (YYYY-MM-DD)`,
  check off this plan's boxes, then:

```powershell
git add docs/roadmap.md docs/plans/M6-input-actions-assets.md
git commit -m "docs: M6 closeout - input, actions, assets done"
git tag m6
```

---

## Review triage (m5.5..HEAD)

Verify gate: PASS — live out-of-process drive over the real pipe (TestHost + scratchpad
JSON-RPC client): routed click → counter "1", raw click through the real pipeline → "2",
type → TextBox round-trip, command → "ran:42", toggle → On, assets byte-exact, and nine
adversarial probes all returning typed errors with the session staying consistent. Recipe
persisted as `.claude/skills/verify/SKILL.md`.

Whole-branch (opus): NOT READY with one HIGH; codex: FAIL (1 HIGH / 6 MEDIUM, no blockers).
All confirmed findings fixed across `b25f37c` (opus) and `e69ee78`+fix (codex; failing-test
commit first per the repo pattern, `0e58b24` likewise for the negative-cap case):

1. **Asset RPCs moved onto the UI dispatcher** (opus HIGH): `AssetLoader` funnels into
   `AssemblyDescriptorResolver._assemblyNameCache` — a plain unsynchronized `Dictionary`
   shared with the inspected app's own UI-thread asset loads (verified no lock on either
   line: `_reference/*/src/Avalonia.Base/Platform/Internal/AssemblyDescriptorResolver.cs:19`).
   Background-thread dispatch was a reachable data race inside the inspected app.
2. **`openAsset` rejects non-avares schemes** (codex HIGH): the loader also serves legacy
   `resm:` manifest resources; the red test proved a real `resm:` read-through. Scheme is
   now validated before any loader call.
3. **Negative `maxBytes` → typed `invalid-query`** (opus+codex MEDIUM): previously an
   escaped `OverflowException`.
4. **`rangeValue` honors `IsReadOnly`** (codex MEDIUM): `ProgressBarAutomationPeer`
   advertises the provider but throws from `SetValue` (both lines) — now typed
   `cannot-execute`.
5. **Scroll percents validated (0–100 or omitted) before provider lookup; non-scrollable
   axis → `cannot-execute`** (codex MEDIUM): the peer throws `ArgumentOutOfRangeException`/
   `InvalidOperationException` otherwise (verified `ScrollViewerAutomationPeer.cs:134-154`).
6. **Detached ref'd key/type targets → `invalid-query`** (codex MEDIUM): a directly-raised
   event on a detached node previously reported success.
7. **Numeric key strings rejected** (codex MEDIUM): `Enum.TryParse` accepts `"999"`;
   `Enum.IsDefined` now guards both routed and raw key paths.
8. **Throwing app `CanExecute` isolated** (codex MEDIUM): `props` reports the slot with
   `canExecute: false`; `invokeAction` returns typed `cannot-execute` — the M2
   `SafeValueText` principle applied to commands. (Test note: the fixture binds
   `ExtraCommand`, because `Button` itself invokes `CanExecute` on `Command` assignment.)
9. **Routed move/wheel execution coverage added** (opus MEDIUM).

Accepted, not fixed (recorded reasons):
- **Attribution premise under occlusion** (opus MINOR): a ref-based pointer input whose
  center is occluded by an overlay attributes to the ref'd node even though the event
  raised on the occluder. Accepted for M6: the honest fix is hit-chain reporting, which
  belongs with M7's observation digest (`attribution` note); the current result is the
  caller's requested target, and the contract text documents exactly this.
- **Exhaustive branch coverage** (opus MINOR / codex NIT — raw key/move/buttons/modifiers,
  expand/collapse, selection, valid scroll, `CommandOwner` filter, `Args`-override):
  accepted as non-blocking; the invocation paths are thin wrappers over verified-public
  providers, the error taxonomy is covered class-by-class, and M7's digest work revisits
  every mutating path with observation assertions anyway.
- **A throwing `Execute` escapes as an internal error** (implicit in codex #8's scope):
  deliberate — `CanExecute` is an inspection-time probe and must be safe; `Execute` is the
  requested mutation actually failing in app code, and masking that as `cannot-execute`
  would misreport "nothing ran" when the handler may have partially run.

Final state: 264/264 both legs; Release build clean; live e2e green.

### Post-close codex follow-up (fix commits 3810417..f13ffee re-reviewed after the m6 tag)

FAIL: 3 MEDIUM / 1 NIT, all fixed in the follow-up pair (red test + fix):
1. Scroll's `cannot-execute` embedded the peer's `ex.Message` (app-defined peers can put
   sensitive text there) — now reports the exception type name only.
2. No regression pin that `getAssets`/`openAsset` route through the `UiDispatcher` — added
   a synchronous-completion probe (the test body holds the UI thread, so a routed call
   cannot be `IsCompleted` at call time; a reverted `Task.FromResult` path is).
3. The non-scrollable-axis → `cannot-execute` translation was untested — the new red test
   covers it (same test as #1).
4. NIT: stale class doc claiming asset RPCs "dispatch directly" — corrected.

## Self-review notes (author)

- Design §8.3 coverage: mechanism A (Task 3), B gated (Task 4), C incl. `command`
  identity/`CanExecute`/`ambiguous-command` (Task 5), `assets`/`open-asset` (Task 6),
  mechanism attribution in results (Tasks 3–4), per-node patterns + command slots in
  `props` (Task 5). Roadmap exit criteria map 1:1: click/type/toggle via RPC (Tasks 3, 5,
  7), command discovery/CanExecute/ambiguity (Task 5), attribution (Task 3–4).
- `observe`/change digest is deliberately absent — that is M7's entire scope; the DTOs
  gain additive fields then (ignored-on-read is a stated wire guarantee).
- `ClickCount` semantics (single press carrying the count, not a press loop) is an
  explicit simplification documented in the DTO comment.
