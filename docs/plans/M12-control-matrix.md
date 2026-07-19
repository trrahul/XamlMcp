# M12 — Control-Interaction Matrix over SampleApp — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Prove (or document as typed gaps) the agent's interaction semantics across Avalonia's
control library, driven through the real MCP stack against SampleApp.

**Architecture:** SampleApp grows a menu bar + `TabControl` of themed pages (staying a
presentable public sample); a class fixture boots it `--headless` once and a live matrix suite
drives every (control × pattern) cell through McpClient → stdio server → pipe → agent. A
parallel in-proc headless suite runs the same control shapes on **both** Avalonia lines, where
automation-peer differences actually live (live-process fixtures stay pinned to 11.3.18 per the
TestHost precedent). Cell outcomes land in a findings doc — every cell **passes or is a
documented gap asserted as a typed error**; silent no-ops are failures.

**Tech Stack:** Avalonia 11.3.18 (SampleApp) / 11.3.18+12.1.0 (in-proc), xunit,
ModelContextProtocol SDK client, existing `LiveMcpSupport` + `HeadlessFixture` harnesses.

## Global Constraints

- Existing SampleApp control names must survive unchanged (`heading`, `incrementButton`,
  `counterText`, `inputBox`, `optionCheck`, `volumeSlider`, `fruitList`, `flyoutButton`,
  `flyoutContent`, `commandButton`, `commandStatus`) — `LiveSampleAppTests` drives them by name.
- SampleApp stays pinned to Avalonia **11.3.18** and takes **no new package dependencies**
  (DataGrid lives in `Avalonia.Controls.DataGrid` → excluded, recorded in the findings doc).
- Both-line rule: `dotnet test` and `dotnet test -p:AvaloniaTestVersion=12.1.0` green at every
  commit; the in-proc matrix (T7) is the vehicle for genuine 12.x peer coverage.
