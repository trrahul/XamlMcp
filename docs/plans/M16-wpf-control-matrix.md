# M16 — WPF Control-Interaction Matrix — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Prove or honestly classify the existing XamlMcp interaction vocabulary across Microsoft inbox WPF control families through the real MCP stack.

**Architecture:** `WpfSampleApp` becomes a tabbed public gallery. A collection fixture launches it once and drives it through `McpClient -> XamlMcp.Server -> named pipe -> XamlMcp.Wpf`; a parallel STA suite pins WPF automation-provider behavior and advertisement/dispatch equality. Every planned cell is recorded in a findings ledger as pass, typed gap, non-applicable, or product defect fixed.

**Tech Stack:** .NET 10 WPF, `System.Windows.Automation` peers/providers, xUnit 2.9.3, ModelContextProtocol 1.4.1, existing XamlMcp protocol/server/desktop hosting.

## Global Constraints

- Preserve the M13 sample names: `incrementButton`, `counterText`, `inputText`, `toggleCheck`, `rangeSlider`, `detailsExpander`, `choiceList`, `openDialogButton`, and `dialogStatus`.
- Test only Microsoft inbox WPF controls. `DataGrid` is included; third-party controls are excluded.
- Keep modern .NET WPF, a single supported WPF dispatcher, and routed synthetic input as the supported scope.
- Do not add a protocol verb, claim physical input, weaken snapshot rules, or expand the Driver surface.
- Source under `_reference/wpf` is explanatory evidence only. A source mapping never counts as a shipped pass.
- Before every action/input mutation, mint a fresh snapshot and use that snapshot's node id. Never cache node ids across `tree` or `search` calls.
- A pass must assert the requested state, event, selection, popup transition, or digest. Method completion alone is insufficient.
- If a call succeeds without its postcondition, advertises an undispatchable pattern, reaches the wrong target, or silently no-ops, stop and add a focused failing product regression before changing production code.
- A genuine unsupported operation must assert its exact typed error and no mutation, then be entered in `docs/specs/2026-07-19-wpf-control-matrix-findings.md`.
- Each task ends with focused tests and an intentional commit. Do not stage `.mcp.json`, `src/XamlMcp.WinUI/`, `tests/XamlMcp.WinUI.Tests/`, or other work outside M16.
- Keep `WpfSampleApp` presentable at 900x700 and preserve its native file-dialog example for the M13 Driver gate.
- At closure, run the WPF suite, the real MCP loop, the interactive Driver gate, the solution suite, and the Avalonia 12.1.0 compatibility leg.

## File Structure

- Modify `samples/WpfSampleApp/MainWindow.xaml` — public gallery shell and named control pages.
- Modify `samples/WpfSampleApp/MainWindow.xaml.cs` — observable event status, commands, and sample data.
- Modify `samples/WpfSampleApp/App.xaml.cs` — off-screen `--hidden` mode for unattended live tests.
- Modify `tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj` — build the sample before live matrix tests.
- Modify `tests/XamlMcp.Wpf.Tests/Live/WpfProcessFixture.cs` — launch either `WpfTestHost` or `WpfSampleApp` without duplicating process/discovery cleanup.
- Create `tests/XamlMcp.Wpf.Tests/Live/WpfSampleMcpFixture.cs` — one sample process, MCP client, and attachment per serialized matrix collection.
- Create `tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs` — real MCP control matrix and fresh-search helpers.
- Create `tests/XamlMcp.Wpf.Tests/Interaction/WpfControlPatternMatrixTests.cs` — in-process peer/provider truth table and dispatch checks.
- Create `docs/specs/2026-07-19-wpf-control-matrix-findings.md` — final cell ledger and mechanism notes.
- Modify `src/XamlMcp.Wpf/Interaction/WpfActionPatterns.cs` only when a failing advertisement test proves drift.
- Modify `src/XamlMcp.Wpf/Interaction/WpfActionService.cs` only when a failing action test proves an existing-contract defect.
- Modify `src/XamlMcp.Wpf/Values/WpfPropertyService.cs` only when a failing content-element advertisement test proves the current UIElement-only filter hides a usable provider.
- Modify `src/XamlMcp.Wpf/Interaction/WpfInputService.cs` only when a failing routed-input test proves wrong targeting or a silent no-op.
- Modify `src/XamlMcp.Wpf/Nodes/WpfRootsProvider.cs` or `WpfTopLevelJournal.cs` only when a failing popup test proves an existing M13 root/journal defect.
- Modify `docs/framework-feature-matrix.md` and `docs/roadmap.md` only after executable evidence is complete.

---

### Task 1: Public sample shell and real MCP fixture

**Files:**
- Modify: `tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj`
- Modify: `tests/XamlMcp.Wpf.Tests/Live/WpfProcessFixture.cs`
- Create: `tests/XamlMcp.Wpf.Tests/Live/WpfSampleMcpFixture.cs`
- Create: `tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs`
- Modify: `samples/WpfSampleApp/App.xaml.cs`
- Modify: `samples/WpfSampleApp/MainWindow.xaml`
- Modify: `samples/WpfSampleApp/MainWindow.xaml.cs`

**Interfaces:**
- Produces: `WpfProcessFixture.StartSampleAsync(bool hidden = true, bool connect = false)`.
- Produces: `WpfSampleMcpFixture.Client`, a connected `McpClient` shared by collection `wpf-sample-matrix`.
- Produces test helpers `Find`, `SearchExact`, `Prop`, `Patterns`, `Action`, `TryAction`, `Input`, `TryInput`, `SelectTab`, and `SetProp`.
- Produces sample names `sections`, `basicsTab`, `matrixStatus`, `repeatButton`, `repeatStatus`, `hyperlinkInvoke`, `hyperlinkStatus`, `commandButton`, `disabledCommandButton`, and `commandStatus`.

- [x] **Step 1: Add the sample build edge**

Add this project reference to `tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj`:

```xml
<ProjectReference Include="..\..\samples\WpfSampleApp\WpfSampleApp.csproj"
                  ReferenceOutputAssembly="false" />
```

- [x] **Step 2: Add a sample launcher without changing the existing host API**

Refactor `WpfProcessFixture.StartAsync` through one private core and add:

```csharp
public static Task<WpfProcessFixture> StartSampleAsync(
    bool hidden = true,
    bool connect = false)
    => StartCoreAsync(
        "samples", "WpfSampleApp", "WpfSampleApp.dll", hidden, connect);

public static Task<WpfProcessFixture> StartAsync(bool hidden = true, bool connect = true)
    => StartCoreAsync(
        "tests", "WpfTestHost", "WpfTestHost.dll", hidden, connect);
```

The private core must retain the current discovery polling, stdout/stderr draining, optional pipe
connection, failure cleanup, and `IAsyncDisposable` behavior. Its command line remains
`"<dll>" --hidden` when `hidden` is true.

- [x] **Step 3: Create the real MCP collection fixture**

Create `WpfSampleMcpFixture.cs` with this public surface:

```csharp
using ModelContextProtocol.Client;
using Xunit;
using static XamlMcp.Wpf.Tests.Live.LiveWpfMcpTests;

namespace XamlMcp.Wpf.Tests.Live;

public sealed class WpfSampleMcpFixture : IAsyncLifetime
{
    private WpfProcessFixture? _host;
    public McpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        try
        {
            _host = await WpfProcessFixture.StartSampleAsync();
            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "xamlmcp-wpf-matrix",
                Command = "dotnet",
                Arguments = [WpfProcessFixture.ServerOutputPath()],
                EnvironmentVariables = new Dictionary<string, string?>
                {
                    ["XAML_MCP_DIR"] = _host.DiscoveryDirectory,
                },
            });
            Client = await McpClient.CreateAsync(transport);
            await CallText(Client, "attach", new() { ["pid"] = _host.Process.Id });
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        if (Client is not null)
        {
            await Client.DisposeAsync();
        }
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }
}

[CollectionDefinition("wpf-sample-matrix")]
public sealed class WpfSampleMatrixCollection : ICollectionFixture<WpfSampleMcpFixture>;
```

- [x] **Step 4: Write the first failing live MCP test and exact helpers**

Create `LiveWpfControlMatrixTests.cs`. Port the M12 helper shapes, but use WPF property names and
the existing `LiveWpfMcpTests.CallText`, `Text`, and `Ref` methods. The first test is:

```csharp
[Collection("wpf-sample-matrix")]
public sealed class LiveWpfControlMatrixTests(WpfSampleMcpFixture fixture)
{
    private readonly WpfSampleMcpFixture _fx = fixture;

    [Fact]
    public async Task Sample_Should_Preserve_M13_Names_And_Expose_The_Basics_Page()
    {
        foreach (var name in new[]
        {
            "incrementButton", "counterText", "inputText", "toggleCheck", "rangeSlider",
            "detailsExpander", "choiceList", "openDialogButton", "dialogStatus",
            "sections", "basicsTab",
        })
        {
            _ = await Find(name);
        }
    }
}
```

Implement the helpers with these signatures and rules:

```csharp
private Task<(long SnapshotId, int NodeId)> Find(string name);
private Task<(long SnapshotId, int NodeId)> SearchExact(string type, string text);
private Task<string> Prop(string name, string property);
private Task<string[]> Patterns(string name);
private Task Action(string name, string pattern, string? args = null,
    double? horizontal = null, double? vertical = null,
    string? commandProperty = null);
private Task<(bool IsError, string Text)> TryAction(string name, string pattern,
    string? args = null);
private Task<JsonElement> Input(string name, string kind, string? text = null,
    string button = "left", double deltaY = 0, string? key = null,
    string modifiers = "");
private Task<(bool IsError, string Text)> TryInput(string name, string kind,
    string? text = null, string modifiers = "");
private Task SelectTab(string name) => Action(name, "select");
private Task SetProp(string name, string owner, string property, string value,
    string valueKind = "string");
```

`Find` must call MCP `search` with `name`, require exactly one match, and return the search
response's own `snapshotId` and `nodeId`. `SearchExact` must do the same with `type` and `text`.
`Prop` must call `Find`, then `props`, and return the exact property's `value.text`, using an empty
string for a JSON null without `text`. Every mutating helper must call `Find` itself and pass
`settleMs: 0`; no helper stores a node id.

- [x] **Step 5: Run the test to prove the gallery page is absent**

Run:

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~Sample_Should_Preserve_M13_Names"
```

Expected: FAIL because `basicsTab` is absent from the current one-page sample.

- [x] **Step 6: Replace the sample shell and preserve the M13 controls**

Change `MainWindow.xaml` to a 900x700 `DockPanel` with a top `Menu`, this bottom status, and a
filling `TabControl x:Name="sections"`:

```xml
<TextBlock x:Name="matrixStatus" DockPanel.Dock="Bottom" Margin="16,6"
           Text="Ready for MCP interaction" />
```

The first page must contain this exact named inventory:

```xml
<TabItem x:Name="basicsTab" Header="Basics">
  <ScrollViewer VerticalScrollBarVisibility="Auto">
    <StackPanel Margin="20">
      <TextBlock FontSize="26" Text="XamlMcp WPF control gallery" />
      <TextBlock Margin="0,4,0,16"
                 Text="Inspect and interact with inbox WPF controls through the MCP server." />
      <UniformGrid Columns="2">
        <GroupBox Header="Invoke" Margin="4">
          <StackPanel Margin="10">
            <Button x:Name="incrementButton" Click="Increment_Click">Increment counter</Button>
            <TextBlock x:Name="counterText" Margin="0,6" Text="0" />
            <RepeatButton x:Name="repeatButton" Margin="0,6" Delay="100" Interval="75"
                          Click="Repeat_Click">Repeat invoke</RepeatButton>
            <TextBlock x:Name="repeatStatus" Text="repeat:0" />
            <TextBlock Margin="0,6">
              <Hyperlink x:Name="hyperlinkInvoke" Click="Hyperlink_Click">Invoke hyperlink</Hyperlink>
            </TextBlock>
            <TextBlock x:Name="hyperlinkStatus" Text="hyperlink:not-run" />
          </StackPanel>
        </GroupBox>
        <GroupBox Header="Existing M13 controls" Margin="4">
          <StackPanel Margin="10">
            <TextBox x:Name="inputText" Text="Editable text" />
            <CheckBox x:Name="toggleCheck" Margin="0,6" Content="Toggle me" />
            <Slider x:Name="rangeSlider" Margin="0,6" Minimum="0" Maximum="100" Value="25" />
            <Expander x:Name="detailsExpander" Margin="0,6" Header="Expandable details">
              <TextBlock Text="This content is in the logical and visual trees." />
            </Expander>
            <ListBox x:Name="choiceList" Height="75" Margin="0,6">
              <ListBoxItem x:Name="choiceAlpha" Content="Alpha" />
              <ListBoxItem x:Name="choiceBeta" Content="Beta" />
            </ListBox>
          </StackPanel>
        </GroupBox>
        <GroupBox Header="Commands" Margin="4">
          <StackPanel Margin="10">
            <Button x:Name="commandButton" Command="{Binding RunCommand}"
                    CommandParameter="sample-42">Run command</Button>
            <Button x:Name="disabledCommandButton" Margin="0,6"
                    Command="{Binding DisabledCommand}">Disabled command</Button>
            <TextBlock x:Name="commandStatus" Text="command:not-run" />
          </StackPanel>
        </GroupBox>
        <GroupBox Header="Native dialog" Margin="4">
          <StackPanel Margin="10">
            <Button x:Name="openDialogButton" Click="OpenDialog_Click">Open native file dialog</Button>
            <TextBlock x:Name="dialogStatus" Margin="0,6" Text="No dialog result" />
          </StackPanel>
        </GroupBox>
      </UniformGrid>
    </StackPanel>
  </ScrollViewer>