- **Discover-and-pin rule:** planned assertions state the *desired* semantics. When a cell's
  real behavior differs (a peer without the provider, a popup that headless input can't open),
  the executor pins the *actual* typed behavior in the test (`cannot-*`/typed error — never a
  silent no-op), records the cell in `docs/specs/2026-07-19-control-matrix-findings.md`, and
  notes the deviation on the task checkbox. A cell that mutates nothing AND throws nothing is a
  bug — stop and investigate, do not pin it.
- Commit cadence per governance; no AI signatures/trailers in commits.

## File Structure

- Modify: `samples/SampleApp/MainWindow.axaml` (+ `.axaml.cs`) — shell restructure + pages.
- Create: `tests/XamlMcp.Tests/EndToEnd/SampleAppFixture.cs` — one boot per collection.
- Create: `tests/XamlMcp.Tests/EndToEnd/LiveControlMatrixTests.cs` — the live matrix.
- Create: `tests/XamlMcp.Tests/Interaction/ControlPatternMatrixTests.cs` — both-line in-proc matrix.
- Create: `docs/specs/2026-07-19-control-matrix-findings.md` — the cell ledger.
- Modify: `docs/roadmap.md` — status row at close.

---

### Task 1 [inline]: SampleApp shell + pages

**Files:** Modify `samples/SampleApp/MainWindow.axaml`, `samples/SampleApp/MainWindow.axaml.cs`.

**Interfaces produced:** control names consumed by every later task —
`sections` (TabControl), tabs `basicsTab`/`selectionTab`/`treeTab`/`textTab`/`pickersTab`/`scrollTab`;
`mainMenu`, `menuFile`, `menuFileNew`, `menuStatus`; `contextTarget` (Border with ContextMenu, item `contextCopy`);
`fruitCombo`, `multiList` (SelectionMode=Multiple, items `Red/Green/Blue/Yellow`);
`folderTree` (`docsNode`>`reportsNode`(leafs), `picturesNode`), `detailsExpander`,
`darkSwitch`, `sizeSmall`/`sizeLarge` (RadioButtons), `triCheck` (IsThreeState);
`notesBox` (AcceptsReturn), `secretBox` (PasswordChar `*`), `searchBox` (AutoCompleteBox),
`quantityBox` (NumericUpDown 0..10);
`datePicker`, `timePicker`;
`scrollHost` (ScrollViewer, tall content incl. `scrollTail` TextBlock), `bigList`
(1000 generated items `Item 0`…`Item 999`, fixed Height so it virtualizes).

- [ ] **Step 1: Rewrite MainWindow.axaml** — DockPanel: `Menu` top, `TabControl x:Name="sections"` fill. `basicsTab` keeps ALL existing controls with their exact names (StackPanel as today). New tabs per the interface list above; complete XAML:

```xml
<Window xmlns="https://github.com/avaloniaui"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        x:Class="SampleApp.MainWindow"
        Width="700" Height="520" Title="XamlMcp Sample">
  <Window.Resources>
    <SolidColorBrush x:Key="AccentBrush" Color="#FF6A5ACD" />
  </Window.Resources>
  <Window.Styles>
    <Style Selector="TextBlock.status">
      <Setter Property="Foreground" Value="{DynamicResource AccentBrush}" />
    </Style>
    <Style Selector="TabItem">
      <Setter Property="FontSize" Value="14" />
    </Style>
  </Window.Styles>
  <DockPanel>
    <Menu x:Name="mainMenu" DockPanel.Dock="Top">
      <MenuItem x:Name="menuFile" Header="_File">
        <MenuItem x:Name="menuFileNew" Header="_New note" Click="OnMenuNew" />
        <MenuItem x:Name="menuFileExit" Header="E_xit" IsEnabled="False" />
      </MenuItem>
      <MenuItem x:Name="menuHelp" Header="_Help">
        <MenuItem x:Name="menuHelpAbout" Header="_About" Click="OnMenuAbout" />
      </MenuItem>
    </Menu>
    <TextBlock x:Name="menuStatus" DockPanel.Dock="Bottom" Margin="16,4" Text="(menu not used)" />
    <TabControl x:Name="sections" Margin="8">
      <TabItem x:Name="basicsTab" Header="Basics">
        <StackPanel Margin="8" Spacing="8">
          <TextBlock x:Name="heading" Classes="status" Text="XamlMcp sample - drive me from an AI client" />
          <StackPanel Orientation="Horizontal" Spacing="8">
            <Button x:Name="incrementButton" Content="Increment" Click="OnIncrement" />
            <TextBlock x:Name="counterText" Text="0" VerticalAlignment="Center" />
          </StackPanel>
          <TextBox x:Name="inputBox" Watermark="Type here (input tool: kind=type)" />
          <CheckBox x:Name="optionCheck" Content="Toggle me (action tool: toggle)" />
          <Slider x:Name="volumeSlider" Minimum="0" Maximum="100" Value="25" />
          <ListBox x:Name="fruitList" SelectionMode="Single">
            <ListBoxItem Content="Apple" />
            <ListBoxItem Content="Banana" />
            <ListBoxItem Content="Cherry" />
          </ListBox>
          <Button x:Name="flyoutButton" Content="Open flyout (popup journal)" Click="OnFlyout">
            <FlyoutBase.AttachedFlyout>
              <Flyout>
                <TextBlock x:Name="flyoutContent" Text="A transient popup" />
              </Flyout>
            </FlyoutBase.AttachedFlyout>
          </Button>
          <Button x:Name="commandButton" Content="Run command" Command="{Binding RunCommand}" CommandParameter="sample-42" />
          <TextBlock x:Name="commandStatus" Text="(command not run)" />
        </StackPanel>
      </TabItem>
      <TabItem x:Name="selectionTab" Header="Selection">
        <StackPanel Margin="8" Spacing="8">
          <TextBlock Text="Selection patterns: select / addToSelection / removeFromSelection" />
          <ComboBox x:Name="fruitCombo" PlaceholderText="Pick a fruit">
            <ComboBoxItem Content="Apple" />
            <ComboBoxItem Content="Banana" />
            <ComboBoxItem Content="Cherry" />
          </ComboBox>
          <ListBox x:Name="multiList" SelectionMode="Multiple">
            <ListBoxItem Content="Red" />
            <ListBoxItem Content="Green" />
            <ListBoxItem Content="Blue" />
            <ListBoxItem Content="Yellow" />
          </ListBox>
        </StackPanel>
      </TabItem>
      <TabItem x:Name="treeTab" Header="Tree &amp; toggles">
        <StackPanel Margin="8" Spacing="8">
          <TreeView x:Name="folderTree">
            <TreeViewItem x:Name="docsNode" Header="Documents">
              <TreeViewItem x:Name="reportsNode" Header="Reports">
                <TreeViewItem Header="Q1.pdf" />
                <TreeViewItem Header="Q2.pdf" />
              </TreeViewItem>
            </TreeViewItem>
            <TreeViewItem x:Name="picturesNode" Header="Pictures" />
          </TreeView>
          <Expander x:Name="detailsExpander" Header="Details">
            <TextBlock x:Name="detailsText" Text="Hidden until expanded" />
          </Expander>
          <ToggleSwitch x:Name="darkSwitch" OnContent="Dark" OffContent="Light" />
          <StackPanel Orientation="Horizontal" Spacing="12">
            <RadioButton x:Name="sizeSmall" GroupName="size" Content="Small" IsChecked="True" />
            <RadioButton x:Name="sizeLarge" GroupName="size" Content="Large" />
          </StackPanel>
          <CheckBox x:Name="triCheck" Content="Tri-state" IsThreeState="True" />
        </StackPanel>
      </TabItem>
      <TabItem x:Name="textTab" Header="Text &amp; numbers">
        <StackPanel Margin="8" Spacing="8">
          <TextBox x:Name="notesBox" AcceptsReturn="True" Height="70" Watermark="Multi-line notes" />
          <TextBox x:Name="secretBox" PasswordChar="*" Watermark="Password" />
          <AutoCompleteBox x:Name="searchBox" Watermark="Search a country" />
          <NumericUpDown x:Name="quantityBox" Minimum="0" Maximum="10" Value="1" />
        </StackPanel>
      </TabItem>
      <TabItem x:Name="pickersTab" Header="Pickers">
        <StackPanel Margin="8" Spacing="8">
          <Border x:Name="contextTarget" Background="#22000000" Padding="12" CornerRadius="4">
            <Border.ContextMenu>
              <ContextMenu>
                <MenuItem x:Name="contextCopy" Header="Copy" Click="OnContextCopy" />
              </ContextMenu>
            </Border.ContextMenu>
            <TextBlock Text="Right-click me (context menu)" />
          </Border>
          <DatePicker x:Name="datePicker" />
          <TimePicker x:Name="timePicker" />
        </StackPanel>
      </TabItem>
      <TabItem x:Name="scrollTab" Header="Scroll">
        <Grid RowDefinitions="*,*" Margin="8">
          <ScrollViewer x:Name="scrollHost" Grid.Row="0" Height="120">
            <StackPanel>
              <TextBlock Text="Top of the scroll host" />
              <Border Height="600" />
              <TextBlock x:Name="scrollTail" Text="Bottom of the scroll host" />
            </StackPanel>
          </ScrollViewer>
          <ListBox x:Name="bigList" Grid.Row="1" Height="140" />
        </Grid>
      </TabItem>
    </TabControl>
  </DockPanel>
</Window>
```

- [ ] **Step 2: Code-behind additions** in `MainWindow.axaml.cs` (keep existing members):

```csharp
// in the constructor, after InitializeComponent():
searchBox.ItemsSource = new[] { "Austria", "Australia", "Belgium", "Brazil", "Canada" };
bigList.ItemsSource = Enumerable.Range(0, 1000).Select(i => $"Item {i}").ToList();

// new handlers:
private void OnMenuNew(object? sender, RoutedEventArgs e) => menuStatus.Text = "menu:new";
private void OnMenuAbout(object? sender, RoutedEventArgs e) => menuStatus.Text = "menu:about";
private void OnContextCopy(object? sender, RoutedEventArgs e) => menuStatus.Text = "menu:copy";
```

- [ ] **Step 3:** `dotnet build`; run `dotnet test --filter "FullyQualifiedName~LiveSampleAppTests"` — the existing e2e must stay green (names preserved). Then both full legs.
- [ ] **Step 4: Commit** — `feat(sample): menu bar + tabbed control pages for the M12 interaction matrix`.

---

### Task 2 [inline]: Live matrix fixture + tab-selection cells

**Files:** Create `tests/XamlMcp.Tests/EndToEnd/SampleAppFixture.cs`,
`tests/XamlMcp.Tests/EndToEnd/LiveControlMatrixTests.cs`.

**Interfaces produced (consumed by T3-T6):**
`SampleAppFixture : IAsyncLifetime` with `McpClient Client`, `Task<JsonElement> Tree()`,
`Task<long> SnapshotId()`; test-side helpers on the class:
`Task<(long Snap, int Node)> Find(string name)` (fresh tree each call),
`Task<string> Prop(string name, string property)` (props filter → value text),
`Task Action(string name, string pattern, string? args = null)`,
`Task Click(string name)`, `Task SelectTab(string tabName)`.
All built on `LiveMcpSupport.CallText`.

- [ ] **Step 1:** `SampleAppFixture` — boots SampleApp once for the collection:

```csharp
using System.Diagnostics;
using ModelContextProtocol.Client;
using XamlMcp.Tests.Mcp;
using Xunit;
using static XamlMcp.Tests.Mcp.LiveMcpSupport;

namespace XamlMcp.Tests.EndToEnd;

/// <summary>One SampleApp (headless) + one MCP server + one attach, shared by the matrix suite.</summary>
public sealed class SampleAppFixture : IAsyncLifetime
{
    private TempDiscoveryDirectory? _discovery;
    private Process? _app;

    public McpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _discovery = new TempDiscoveryDirectory();
        var repoRoot = LocateRepoRoot();
        var appDll = Path.Combine(repoRoot, "samples", "SampleApp", "bin",
#if DEBUG
            "Debug",
#else
            "Release",
#endif
            "net10.0", "SampleApp.dll");
        var serverDll = BuildOutputPath(repoRoot, "src", "XamlMcp.Server", "XamlMcp.Server.dll");

        var startInfo = new ProcessStartInfo("dotnet", $"\"{appDll}\" --headless")
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        startInfo.Environment["XAML_MCP"] = "1";
        startInfo.Environment["XAML_MCP_DIR"] = _discovery.Path;
        _app = Process.Start(startInfo) ?? throw new InvalidOperationException("SampleApp failed to start.");
        await PollForFileAsync(Path.Combine(_discovery.Path, $"{_app.Id}.json"), TimeSpan.FromSeconds(15));

        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "xamlmcp-matrix",
            Command = "dotnet",
            Arguments = [serverDll],
            EnvironmentVariables = new Dictionary<string, string?> { ["XAML_MCP_DIR"] = _discovery.Path },
        });
        Client = await McpClient.CreateAsync(transport);
        await CallText(Client, "attach", new() { ["pid"] = _app.Id });
    }

    public async Task DisposeAsync()
    {
        if (Client is not null) await Client.DisposeAsync();
        try { _app?.Kill(entireProcessTree: true); _app?.WaitForExit(5000); }
        catch (InvalidOperationException) { }
        _discovery?.Dispose();
    }
}

[CollectionDefinition("sample-app-matrix")]
public sealed class SampleAppMatrixCollection : ICollectionFixture<SampleAppFixture>;
```

- [ ] **Step 2:** `LiveControlMatrixTests` skeleton in `[Collection("sample-app-matrix")]` with the shared helpers (complete bodies):

```csharp
private async Task<(long Snap, int Node)> Find(string name)
{
    var tree = JsonDocument.Parse(await CallText(_fx.Client, "tree")).RootElement;
    return (tree.GetProperty("snapshotId").GetInt64(), RequireNodeId(tree, name));
}

private async Task<string> Prop(string name, string property)
{
    var (snap, node) = await Find(name);
    var props = JsonDocument.Parse(await CallText(_fx.Client, "props",
        new() { ["snapshotId"] = snap, ["nodeId"] = node, ["filter"] = property })).RootElement;
    foreach (var row in props.GetProperty("properties").EnumerateArray())
        if (row.GetProperty("name").GetString() == property)
            return row.GetProperty("value").TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
    return "<missing>";
}

private async Task Action(string name, string pattern, string? args = null)
{
    var (snap, node) = await Find(name);
    var call = new Dictionary<string, object?>
    { ["snapshotId"] = snap, ["nodeId"] = node, ["pattern"] = pattern, ["settleMs"] = 0 };
    if (args is not null) call["args"] = args;
    await CallText(_fx.Client, "action", call);
}

private Task Click(string name) => Input(name, "click");

private async Task Input(string name, string kind, string? text = null)
{
    var (snap, node) = await Find(name);
    var call = new Dictionary<string, object?>
    { ["snapshotId"] = snap, ["nodeId"] = node, ["kind"] = kind, ["settleMs"] = 0 };
    if (text is not null) call["text"] = text;
    await CallText(_fx.Client, "input", call);
}

private Task SelectTab(string tabName) => Action(tabName, "select");
```

- [ ] **Step 3: First cells** — TabControl selection (every later family depends on it):

```csharp
[Fact]
public async Task Selecting_A_TabItem_Should_Switch_The_Visible_Page()
{
    await SelectTab("selectionTab");
    Assert.Equal("True", await Prop("selectionTab", "IsSelected"));
    await SelectTab("basicsTab");
    Assert.Equal("True", await Prop("basicsTab", "IsSelected"));
}
```

- [ ] **Step 4:** run, green, commit — `test(matrix): SampleApp collection fixture + tab-selection cells`.

---

### Task 3 [subagent]: Selection family (ComboBox, multi-select ListBox)

**Files:** Modify `tests/XamlMcp.Tests/EndToEnd/LiveControlMatrixTests.cs`.
**Consumes:** T2 helpers. Every test starts `await SelectTab("selectionTab");`.

- [x] Cell: ComboBox expand opens the dropdown popup — after `Action("fruitCombo", "expand")`, `Prop("fruitCombo", "IsDropDownOpen") == "True"`, and a fresh `tree` contains a `ComboBoxItem` with text `Banana` (popup root). (Used `search` type=ComboBoxItem/text=Banana instead of `tree`-scanning, per the task's own example — same effect: popup content only exists while open.)
- [x] Cell: selecting a ComboBoxItem while open — search text `Banana` scoped to type `ComboBoxItem`, `action select` on it, then `Prop("fruitCombo", "SelectedIndex") == "1"`.
- [x] Cell: ComboBox collapse — `Action("fruitCombo", "collapse")`, `IsDropDownOpen == "False"`.
- [x] Cell: multi-select — `select` on `Red`'s item, `addToSelection` on `Blue`'s item → both items' `IsSelected == "True"`; `removeFromSelection` on `Red`'s → `False`/`True`.
- [x] Both legs green; commit `test(matrix): selection family cells`. All four cells passed as desired on first try — no discover-and-pin gaps, no findings-doc rows needed.

---

### Task 4 [subagent]: Toggle, range, and text families

**Files:** Modify `LiveControlMatrixTests.cs`. Tabs: `treeTab` / `textTab`.

- [x] Cell: TreeViewItem expand/collapse — `expand` on `docsNode` → `Prop("docsNode","IsExpanded") == "True"`; nested `reportsNode` expand; `collapse` reverses. Deviation: `action expand` on a TreeViewItem is a documented `cannot-execute` gap (peer has no `IExpandCollapseProvider`, confirmed live) — pinned the typed error, then drove the actual expand/collapse via `set-prop IsExpanded`, matching the plan's own discover-and-pin rule. Findings row added.
- [x] Cell: TreeViewItem select — `select` on `picturesNode` → `IsSelected == "True"`. Deviation: same peer gap as above (`select` also `cannot-execute`); pinned + `set-prop IsSelected` as the working path. Findings row added.
- [x] Cell: Expander — `expand` on `detailsExpander` → `IsExpanded == "True"`; collapse back. No gap: `ExpanderAutomationPeer` does implement `IExpandCollapseProvider` (confirmed live and in `_reference/Avalonia-11`) — passes as desired, no findings row needed.
- [x] Cell: ToggleSwitch — `toggle` flips `IsChecked` `False→True→False`. Passed as desired.
- [x] Cell: RadioButton — `select` on `sizeLarge` → `IsChecked == "True"` and `sizeSmall` `False`. No gap: `select` works directly (`RadioButtonAutomationPeer` implements `ISelectionItemProvider`) — the plan's speculative `toggle` fallback was not needed.
- [x] Cell: tri-state CheckBox — three `toggle`s cycle `IsChecked` `False→True→<indeterminate>→False` (plan text said `True→<null>→False`; confirmed live the actual starting value is `False` since XAML never sets `IsChecked` on `triCheck`, so the full 3-toggle cycle is `False→True→null→False`). Indeterminate's wire text is `""` (`ValueKind.Null`, `text` omitted per the null-omitting profile) — pinned as predicted.
- [x] Cell: Slider rangeValue (Basics tab) — `Action("volumeSlider","rangeValue","60")` → `Prop Value == "60"`; reset to `25` after. Passed as desired.
- [x] Cell: NumericUpDown — discovered path used: `rangeValue 5` is a documented `cannot-execute` gap (11.3.18 has no dedicated NumericUpDown automation peer); `set-prop Value` (not the inner-TextBox `value` pattern the plan suggested as the alternative) is the working path, and is simpler/more direct. Findings row added.
- [x] Cell: multi-line TextBox — `input type` `"line1"` after focusing via click → `Text` contains `line1`; `set-prop Text` (owner `TextBlock`) round-trip to `"reset"` confirmed. Passed as desired; findings row added noting `input type` requires an explicit node ref (a ref-less call targets the root TopLevel, not keyboard focus) as a usage note for manual driving.
- [x] Cell: password box discipline — `set-prop Text` round-trips functionally (asserted); **recorded in the findings doc**: `props`/`search` read-back of `Text` on the `PasswordChar` box returns **plain clear text**, unmasked — flagged prominently as "REVIEW AT T8 GATE: masked-read discipline", no assertion blesses it.
- [x] Both legs green; commit `test(matrix): toggle, range, and text family cells`. Deviation: also discovered and fixed an infrastructure gap — expanding both `docsNode` and its nested `reportsNode` permanently deepens the real Avalonia visual tree (item realization isn't undone by collapse), which crashes the shared `Find()` helper's bare `tree` call server-side (`JsonException`, depth > System.Text.Json's default 64) for the rest of the shared live SampleApp's lifetime. Rewrote `LiveControlMatrixTests.Find()` to resolve nodes via `search` (flat response, immune to the depth cap) instead of bare `tree`, protecting every cell in the file, not just T4's. Recorded as its own findings row. Commit staged only the files this task touched (`tests/XamlMcp.Tests/EndToEnd/LiveControlMatrixTests.cs`, `docs/specs/2026-07-19-control-matrix-findings.md`) rather than a blanket `git add tests docs`, since the working tree had unrelated concurrent-session changes under `docs/` (other milestones) at commit time.

---

### Task 5 [inline]: Popup-hosted family (menus, context menu, pickers, autocomplete)

**Files:** Modify `LiveControlMatrixTests.cs`. The fragile group — separate TopLevels.

- [x] Cell: menu bar — MenuItem peers are provider-less (T7), so the discovered drive is routed
  clicks with check-then-act state helpers (`OpenMenu`/`EnsureMenuClosed`: a top-level press
  TOGGLES, and window-level Escape only reaches the handler when focus sits inside the menu);
  routed click on `menuFileNew` → `menu:new`. Debugging this cell's order-dependence surfaced a
  real product bug — pointer input hit-tested the compositor's stale server-side scene after
  settleMs:0 mutations — fixed in `InputService` (failing test first; see the findings ledger).
- [x] Cell: disabled MenuItem — `invoke` on `menuFileExit` is a typed `cannot-execute` and the
  Click handler never fires; enabled-leaf `invoke` equally typed (provider-less both lines).
- [x] Cell: context menu — routed right-click raises `ContextRequested` and opens the menu;
  `contextCopy` click → `menu:copy`. No gap.
- [x] Cell: AutoCompleteBox — type must target the template's inner TextBox (bubbling goes up);
  typed "Au" opens suggestions, `select` on the `Austria` ListBoxItem commits to `Text`.
- [x] Cell: DatePicker/TimePicker — `expand` is a typed `cannot-execute` on both (value-only
  peers, T7 pin); documented gap.
- [x] Both legs green; commit `test(matrix): popup-hosted family cells (+ documented gaps)`.

---

### Task 6 [subagent]: Scroll + virtualization identity

**Files:** Modify `LiveControlMatrixTests.cs`. Tab: `scrollTab`.

- [x] Cell: ScrollViewer — `action scroll` with `scrollVertical: 100` on `scrollHost` → `Prop("scrollHost","Offset")` changed from initial (capture before/after); `scrollTail` present in tree either way (visual tree ≠ viewport). Works exactly as speculated; wire args confirmed percent-based (0..100, UIA `SetScrollPercent` semantics), not a pixel/line delta.
- [x] Cell: virtualized list realization — deviation (discover-and-pin, bug found and fixed): `action scroll` on `bigList` (a `ListBox`, `ItemsControl`-backed) was a **silent no-op** — `ItemsControlAutomationPeer.Scroll/SetScrollPercent` forward through a private `_scroller` field that only the class's own dead `Scroller` property would populate, on both Avalonia lines (`_reference/Avalonia{-11}/.../ItemsControlAutomationPeer.cs`). Fixed in `ActionService.Scroll` to report a typed `cannot-execute` for any `ItemsControlAutomationPeer` instead of no-opping (see `ActionServiceTests.Calling_Scroll_On_A_ListBox_Should_Report_Cannot_Execute_Instead_Of_Silently_No_Opping`, in-proc, both lines). `input kind=wheel` is the working alternative — a real `PointerWheelChanged` that `ScrollContentPresenter` handles directly. Before scrolling, `search` for `ListBoxItem` text `Item 999` (not `Item 990` — a single wheel-clamp-to-bottom only realizes the last few rows that fit the viewport, not the whole tail) finds no match (unrealized); after one large-delta `input wheel` on `bigList`, it's found. Recorded in the findings doc.
- [x] Cell: node identity across recycling — capture the node id of `Item 0`'s container before scrolling to the bottom; after scroll, re-query: discovered semantics — `NodeRegistry.Resolve` checks `SnapshotId` equality against a single monotonic `CurrentSnapshotId` before ever looking at the node id, so reusing the OLD ref after ANY later `search`/`tree` call is *always* a typed `stale-snapshot` error, deterministically, never a silent stale-content read — the fresh ref from the later search resolves normally and reads the recycled container's live content. Recorded in the findings doc.
- [x] Both legs green; commit `test(matrix): scroll + virtualization cells`. Deviation: also required a product bug fix (`test(action): failing test...` + `fix(action): report cannot-execute...`), committed separately before the matrix commit per the failing-test-then-fix pattern.

---

### Task 7 [subagent]: In-proc both-line peer matrix

**Files:** Create `tests/XamlMcp.Tests/Interaction/ControlPatternMatrixTests.cs`.
**Consumes:** `HeadlessFixture.Dispatch`, `NodeRegistry`, `ActionService`, `PropertyService`
(same shape as `ActionServiceTests`).

Purpose: the live matrix runs against an 11.3.18 SampleApp; THIS suite runs the same control
shapes in-proc on **both** lines, pinning each control's advertised pattern set so an
Avalonia-12 peer regression fails the 12.1.0 leg.

- [x] One `[Fact]` (chosen over `[Theory]`: all controls share one Window/dispatch so parented
  peers - ComboBoxItem inside its ComboBox, etc. - materialize the same shape a real app
  produces; a per-case Theory would need to rebuild that tree per case) looping over (control,
  expected patterns) covering: Button, CheckBox (incl. three-state), ToggleSwitch, RadioButton,
  TextBox, Slider, NumericUpDown, ComboBox, ComboBoxItem, ListBox, ListBoxItem, TabControl,
  TabItem, TreeView, TreeViewItem, Expander, Menu, MenuItem, ScrollViewer, DatePicker,
  TimePicker, AutoCompleteBox. Asserts `props.Patterns` (minus `command`, excluded per-comment:
  Button/MenuItem always register a static ICommand-typed property regardless of binding) equals
  the pinned set. Pins filled from `_reference/Avalonia{-11}` peer source, confirmed by running
  both legs; three real 11-vs-12 differences found and pinned per-line: TreeViewItem gains
  `ISelectionItemProvider`, NumericUpDown and AutoCompleteBox gain automation peers at all
  (empty on 11.3.18) - see `docs/specs/2026-07-19-control-matrix-findings.md`.
- [x] One dispatch smoke per pattern family in-proc (select a ListBoxItem, rangeValue a Slider,
  toggle a CheckBox) asserting the mutation on the control. Deviation (discover-and-pin):
  "expand a TreeViewItem → IsExpanded true" is not achievable on either line -
  `TreeViewItemAutomationPeer` never implements `IExpandCollapseProvider` - so that smoke instead
  pins the actual typed outcome (`CannotExecute`), recorded in the findings doc.
- [x] Both legs green; commit `test(matrix): in-proc both-line peer pattern pins`.

---

### Task 8 [inline]: Findings ledger + gates

- [x] Write `docs/specs/2026-07-19-control-matrix-findings.md`: the full matrix table —
  control × pattern → `pass` / `gap: <slug + reason>` — from what T2-T7 pinned, plus the
  DataGrid exclusion note and the password-box `props` disclosure verdict (adjudicated:
  by-design, rationale in the ledger).
- [x] Both legs green; `/verify` — 23/23 live pipe drives PASS against TestHost, including the
  stale-scene sequence (settleMs:0 setProp → immediate click still lands) and six typed-error
  probes; session survived all probes.
- [x] Pre-gate adversarial review on the M12-scoped diff; findings fixed or rejected with
  reasons below. `/code-review` + `/codex-review` are user-invoked in this environment and run
  on the same diff at close.
- [x] README: one line in the Sample section mentioning the control pages.
- [x] Roadmap row → `done`; tag `m12` on the closing commit.

### T8 review disposition (pre-gate adversarial pass)

Scope: `git diff m11..HEAD` restricted to M12 surfaces (the interleaved M10/M13 WPF commits are
that milestone's gate, not this one's). Both product fixes (stale-scene flush, ItemsControl
scroll guard) were verified sound against `_reference/` on both lines by the reviewer.

Fixed:

1. **[major] Tree-depth crash untyped/untested/untracked** — the T4-discovered bare-`tree`
   failure past JSON MaxDepth 64 was only prose in the ledger. Now: the exact current wire
   shape (untyped -32603, session survives) is pinned live by
   `Bare_Tree_On_A_Deepened_Visual_Tree_Should_Fail_Untyped_But_Leave_The_Session_Alive`
   (self-contained: deepens the tree itself), and the product fix (bounded default depth /
   typed over-depth error) is tracked in the roadmap's M12 section as an open follow-up
   assigned to M13's desktop protocol stabilization, where the response contract is already
   open. Chosen over an in-gate contract change per change-control (design doc first).
2. **[minor] Input error precedence** — `InputAsync` flushed (resolving the ref's root) before
   validating the mechanism, so `mechanism:"bogus"` + a bad ref reported the ref error.
   Mechanism validation now precedes the flush; pinned by
   `Calling_Input_With_An_Unknown_Mechanism_Should_Report_It_Before_Ref_Resolution`.
3. **[minor] `CloseMenus` was a provable no-op** — a ref-less window-level Escape never reaches
   popups (bubbling goes up; popups are separate TopLevels). Helper deleted; the
   AutoCompleteBox cell now closes its popup via `set-prop IsDropDownOpen=false` and asserts it.
4. **[minor] Flush hygiene** — the abandoned commit task after a flush timeout is now
   fault-observed, and the timeout timer is cancelled on the fast path.
5. **[minor] Widened digest window** — the async-mutate await (flush) admits app jobs into the
   observation window; documented at the `await mutate()` site (same correlated-not-causal
   contract the digest already states).
6. **[nit] `SampleAppFixture` output drain** — `BeginOutput/ErrorReadLine` added so the
   collection-lifetime app can't block on a full stdout pipe.

Accepted/no-change:

7. **[process] Failing-test commit adjacency** — `8f413b7` (failing stale-scene test) is
   separated from its fix `70b0d69` by the parallel session's docs-only `7766f9e`. Recorded
   here; the interleaving was cross-session commit timing, not a workflow choice, and the
   intervening commit is docs-only. The ActionService pair is correctly adjacent.

### T8 review disposition (`/codex-review`, M12-scoped diff)

Verdict FAIL → all findings triaged; fixed items landed failing-test-first.

Fixed:

1. **[HIGH] `props` advertised `scroll` that dispatch always rejects** — the T6 dead-scroller
   guard broke Amendment A2's round trip and its peer-type check falsely blocked custom peers
   forwarding a working `IScrollProvider`. Fixed: the predicate is single-sourced in
   `ActionPatterns.ResolveWorkingScrollProvider`, keyed on the resolved provider object; `props`
   omits `scroll` for dead providers; dispatch keeps the typed `cannot-execute` for callers
   ignoring `props`. `ControlPatternMatrixTests` pins updated (ItemsControl-backed types drop
   `scroll`); new pins `A_Dead_ItemsControl_Scroll_Provider_Should_Not_Be_Advertised` and
   `A_Custom_Peer_With_A_Working_Scroll_Provider_Should_Advertise_And_Dispatch_Scroll`.
   Codex's alternative (forward to the template's real ScrollViewer peer) is recorded in the
   findings ledger as a future enhancement — a mid-gate capability addition would need a design
   amendment first (change control).
2. **[MEDIUM] Raw-only rejections ran after the flush's ref resolution** — `mechanism:"raw"`
   capability and raw-wheel rejections now precede the flush, so a detached/stale ref cannot
   mask `unsupported-capability` (and doomed requests no longer pay a compositor wait). Pinned
   by `Calling_Raw_Wheel_With_A_Bad_Ref_Should_Report_Unsupported_Before_Ref_Resolution`.
3. **[MEDIUM] `SampleAppFixture` leak paths** — an `InitializeAsync` failure after
   `Process.Start` now cleans up (xunit skips `DisposeAsync` when init throws), and
   `DisposeAsync` kills/disposes the app and deletes the discovery directory in `finally`
   blocks so a client-dispose fault cannot leak the child process.

Rejected:

4. **[NIT] Injectable commit-wait seam for testing the 500 ms flush fallback** — rejected: an
   injection seam in `InputService` exists only for a hypothetical fake compositor; the
   timeout path is a two-line best-effort guard whose failure mode (degrade to pre-fix
   behavior) is exactly the shipped m11 behavior, and the fault-observation is covered by the
   `ContinueWith` being unconditional. Complexity outweighs the risk retired.

### T8 review disposition (`/code-review`, 8-angle high-effort pass, M12-scoped diff)

Ten findings survived verification (1 CONFIRMED correctness, 2 documented-semantics, 4 cleanup,
2 accepted design tradeoffs, 1 process).

Fixed (cleanup, behavior-preserving, existing tests cover):

1. `RawInput`'s dead duplicate capability/wheel checks removed (validation lives in
   `InputAsync`, ahead of the flush, single copy of the message).
2. `ActionService.Scroll` restructured to one provider lookup on the happy path with no
   guaranteed-throw `RequireProvider` masquerading as a fallback.
3. `LiveControlMatrixTests`: `Prop`/`Action` delegate to `PropAt`/`ActionAt`; the action-call
   wire shape is single-sourced in `ActionCall` (used by `Action`/`ActionScroll`/`TryAction`/
   `ActionAt`).
4. The two new `ActionServiceTests` use the file's `Snapshot` helper.

Documented (semantics findings, ledger rows added; product changes deferred to design
amendments per change control):

5. **[CONFIRMED] Wrong-item click on recycled virtualized containers** — within one valid
   snapshot, container recycling (including layout run by the input call's own flush) can
   silently retarget a click; inherent to recycling UIs, predates the flush (same race exists
   between any two RPCs). Client guidance + a possible item-identity pin recorded in the
   ledger; candidate for M13 protocol stabilization.
6. **[PLAUSIBLE] Dead-scroller IS-A check misclassifies subclasses that fix the base methods**
   (evaluating `Scroller` / re-implementing `IScrollProvider`) — undetectable from outside;
   residual accepted and documented at the predicate and in the ledger.
7. **[CONFIRMED] Bare `set-prop Text` becomes permanently ambiguous once TextSearch loads** —
   the ambiguity contract working as designed but a real client footgun; ledger row added.

Accepted with rationale:

8. **Unconditional per-pointer-input flush cost** — ≤1 render frame in the common case; the
   500 ms bound is the stalled-loop ceiling, not the typical cost. Move-heavy synthesized
   sequences are rare for AI drivers; a dirty-tracking skip is real complexity against the
   compositor's non-public invalidation state. Revisit only if profiling shows material cost.
9. **Flush timeout degrades silently (no wire signal)** — signaling scene-staleness would be a
   response-contract change; the degraded mode equals shipped m11 behavior. Candidate field
   for a future protocol rev, not an in-gate change.
10. **[process] `eba2e32` bundled several review-finding fixes with their tests** in one
    commit, against the guidelines' failing-test-first pattern for bug fixes. History is not
    rewritten on this repo; recorded here. Later gate fixes (`6c624b6`→`f72a6cc`) followed the
    pattern correctly.

## Self-review notes

- Spec coverage vs the roadmap's M12 section: selection ✓ (T3 + tabs in T2), expand/collapse ✓
  (T3 combo + T4 tree/expander), range ✓ (T4), scroll + virtualization identity ✓ (T6),
  popup-hosted ✓ (T5), text editing incl. password discipline ✓ (T4), toggle family ✓ (T4),
  DataGrid decided-out ✓ (T8 ledger), drag-drop/third-party out of scope (no tasks — correct).
- Both-line requirement satisfied structurally by T7 (live fixtures pinned per TestHost
  precedent — recorded here as the deliberate choice).
- Type consistency: helper signatures in T2 are the ones T3-T6 call; fixture exposes only
  `Client` (helpers live on the test class).