</TabItem>
```

Retain `AccentBrush` usage in the window so the existing resource and screenshot demonstrations
remain useful.

- [x] **Step 7: Add observable commands and event counters**

In `MainWindow.xaml.cs`, set `DataContext = this`, add `RunCommand` and `DisabledCommand`, and use
this command type:

```csharp
private sealed class SampleCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => execute(parameter);
}
```

Initialize and handle the new controls as follows:

```csharp
public ICommand RunCommand { get; }
public ICommand DisabledCommand { get; }

public MainWindow()
{
    RunCommand = new SampleCommand(parameter => commandStatus.Text = $"command:{parameter}");
    DisabledCommand = new SampleCommand(
        _ => commandStatus.Text = "command:unexpected",
        _ => false);
    InitializeComponent();
    DataContext = this;
}

private void Repeat_Click(object sender, RoutedEventArgs e)
    => repeatStatus.Text = $"repeat:{++_repeatCount}";

private void Hyperlink_Click(object sender, RoutedEventArgs e)
    => hyperlinkStatus.Text = "hyperlink:invoked";
```

Keep the existing counter and native-dialog handlers unchanged in behavior.

- [x] **Step 8: Support hidden live execution**

After `base.OnStartup(e)` in `App.OnStartup`, copy the proven `WpfTestHost` off-screen behavior:

```csharp
if (e.Args.Contains("--hidden", StringComparer.Ordinal))
{
    _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        MainWindow.Left = -32_000;
        MainWindow.Top = -32_000;
        MainWindow.ShowInTaskbar = false;
        MainWindow.ShowActivated = false;
    });
}
```

- [x] **Step 9: Run the focused test and existing M13 live gates**

Run:

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~Sample_Should_Preserve_M13_Names|FullyQualifiedName~LiveWpfMcpTests|FullyQualifiedName~LiveWpfAgentTests"
```

Expected: PASS. The original WpfTestHost gates must remain unchanged.

- [x] **Step 10: Commit the vertical slice**

```powershell
git add -- samples/WpfSampleApp tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj tests/XamlMcp.Wpf.Tests/Live/WpfProcessFixture.cs tests/XamlMcp.Wpf.Tests/Live/WpfSampleMcpFixture.cs tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs
git commit -m "feat(m16): add the WPF gallery and live MCP fixture"
```

---

### Task 2: Provider truth table, values, ranges, toggles, and commands

**Files:**
- Create: `tests/XamlMcp.Wpf.Tests/Interaction/WpfControlPatternMatrixTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs`
- Modify: `samples/WpfSampleApp/MainWindow.xaml`
- Modify: `samples/WpfSampleApp/MainWindow.xaml.cs`
- Create: `docs/specs/2026-07-19-wpf-control-matrix-findings.md`
- Test and, only if a defect is proved, modify: `src/XamlMcp.Wpf/Interaction/WpfActionPatterns.cs`, `WpfActionService.cs`, `src/XamlMcp.Wpf/Values/WpfPropertyService.cs`

**Interfaces:**
- Produces sample names `valuesTab`, `matrixToggleButton`, `triStateCheck`, `radioSmall`, `radioLarge`, `valueTextBox`, `readOnlyTextBox`, `passwordInput`, `passwordStatus`, `editableCombo`, `datePicker`, `valueSlider`, `valueScrollBar`, and `progressBar`.
- Produces the ledger schema used by every later task.

- [x] **Step 1: Create the findings ledger before adjudication**

Create the document with headings `Method`, `Provider and action cells`, `Routed input and popup
cells`, `Virtualization and identity cells`, `Product defects fixed`, and `Verification`. Begin the
provider table with these columns:

```markdown
| Control/state | Interaction | Advertised | Outcome | Evidence and working alternative |
|---|---|---|---|---|
```

Do not enter a final outcome until its executable test has run.

- [x] **Step 2: Write failing live cells for the page and basic families**

Add tests with these exact postconditions:

```csharp
[Fact]
public async Task Toggle_Controls_Should_Expose_Their_Distinct_Wpf_Semantics()
{
    await SelectTab("valuesTab");
    await Action("matrixToggleButton", "toggle");
    Assert.Equal("True", await Prop("matrixToggleButton", "IsChecked"));

    await Action("triStateCheck", "toggle");
    Assert.Equal("True", await Prop("triStateCheck", "IsChecked"));
    await Action("triStateCheck", "toggle");
    Assert.Equal("", await Prop("triStateCheck", "IsChecked"));
    await Action("triStateCheck", "toggle");
    Assert.Equal("False", await Prop("triStateCheck", "IsChecked"));

    await Action("radioLarge", "select");
    Assert.Equal("True", await Prop("radioLarge", "IsChecked"));
    Assert.Equal("False", await Prop("radioSmall", "IsChecked"));
}

[Fact]
public async Task Value_And_Range_Providers_Should_Mutate_Editable_Controls()
{
    await SelectTab("valuesTab");
    await Action("valueTextBox", "value", "matrix-text");
    Assert.Equal("matrix-text", await Prop("valueTextBox", "Text"));
    await Action("passwordInput", "value", "matrix-secret");
    Assert.Equal("password:13", await Prop("passwordStatus", "Text"));
    await Action("editableCombo", "value", "Custom value");
    Assert.Equal("Custom value", await Prop("editableCombo", "Text"));
    await Action("datePicker", "value", "2026-07-19");
    Assert.Contains("2026", await Prop("datePicker", "Text"), StringComparison.Ordinal);
    await Action("valueSlider", "rangeValue", "60");
    Assert.Equal("60", await Prop("valueSlider", "Value"));
    await Action("valueScrollBar", "rangeValue", "40");
    Assert.Equal("40", await Prop("valueScrollBar", "Value"));
}
```

For password verification, bind `PasswordChanged` to user-visible `passwordStatus` containing only
the character count; never expose the password in status text.

Add typed-failure tests for read-only `TextBox`, `ProgressBar`, disabled `Button`, and disabled
command. Each test must capture the value before and after the failed call and assert
`cannot-execute`.

- [x] **Step 3: Run the live cells to verify the page is absent**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~Toggle_Controls|FullyQualifiedName~Value_And_Range"
```

Expected: FAIL because `valuesTab` is not yet present.

- [x] **Step 4: Add the Values and ranges page**

Add `valuesTab` with the exact controls named in the interface block. Configure:

- `matrixToggleButton.IsThreeState = false`;
- `triStateCheck.IsThreeState = true` and initial `IsChecked = false`;
- grouped `radioSmall` and `radioLarge`, with `radioSmall` initially selected;
- writable and read-only text boxes;
- `PasswordBox.PasswordChanged="Password_Changed"` and `passwordStatus.Text="password:0"`;
- editable `ComboBox` with three initial strings;
- `DatePicker.SelectedDate="2026-01-15"`;
- slider and horizontal scrollbar with range 0..100;
- enabled `ProgressBar` with range 0..100 and value 25.

Use ordinary `GroupBox`, `Grid`, and `StackPanel` layout with visible labels. The code-behind
handler is:

```csharp
private void Password_Changed(object sender, RoutedEventArgs e)
    => passwordStatus.Text = $"password:{((PasswordBox)sender).Password.Length}";
```

- [x] **Step 5: Write the in-process advertisement/dispatch matrix**

Create a real `HwndSource` host and a `Harness` that records all controls into one
`WpfNodeRegistry` snapshot and exposes:

```csharp
public string[] Patterns(DependencyObject control);
public ActionResult Act(UIElement control, string pattern, string? args = null,
    double? horizontal = null, double? vertical = null);
public InspectorRpcException Error(UIElement control, string pattern, string? args = null);
```

Add focused tests that pin these source-guided expectations against executable WPF behavior:

| Control/state | Expected advertised verbs |
|---|---|
| `Button`, `RepeatButton`, `Hyperlink` | `invoke` |
| `ToggleButton`, two/three-state `CheckBox` | `toggle` |
| `RadioButton` | `toggle`, `select`, `addToSelection`, `removeFromSelection` |
| editable `TextBox`, `PasswordBox` | `value` |
| read-only `TextBox` | `value`, but dispatch returns `cannot-execute` |
| editable `ComboBox` | `value`, `expand`, `collapse` |
| `DatePicker` | `value`, `expand`, `collapse` |
| `Slider`, `ScrollBar` | `rangeValue` |
| `ProgressBar` | `rangeValue`, but dispatch returns `cannot-execute` |
| `TextBlock`, `Label`, `Border` | no action verbs |

For every advertised mutable verb, invoke it and assert the WPF property or event. For every
read-only row, assert the typed error and unchanged value. If executable behavior differs from the
table, apply the global discover-and-pin rule: classify the actual typed result, update the test,
and record the source-guided expectation plus live result in the ledger. Never change a failed
postcondition into an assertion of method completion.

- [x] **Step 6: Prove commands independently of invoke providers**

Add live tests that assert:

```csharp
Assert.Contains("command", await Patterns("commandButton"));
await Action("commandButton", "command", commandProperty: "Command");
Assert.Equal("command:sample-42", await Prop("commandStatus", "Text"));

var before = await Prop("commandStatus", "Text");
var failure = await TryAction("disabledCommandButton", "command");
Assert.True(failure.IsError);
Assert.Contains("cannot-execute", failure.Text, StringComparison.Ordinal);
Assert.Equal(before, await Prop("commandStatus", "Text"));
```

Also prove `Button` invoke and `RepeatButton` invoke increment their visible counters exactly once.
Write `Hyperlink_Should_Advertise_And_Dispatch_Its_Public_Invoke_Provider` as a failing test: WPF's
public `ContentElementAutomationPeer.CreatePeerForElement` returns `HyperlinkAutomationPeer`, whose
`IInvokeProvider` is part of the existing `invoke` vocabulary. The current UIElement-only filter is
therefore an in-scope product defect, not a framework gap.

Generalize provider discovery and provider dispatch to `DependencyObject`. Use one peer factory:

```csharp
internal static AutomationPeer? CreatePeer(DependencyObject element)
    => element switch
    {
        UIElement ui => UIElementAutomationPeer.CreatePeerForElement(ui),
        ContentElement content => ContentElementAutomationPeer.CreatePeerForElement(content),
        _ => null,
    };
```

Change `WpfActionPatterns.Discover`, `WpfActionService`, and `WpfPropertyService` to use that factory.
Keep routed input UIElement-only because a content-element provider pass does not create physical
hit-testing semantics. The live test must still invoke the hyperlink through MCP and assert
`hyperlinkStatus == "hyperlink:invoked"` before the ledger marks it pass.

- [x] **Step 7: Fix only proved advertisement/dispatch defects**

If an advertised row silently no-ops or dispatch rejects it, add a failing method to
`WpfControlPatternMatrixTests` first. Keep discovery and dispatch keyed to the same usable provider
predicate. If WPF exposes a read-only provider, keep it advertised and return `cannot-execute`; if
WPF returns a forwarding provider that performs no observable work, omit it from advertisement and
return `cannot-execute` from direct dispatch.

- [x] **Step 8: Run focused tests and update ledger rows**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~WpfControlPatternMatrixTests|FullyQualifiedName~Toggle_Controls|FullyQualifiedName~Value_And_Range|FullyQualifiedName~Command|FullyQualifiedName~Invoke"
```

Expected: PASS with every exercised row entered in the findings ledger.

- [x] **Step 9: Commit the vertical slice**

```powershell
git add -- samples/WpfSampleApp tests/XamlMcp.Wpf.Tests/Interaction/WpfControlPatternMatrixTests.cs tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs docs/specs/2026-07-19-wpf-control-matrix-findings.md src/XamlMcp.Wpf/Interaction/WpfActionPatterns.cs src/XamlMcp.Wpf/Interaction/WpfActionService.cs src/XamlMcp.Wpf/Values/WpfPropertyService.cs
git commit -m "test(m16): pin WPF provider value and command semantics"
```

Before committing, unstage either production file if it did not require a proved fix.

---

### Task 3: Selection, hierarchy, calendar, and expand/collapse

**Files:**
- Modify: `samples/WpfSampleApp/MainWindow.xaml`
- Modify: `tests/XamlMcp.Wpf.Tests/Interaction/WpfControlPatternMatrixTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs`
- Modify: `docs/specs/2026-07-19-wpf-control-matrix-findings.md`
- Test and, only if proved defective, modify: `src/XamlMcp.Wpf/Interaction/WpfActionPatterns.cs`, `WpfActionService.cs`

**Interfaces:**
- Produces `selectionTab`, `multiList`, `multiRed`, `multiBlue`, `selectionCombo`, `comboBanana`, `folderTree`, `docsNode`, `reportsNode`, `picturesNode`, and `selectionCalendar`.

- [x] **Step 1: Write failing live selection cells**

Add tests for:

```csharp
await SelectTab("selectionTab");
await Action("multiRed", "select");
await Action("multiBlue", "addToSelection");
Assert.Equal("True", await Prop("multiRed", "IsSelected"));
Assert.Equal("True", await Prop("multiBlue", "IsSelected"));
await Action("multiRed", "removeFromSelection");
Assert.Equal("False", await Prop("multiRed", "IsSelected"));
```

Add independent tests for:

- `selectionCombo` expand, fresh `SearchExact("ComboBoxItem", "Banana")`, select, and collapse;
- `docsNode` expand, fresh discovery of `reportsNode`, select, and collapse;
- switching from `selectionTab` back to `basicsTab` through `TabItem` selection;
- selecting one realized calendar day and verifying `Calendar.SelectedDate`.

Every popup or newly realized descendant must be searched after its parent opens.

- [x] **Step 2: Run the cells to verify the page is absent**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~Selection|FullyQualifiedName~Tree|FullyQualifiedName~Calendar"
```

Expected: FAIL because `selectionTab` is absent.

- [x] **Step 3: Add the Selection and trees page**

Add a page with:

- a multi-select `ListBox` containing named Red, Green, Blue, and Yellow items;
- a non-editable `ComboBox` containing named Apple, Banana, and Cherry items;
- a `TreeView` with named Documents -> Reports -> Q1/Q2 and Pictures nodes;
- a `Calendar` with `DisplayDate="2026-07-19"` and `SelectedDate="2026-07-19"`.

Set `VirtualizingPanel.IsVirtualizing="True"` and
`VirtualizingPanel.VirtualizationMode="Recycling"` on the list. Keep every label and status
visible to a person running the sample.

- [x] **Step 4: Extend the in-process matrix**

Host each container with realized items and assert:

- `TabItem`, `ListBoxItem`, and the generated combo item peer expose selection-item verbs;
- single-select `addToSelection` rejects a conflicting selection with `cannot-execute`;
- multi-select add/remove changes both item and parent selection state;
- `TreeViewItem` exposes select/add/remove plus expand/collapse;
- a leaf `TreeViewItem`'s expand/collapse behavior is typed and does not claim a state change;
- calendar's realized day representation is classified using the actual node/peer the agent sees,
  not the private WPF template type assumed from source.

- [x] **Step 5: Adjudicate exact provider behavior and update findings**

For each cell, compare `Patterns(name)` with the requested action, assert state, and record pass or
typed gap. `addToSelection`/`removeFromSelection` may be advertised by the provider but rejected by
container rules; that is a typed state-dependent gap, not advertisement drift.

- [x] **Step 6: Run and commit**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~WpfControlPatternMatrixTests|FullyQualifiedName~Selection|FullyQualifiedName~Tree|FullyQualifiedName~Calendar"
git add -- samples/WpfSampleApp/MainWindow.xaml tests/XamlMcp.Wpf.Tests/Interaction/WpfControlPatternMatrixTests.cs tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs docs/specs/2026-07-19-wpf-control-matrix-findings.md src/XamlMcp.Wpf/Interaction/WpfActionPatterns.cs src/XamlMcp.Wpf/Interaction/WpfActionService.cs
git commit -m "test(m16): cover WPF selection and hierarchy semantics"
```

Expected: tests PASS; unstage unchanged production files before the commit.

---

### Task 4: Routed input, menus, popups, and transient roots

**Files:**
- Modify: `samples/WpfSampleApp/MainWindow.xaml`
- Modify: `samples/WpfSampleApp/MainWindow.xaml.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Interaction/WpfControlPatternMatrixTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs`
- Modify: `docs/specs/2026-07-19-wpf-control-matrix-findings.md`
- Test and, only if proved defective, modify: `src/XamlMcp.Wpf/Interaction/WpfInputService.cs`, `src/XamlMcp.Wpf/Nodes/WpfRootsProvider.cs`, `src/XamlMcp.Wpf/Nodes/WpfTopLevelJournal.cs`

**Interfaces:**
- Produces `mainMenu`, `menuFile`, `menuRun`, `menuDisabled`, `popupsTab`, `contextTarget`, `contextCopy`, `popupCombo`, `popupDate`, `toolTipTarget`, `transientPopupButton`, `transientPopup`, `popupStatus`, and `inputStatus`.

- [x] **Step 1: Write the routed-input cells before adding popup content**

Add live tests that prove:

- left click delivers to `incrementButton`; if WPF's public routed event construction cannot
  reproduce pressed-device state, prove no counter mutation and verify `action(invoke)` advances it
  exactly once as the supported alternative;
- right click on `contextTarget` either opens its menu and exposes `contextCopy`, or returns a
  documented mechanism limitation without claiming the popup opened;
- move reaches the named target as reported by `InputResult.TargetName`;
- `type` appends ordered text to an explicitly targeted editable `TextBox`;
- key `A` produces the expected routed key events recorded in `inputStatus`;
- non-empty `control` modifiers return `unsupported-capability` and leave status/text unchanged;
- type on a read-only text box does not mutate it; a successful event delivery is recorded
  separately from editable text semantics.

Use visible `PreviewMouseMove`, `PreviewKeyDown`, and `PreviewKeyUp` handlers on a named input target
to write `inputStatus`, so tests verify the routed event without a private backchannel.
Task 5 owns the wheel cell because it introduces the bounded scroll and virtualized targets.

- [x] **Step 2: Write popup choreography cells**

Add one test per host:

- `MenuItem`: open `menuFile`, fresh-search `menuRun`, invoke it, and verify `popupStatus`;
- `ContextMenu`: right-click target, fresh-search `contextCopy`, click/invoke it, verify status;
- `ComboBox`: expand, confirm popup item is a searchable root, select, collapse;
- `DatePicker`: expand, confirm calendar content, collapse;
- `ToolTip`: move over target and distinguish routed move delivery from automatic tooltip opening.

For each open/close operation, request observation with a settle window and assert a top-level
popup change when the protocol returns one. Add one rapid open-and-close test that invokes
`transientPopupButton` and verifies the transient journal even when before/after roots match.

- [x] **Step 3: Run the tests to prove popup names are absent**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~Popup|FullyQualifiedName~Menu|FullyQualifiedName~Routed_Input|FullyQualifiedName~Modifier"
```

Expected: FAIL because the popup page and statuses are absent.

- [x] **Step 4: Add popup UI and observable handlers**

Add a window-level menu and `popupsTab` with the interface names. Handlers must write only these
stable values:

```csharp
private void MenuRun_Click(object sender, RoutedEventArgs e)
    => popupStatus.Text = "menu:run";

private void ContextCopy_Click(object sender, RoutedEventArgs e)
    => popupStatus.Text = "context:copy";

private void InputTarget_MouseMove(object sender, MouseEventArgs e)
    => inputStatus.Text = "input:move";

private void InputTarget_KeyDown(object sender, KeyEventArgs e)
    => inputStatus.Text = $"input:key-down:{e.Key}";

private void InputTarget_KeyUp(object sender, KeyEventArgs e)
    => inputStatus.Text = $"input:key-up:{e.Key}";
```

Configure `menuDisabled.IsEnabled="False"`, attach a `ContextMenu` to `contextTarget`, set
`ToolTipService.ShowDuration="5000"` on `toolTipTarget`, and keep `popupCombo` and `popupDate`
independent from the Values page so tests can reset them.

Add a `Popup x:Name="transientPopup"` placed under `transientPopupButton`. Its public handler must
open it and close it on the dispatcher after 25 ms:

```csharp
private async void TransientPopup_Click(object sender, RoutedEventArgs e)
{
    transientPopup.IsOpen = true;
    await Task.Delay(25);
    transientPopup.IsOpen = false;
    popupStatus.Text = "popup:transient-closed";
}
```

- [x] **Step 5: Classify the ToolTip boundary honestly**

If routed move arrives but the tooltip does not open because WPF global hover state is absent,
leave `input.move` as pass and record automatic tooltip open as non-applicable to the current
routed-input vocabulary. Do not change `WpfInputService` to fail all moves on tooltip-bearing
controls. A timer-only or direct `ToolTip.IsOpen` test does not count as input proof.

- [x] **Step 6: Fix only focused input/root defects**

For any wrong-target hit test, omitted supported popup root, or missing transient journal entry,
add the smallest failing service test in `WpfInputServiceTests`, `WpfRootsProviderTests`, or
`WpfTopLevelJournalTests` before modifying production. Re-run the live choreography after the
focused test passes.

- [x] **Step 7: Run focused and M13 popup regressions, then commit**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~WpfInputServiceTests|FullyQualifiedName~WpfRootsProviderTests|FullyQualifiedName~WpfTopLevelJournalTests|FullyQualifiedName~Popup|FullyQualifiedName~Menu|FullyQualifiedName~Routed_Input|FullyQualifiedName~Modifier"
git add -- samples/WpfSampleApp tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs tests/XamlMcp.Wpf.Tests/Interaction/WpfControlPatternMatrixTests.cs docs/specs/2026-07-19-wpf-control-matrix-findings.md src/XamlMcp.Wpf/Interaction/WpfInputService.cs src/XamlMcp.Wpf/Nodes/WpfRootsProvider.cs src/XamlMcp.Wpf/Nodes/WpfTopLevelJournal.cs tests/XamlMcp.Wpf.Tests/Interaction/WpfInputServiceTests.cs tests/XamlMcp.Wpf.Tests/Nodes/WpfRootsProviderTests.cs tests/XamlMcp.Wpf.Tests/Nodes/WpfTopLevelJournalTests.cs
git commit -m "test(m16): prove WPF routed input and popup semantics"
```

Expected: tests PASS; unstage unchanged conditional files before committing.

---

### Task 5: Scrolling, recycling virtualization, and DataGrid

**Files:**
- Modify: `samples/WpfSampleApp/MainWindow.xaml`
- Modify: `samples/WpfSampleApp/MainWindow.xaml.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Interaction/WpfControlPatternMatrixTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs`
- Modify: `docs/specs/2026-07-19-wpf-control-matrix-findings.md`
- Test and, only if proved defective, modify: `src/XamlMcp.Wpf/Interaction/WpfActionPatterns.cs`, `WpfActionService.cs`, `WpfInputService.cs`

**Interfaces:**
- Produces `dataTab`, `scrollHost`, `scrollTail`, `virtualList`, `virtualTree`, `matrixGrid`, and stable items `List item 0000` through `List item 0999` plus grid rows 0 through 499.

- [x] **Step 1: Write failing ScrollViewer and stale-reference tests**

Add live tests that:

1. select `dataTab`;
2. assert `scroll` is advertised on `scrollHost`;
3. call action scroll with vertical 100 and assert `VerticalOffset > 0`;
4. reset with vertical 0;
5. capture a `(snapshotId,nodeId)` for a realized virtual-list item;
6. scroll to the end through action or wheel;
7. call another search to mint a new snapshot;
8. reuse the old ref directly through MCP `props`; and
9. assert `stale-snapshot`, never changed item content.

The stale test must bypass `Find` only for the deliberate stale call.

- [x] **Step 2: Write list/tree/grid realization tests**

Add independent live tests that prove:

- `List item 0999` is not a realized `ListBoxItem` before scrolling and is realized after a
  supported action/wheel path;
- a collapsed deep `virtualTree` descendant is absent before expansion and searchable afterward;
- grid row 499 and one cell are unrealized initially and searchable after scrolling;
- row/cell selection either updates `DataGrid.SelectedItem`/`CurrentCell` or returns a typed gap;
- recycled containers are always re-searched immediately before action.

Use exact type-plus-text search and assert `totalMatches`, not a fixed visual-child depth.

- [x] **Step 3: Run the tests to prove the data page is absent**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~Scroll|FullyQualifiedName~Virtual|FullyQualifiedName~DataGrid|FullyQualifiedName~Stale"
```

Expected: FAIL because `dataTab` is absent.

- [x] **Step 4: Add the data and virtualization page**

Add:

- `scrollHost`, height 160, containing 800 device-independent pixels and `scrollTail`;
- `virtualList`, height 180, with explicit recycling virtualization and content scrolling;
- `virtualTree`, height 180, with one root and 200 generated child nodes;
- `matrixGrid`, height 220, `EnableRowVirtualization="True"`,
  `EnableColumnVirtualization="True"`, and `SelectionUnit="CellOrRowHeader"`.

Populate data after `InitializeComponent()`:

```csharp
virtualList.ItemsSource = Enumerable.Range(0, 1000)
    .Select(index => $"List item {index:0000}")
    .ToArray();

var root = new TreeViewItem { Header = "Virtual root" };
for (var index = 0; index < 200; index++)
{
    root.Items.Add(new TreeViewItem { Header = $"Tree item {index:000}" });
}
virtualTree.Items.Add(root);

matrixGrid.ItemsSource = Enumerable.Range(0, 500)
    .Select(index => new GridRow(index, $"Grid item {index:000}"))
    .ToArray();
```

Define `private sealed record GridRow(int Id, string Name);` and explicit text columns for `Id`
and `Name` so generated values remain stable.

- [x] **Step 5: Extend the STA matrix for scrolling and DataGrid wrappers**

Assert `ScrollViewer` advertises and executes `scroll`. Then host scrollable/non-scrollable
variants of `ListBox`, `TreeView`, and `DataGrid`. Task 6 owns the equivalent template-dependent
`RichTextBox` and `DocumentViewer` cells alongside their document-action boundary. For each
provider returned by `GetPattern(PatternInterface.Scroll)`, invoke through `WpfActionService` and
assert an offset or realization change. If a forwarding provider silently no-ops, add a regression
that requires discovery to omit `scroll` and direct action to return `cannot-execute`.

For DataGrid, distinguish visual wrapper peers (`DataGridRowAutomationPeer`,
`DataGridCellAutomationPeer`) from item/cell-item peers. Classify only the visual node types the
agent actually returns. Do not infer selection support from a logical UI Automation peer that is
not a resolvable XamlMcp node.

- [x] **Step 6: Verify item identity within and across snapshots**

Add one focused in-process regression that forces container recycling and proves:

- a new snapshot associates the recycled container with current content;
- an old snapshot id fails before the registry resolves its node id; and
- no call reports success on the old logical item after recycling.

If this proof fails, treat it as an M16 blocker under design section 10; do not document the
wrong-item success as a framework gap.

- [x] **Step 7: Run focused tests, update the ledger, and commit**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~WpfControlPatternMatrixTests|FullyQualifiedName~Scroll|FullyQualifiedName~Virtual|FullyQualifiedName~DataGrid|FullyQualifiedName~Stale"
git add -- samples/WpfSampleApp tests/XamlMcp.Wpf.Tests/Interaction/WpfControlPatternMatrixTests.cs tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs docs/specs/2026-07-19-wpf-control-matrix-findings.md src/XamlMcp.Wpf/Interaction/WpfActionPatterns.cs src/XamlMcp.Wpf/Interaction/WpfActionService.cs src/XamlMcp.Wpf/Interaction/WpfInputService.cs
git commit -m "test(m16): prove WPF scroll and virtualization semantics"
```

Expected: tests PASS; unstage unchanged production files before committing.

---

### Task 6: Rich text and document vocabulary boundaries

**Files:**
- Modify: `samples/WpfSampleApp/MainWindow.xaml`
- Modify: `samples/WpfSampleApp/MainWindow.xaml.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Interaction/WpfControlPatternMatrixTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs`
- Modify: `docs/specs/2026-07-19-wpf-control-matrix-findings.md`

**Interfaces:**
- Produces `documentsTab`, `richTextBox`, and `documentViewer`.

- [x] **Step 1: Write the vocabulary-boundary tests**

Add tests that assert:

- `RichTextBox` does not advertise protocol `value` merely because WPF exposes a text pattern;
- `RichTextBox` advertises `scroll` only when its real forwarding scroll provider is usable;
- attached `DocumentViewer` advertises `scroll` only when its peer exposes the template-created
  `ScrollViewer`; pre-attachment peer materialization is not treated as a client-visible state;
- `action value` on both controls returns `cannot-execute` without changing document content;
- supported document scrolling changes the visible offset or page state.

- [x] **Step 2: Run tests to prove the page is absent**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~RichText|FullyQualifiedName~DocumentViewer"
```

Expected: FAIL because `documentsTab` is absent.

- [x] **Step 3: Add a public document page**

Add a multiline `RichTextBox` with a named `FlowDocument` and a `DocumentViewer`. Construct a
two-page `FixedDocument` in code using public `PageContent`, `FixedPage`, and `TextBlock` objects;
set each page to 600x800 and include visible page labels. Assign it to `documentViewer.Document`
after `InitializeComponent()`.

- [x] **Step 4: Classify and record the boundary**

Run both STA and live tests. Record WPF text-pattern support as outside the current action
vocabulary, not as hidden support. Record usable scroll providers as conditional, including the
template/attachment state required for discovery.

- [x] **Step 5: Run and commit**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~WpfControlPatternMatrixTests|FullyQualifiedName~RichText|FullyQualifiedName~DocumentViewer"
git add -- samples/WpfSampleApp tests/XamlMcp.Wpf.Tests/Interaction/WpfControlPatternMatrixTests.cs tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs docs/specs/2026-07-19-wpf-control-matrix-findings.md
git commit -m "test(m16): document WPF rich text interaction boundaries"
```

Expected: PASS.

---

### Task 7: Evidence closure, documentation, regression gates, and tag

**Files:**
- Modify: `docs/specs/2026-07-19-wpf-control-matrix-findings.md`
- Modify: `docs/framework-feature-matrix.md`
- Modify: `docs/roadmap.md`
- Modify: `docs/specs/2026-07-19-m16-wpf-control-matrix-design.md`
- Modify sample documentation only if existing launch instructions no longer match the gallery.

**Interfaces:**
- Produces completed M16 ledger, current framework matrix, roadmap status, cumulative review record, and tag `m16`.

- [x] **Step 1: Audit every design cell against executable evidence**

Build a final ledger table containing every row from design section 3.2 and each relevant state
variant. For every row, include the exact test method that proves the result. Search for an
unclassified value:

```powershell
rg -n "T[B]D|T[O]DO|unclassified|investigate|expected result" docs/specs/2026-07-19-wpf-control-matrix-findings.md
```

Expected: no matches. A missing row blocks closure.

- [x] **Step 2: Verify advertisement/dispatch equality mechanically**

Run the complete in-process matrix and inspect every theory row:

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~WpfControlPatternMatrixTests" --logger "console;verbosity=detailed"
```

Expected: PASS; no advertised verb lacks either a successful semantic assertion or an explicit
state-dependent typed failure.

- [x] **Step 3: Run the complete live WPF matrix**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~LiveWpfControlMatrixTests" --logger "console;verbosity=detailed"
```

Expected: PASS through a real `McpClient`, stdio server, named pipe, WPF agent, and sample process.

- [x] **Step 4: Re-run all M13 WPF and MCP regressions**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName!~WpfDriverLiveTests"
```

Expected: PASS with only the environment-gated Driver test skipped.

- [x] **Step 5: Run the interactive Driver choreography**

On an interactive Windows desktop:

```powershell
$env:XAMLMCP_DESKTOP_TESTS = '1'
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~WpfDriverLiveTests"
Remove-Item Env:XAMLMCP_DESKTOP_TESTS
```

Expected: PASS for window activation/move/resize, dialog discovery, cancel, and stale dialog ref.

- [x] **Step 6: Run solution and cross-framework compatibility gates**

```powershell
dotnet test XamlMcp.slnx
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -p:AvaloniaTestVersion=12.1.0
```

Expected: PASS for the default Avalonia line, WPF, Driver, protocol/server tests, and Avalonia
12.1.0 compatibility. Environment-gated desktop tests may report their documented skips outside
an interactive session.

- [x] **Step 7: Run the public sample manually**

```powershell
dotnet run --project samples/WpfSampleApp/WpfSampleApp.csproj
```

Verify at 900x700 that all six pages are navigable, labels are readable, scroll regions are
bounded, statuses are user-visible, the native dialog still opens, and the sample looks like a
gallery rather than a dense test fixture. Close the sample normally.

- [x] **Step 8: Update living documentation from the ledger**

In `docs/framework-feature-matrix.md`, link the M16 findings from the WPF interaction note and
change a WPF cell only when its final evidence changes the existing conditional state. Keep action
verbs conditional because provider support varies by control. Add concise notes for documented
WPF-only gaps that materially affect clients, especially content-element actions, rich text, popup
mechanism limits, and virtualization identity.

In `docs/roadmap.md`, set M16 to `done (2026-07-19)` and link the design, plan, and findings from
the M16 section. In the design, change status to `implemented and verified (2026-07-19)` only after
all gates above pass.

- [x] **Step 9: Run documentation and diff checks**

```powershell
rg -n "M16|WPF control-interaction|wpf-control-matrix" docs/roadmap.md docs/framework-feature-matrix.md docs/specs/2026-07-19-m16-wpf-control-matrix-design.md docs/specs/2026-07-19-wpf-control-matrix-findings.md
git diff --check
git status --short
```

Expected: links and statuses agree; no whitespace errors; only intentional M16 paths are staged or
modified.

- [x] **Step 10: Perform cumulative correctness review**

Review the full range from the design commit through `HEAD`:

```powershell
git diff 5365374^..HEAD -- samples/WpfSampleApp src/XamlMcp.Wpf tests/XamlMcp.Wpf.Tests docs/roadmap.md docs/framework-feature-matrix.md docs/specs/2026-07-19-m16-wpf-control-matrix-design.md docs/specs/2026-07-19-wpf-control-matrix-findings.md
```

Check every silent-success path, advertisement predicate, error code, stale-ref use, process
cleanup path, popup reset, and ledger claim. Fix each finding with a focused regression and rerun
the affected gate. Record the review result in the findings document.

- [x] **Step 11: Commit closure documentation and any review fixes**

```powershell
git add -- samples/WpfSampleApp src/XamlMcp.Wpf tests/XamlMcp.Wpf.Tests docs/roadmap.md docs/framework-feature-matrix.md docs/specs/2026-07-19-m16-wpf-control-matrix-design.md docs/specs/2026-07-19-wpf-control-matrix-findings.md
git diff --cached --check
git commit -m "docs(m16): close the WPF control matrix"
```

Ensure unrelated WinUI and local configuration files are not staged.

- [x] **Step 12: Tag the verified milestone**

```powershell
git status --short
git tag m16
git show --stat --oneline --decorate m16
```

Expected: only unrelated pre-existing files remain untracked or modified; `m16` points at the
verified closure commit.
