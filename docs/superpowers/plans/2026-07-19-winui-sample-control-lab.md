# WinUI Sample Control Lab Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (- [ ]) syntax for tracking.

**Goal:** Expand WinUiSampleApp into a public WinUI control gallery and prove every supported WinUI MCP operation through the real server.

**Architecture:** The existing unpackaged sample remains the production integration target. A sample-specific process fixture launches the same Debug UI in hidden mode and connects a real McpClient; focused live tests drive stable named controls and assert visible state. WinUiTestHost retains lifecycle and authentication edge cases.

**Tech Stack:** C# 13, .NET 10 tests, WinUI 3 / Windows App SDK 2.3.1, XAML, xUnit 2.9.3, ModelContextProtocol 1.4.1.

## Global Constraints

- Keep Windows App SDK at 2.3.1.
- Keep net10.0-windows10.0.26100.0 with Windows 10 1809 as the minimum OS.
- Keep the sample self-contained, unpackaged, and win-x64; add no package identity or MSIX work.
- Attach XamlMcp only in Debug builds.
- Preserve protocol v1 and assert typed gaps for unsupported WinUI operations.
- Keep every live-test target's x:Name stable.
- Keep WinUiTestHost focused on lifecycle, auth, reconnect, dispatcher, and shutdown tests.
- Use test-first red/green cycles and commit each completed task.

## File map

- Modify samples/WinUiSampleApp/App.xaml for application resources and reusable card styles.
- Modify samples/WinUiSampleApp/App.xaml.cs for main/secondary window registration and hidden mode.
- Modify samples/WinUiSampleApp/MainWindow.xaml for the public gallery.
- Modify samples/WinUiSampleApp/MainWindow.xaml.cs for observable behavior and the native dialog.
- Create samples/WinUiSampleApp/SecondaryWindow.xaml and SecondaryWindow.xaml.cs.
- Create samples/WinUiSampleApp/Resources/GalleryResources.xaml.
- Create samples/WinUiSampleApp/Assets/fixture.bin.
- Modify tests/XamlMcp.WinUI.Tests/Live/WinUiProcessFixture.cs to launch host or sample.
- Create tests/XamlMcp.WinUI.Tests/Live/WinUiSampleMcpFixture.cs.
- Create tests/XamlMcp.WinUI.Tests/Live/LiveWinUiSampleTests.cs.
- Modify tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj for sample build order.
- Modify tests/XamlMcp.WinUI.Tests/Live/WinUiDriverLiveTests.cs to drive the public sample.
- Modify README.md with gallery and verification commands.

---

### Task 1: Launch the public sample through a real MCP client

**Files:**
- Modify: tests/XamlMcp.WinUI.Tests/Live/WinUiProcessFixture.cs
- Create: tests/XamlMcp.WinUI.Tests/Live/WinUiSampleMcpFixture.cs
- Create: tests/XamlMcp.WinUI.Tests/Live/LiveWinUiSampleTests.cs
- Modify: tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj
- Modify: samples/WinUiSampleApp/App.xaml.cs

**Interfaces:**
- Consumes: WinUiProcessFixture.StartAsync and McpClient.
- Produces: WinUiProcessFixture.StartSampleAsync, WinUiSampleMcpFixture.Client, and collection winui-sample-matrix.

- [x] **Step 1: Write the failing launch test**

~~~csharp
internal sealed class WinUiSampleFactAttribute : FactAttribute
{
    public WinUiSampleFactAttribute()
    {
#if !DEBUG
        Skip = "WinUiSampleApp attaches XamlMcp only in Debug builds.";
#endif
    }
}

[Collection(WinUiSampleMcpFixture.CollectionName)]
public sealed class LiveWinUiSampleTests(WinUiSampleMcpFixture fixture)
{
    [WinUiSampleFact]
    public async Task Sample_Should_Attach_Through_The_Real_Mcp_Server()
    {
        var apps = await LiveWinUiMcpTests.CallText(fixture.Client, "list-apps");
        Assert.Contains($"\"pid\":{fixture.ProcessId}", apps.Replace(" ", ""), StringComparison.Ordinal);
        var tree = await fixture.TreeAsync();
        Assert.Contains("counterText", tree.ToString(), StringComparison.Ordinal);
    }
}
~~~

- [x] **Step 2: Run the test to verify RED**

~~~powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj -c Debug --no-restore --filter "FullyQualifiedName~LiveWinUiSampleTests.Sample_Should_Attach"
~~~

Expected: compile failure because WinUiSampleMcpFixture and StartSampleAsync do not exist.

- [x] **Step 3: Implement the fixture and hidden launch**

Add this process-fixture seam, using its existing repo-root and configuration helpers:

~~~csharp
public static Task<WinUiProcessFixture> StartSampleAsync(bool hidden = true, bool connect = false)
    => StartAsync(connect, OutputPath("samples", "WinUiSampleApp", "WinUiSampleApp.exe"), hidden);
~~~

WinUiSampleMcpFixture.InitializeAsync starts the sample, creates the stdio MCP client with the
fixture discovery directory, calls attach with the process PID, and exposes TreeAsync. Dispose the
MCP client before the process fixture. Add the sample project as a non-copying project reference and
build it in BuildLiveWinUiDependencies.

In App.OnLaunched, move the window off-screen after the root loads when command-line arguments
contain --hidden. Visible and hidden launches use the same MainWindow and handlers.

- [x] **Step 4: Run focused Debug test and Release build**

~~~powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj -c Debug --no-restore --filter "FullyQualifiedName~LiveWinUiSampleTests.Sample_Should_Attach"
dotnet build samples/WinUiSampleApp/WinUiSampleApp.csproj -c Release --no-restore
~~~

Expected: one passing test and a warning-free Release build.

- [x] **Step 5: Commit**

~~~powershell
git add -- samples/WinUiSampleApp/App.xaml.cs tests/XamlMcp.WinUI.Tests/Live/WinUiProcessFixture.cs tests/XamlMcp.WinUI.Tests/Live/WinUiSampleMcpFixture.cs tests/XamlMcp.WinUI.Tests/Live/LiveWinUiSampleTests.cs tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj
git commit -m "test(winui): launch the public sample through MCP"
~~~

---

### Task 2: Build the named public gallery and inspection surfaces

**Files:**
- Modify: samples/WinUiSampleApp/App.xaml
- Modify: samples/WinUiSampleApp/MainWindow.xaml
- Modify: samples/WinUiSampleApp/MainWindow.xaml.cs
- Create: samples/WinUiSampleApp/Resources/GalleryResources.xaml
- Modify: tests/XamlMcp.WinUI.Tests/Live/LiveWinUiSampleTests.cs

**Interfaces:**
- Consumes: WinUiSampleMcpFixture.TreeAsync and production tree/search/ancestors/props/styles/resources tools.
- Produces: the stable named targets defined by the approved design.

- [x] **Step 1: Write the failing gallery contract test**

Require every name below from a flattened visual tree:

~~~csharp
string[] required =
[
    "incrementButton", "counterText", "editableText", "disabledButton", "commandButton", "commandStatus",
    "sampleToggle", "triStateToggle", "modeSwitch", "rangeSlider", "quantityBox",
    "choiceCombo", "singleList", "singleAlpha", "multiList", "multiRed", "multiBlue",
    "detailsExpander", "folderTree",
    "notesText", "suggestText", "editableCombo", "resourceScope", "styledStatus",
    "renderProbe", "sampleScroll", "scrollTail"
];
foreach (var name in required) Assert.True(nodes.ContainsKey(name), $"Missing sample node: {name}");
~~~

Call search by name, type, and text; ancestors on counterText; props for TextBlock.Text; styles for
styledStatus; and resources for LocalAccentBrush, WindowAccentBrush, MergedAccentBrush, and
AppAccentBrush. Search by text for the generated `Documents` and `Reports` TreeView items because
WinUI owns their container names.

- [x] **Step 2: Run and verify RED**

Expected: failure naming disabledButton as the first absent target.

- [x] **Step 3: Implement the gallery**

Create one scrollable two-column card gallery. Keep all sections loaded. The representative
declarations must include:

~~~xml
<CheckBox x:Name="triStateToggle" Content="Three-state toggle" IsThreeState="True" />
<Slider x:Name="rangeSlider" Minimum="0" Maximum="100" Value="25" />
<NumberBox x:Name="quantityBox" Minimum="0" Maximum="10" Value="1" />
<ListBox x:Name="multiList" SelectionMode="Multiple">
  <ListBoxItem x:Name="multiRed" Content="Red" />
  <ListBoxItem x:Name="multiBlue" Content="Blue" />
</ListBox>
<AutoSuggestBox x:Name="suggestText" PlaceholderText="Search a country" />
<ComboBox x:Name="editableCombo" IsEditable="True" Text="Editable choice" />
~~~

Populate suggestions and scroll content in the constructor. Define distinct application, merged,
window, and local resource values. Give styledStatus an explicit style and renderProbe deterministic
dimensions/colors. Resize the AppWindow to 1100 x 800.

- [x] **Step 4: Run inspection test and both builds**

~~~powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj -c Debug --no-restore --filter "FullyQualifiedName~LiveWinUiSampleTests"
dotnet build samples/WinUiSampleApp/WinUiSampleApp.csproj -c Debug --no-restore
dotnet build samples/WinUiSampleApp/WinUiSampleApp.csproj -c Release --no-restore
~~~

- [x] **Step 5: Commit**

~~~powershell
git add -- samples/WinUiSampleApp tests/XamlMcp.WinUI.Tests/Live/LiveWinUiSampleTests.cs
git commit -m "feat(winui): expand the public sample gallery"
~~~

---

### Task 3: Prove every advertised action verb

**Files:**
- Modify: samples/WinUiSampleApp/MainWindow.xaml.cs
- Modify: tests/XamlMcp.WinUI.Tests/Live/LiveWinUiSampleTests.cs

**Interfaces:**
- Consumes: named controls from Task 2 and MCP action/props/set-prop.
- Produces: visible state transitions for all eleven advertised action verbs.

- [x] **Step 1: Write failing action assertions**

~~~csharp
await Action("incrementButton", "invoke");
await AssertProperty("counterText", "Text", "1");
await Action("triStateToggle", "toggle");
await Action("triStateToggle", "toggle");
await AssertProperty("triStateToggle", "IsChecked", null);
await Action("editableText", "value", args: "changed through MCP");
await Action("rangeSlider", "rangeValue", args: "75");
await Action("choiceCombo", "expand");
await Action("choiceCombo", "collapse");
await Action("singleAlpha", "select");
await Action("multiRed", "select");
await Action("multiBlue", "addToSelection");
await Action("multiRed", "removeFromSelection");
await Action("detailsExpander", "expand");
await Action("detailsExpander", "collapse");
await Action("sampleScroll", "scroll", vertical: 80);
await Action("commandButton", "command", commandProperty: "Command");
await AssertProperty("commandStatus", "Text", "ran:sample-42");
~~~

Add typed negative assertions for disabledButton, addToSelection on a ComboBox item, an out-of-range
slider value, and invoke on renderProbe.

- [x] **Step 2: Run and verify RED**

Expected: failure because commandButton does not expose the required command state.

- [x] **Step 3: Implement observable handlers and command**

~~~csharp
private void Increment_Click(object sender, RoutedEventArgs args)
    => counterText.Text = (++_count).ToString(CultureInfo.InvariantCulture);

private sealed class SampleCommand(Action<object?> execute) : ICommand
{
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute(parameter);
    public event EventHandler? CanExecuteChanged { add { } remove { } }
}
~~~

Assign the command and sample-42 parameter to commandButton after InitializeComponent.
Use public control state only; add no test-only API.

- [x] **Step 4: Run the action matrix twice**

Run the focused fact twice. Expected: both runs pass, proving clean process setup and no stale IDs.

- [x] **Step 5: Commit**

~~~powershell
git add -- samples/WinUiSampleApp/MainWindow.xaml.cs tests/XamlMcp.WinUI.Tests/Live/LiveWinUiSampleTests.cs
git commit -m "test(winui): drive the sample action matrix"
~~~

---

### Task 4: Add observation, popup, screenshot, and multi-window behavior

**Files:**
- Modify: samples/WinUiSampleApp/App.xaml.cs
- Modify: samples/WinUiSampleApp/MainWindow.xaml
- Modify: samples/WinUiSampleApp/MainWindow.xaml.cs
- Create: samples/WinUiSampleApp/SecondaryWindow.xaml
- Create: samples/WinUiSampleApp/SecondaryWindow.xaml.cs
- Modify: tests/XamlMcp.WinUI.Tests/Live/LiveWinUiSampleTests.cs

**Interfaces:**
- Consumes: MCP action, set-prop, tree, screenshot, and observation options.
- Produces: observedItems, observationProbe, swappedContentHost, sampleFlyoutContent, and a
  registered secondary root.

- [x] **Step 1: Write failing observation/render tests**

Invoke addObservedItemButton, removeObservedItemButton, changeObservedColorButton,
swapContentButton, openFlyoutButton, and openSecondWindowButton with observe enabled and settleMs
100. Assert structural, property/render, popup, and window journal categories. Request screenshots
for the window, renderProbe, and open sampleFlyoutContent; assert PNG signatures.

- [x] **Step 2: Run and verify RED**

Expected: failure because addObservedItemButton is absent.

- [x] **Step 3: Implement observable surfaces**

Use an ItemsControl for observedItems, replace its collection on add/remove, alternate
observationProbe.Background between two brushes, and replace swappedContentHost.Content with a new
named TextBlock on each swap. Toggle a named XAML Popup from openFlyoutButton so the observer can
watch it while closed and every click produces a fresh open transition. In Debug, App prepares and
registers SecondaryWindow before its first activation so the observer can journal window-shown;
Release creates it lazily. Dispose only that registration on close. SecondaryWindow exposes
secondaryRoot, secondaryStatus, and closeSecondaryButton.

- [x] **Step 4: Run focused facts twice**

Expected: every observation and screenshot fact passes twice without stale snapshots or leaked
windows/popups.

- [x] **Step 5: Commit**

~~~powershell
git add -- samples/WinUiSampleApp tests/XamlMcp.WinUI.Tests/Live/LiveWinUiSampleTests.cs
git commit -m "feat(winui): add observable sample surfaces"
~~~

---

### Task 5: Prove assets, typed gaps, Driver behavior, publish output, and docs

**Files:**
- Create: samples/WinUiSampleApp/Assets/fixture.bin
- Modify: samples/WinUiSampleApp/MainWindow.xaml
- Modify: samples/WinUiSampleApp/MainWindow.xaml.cs
- Modify: tests/XamlMcp.WinUI.Tests/Live/LiveWinUiSampleTests.cs
- Modify: tests/XamlMcp.WinUI.Tests/Live/WinUiDriverLiveTests.cs
- Modify: README.md

**Interfaces:**
- Consumes: unpackaged assets, native Win32 file dialog, MCP disabled-capability gates, Driver tools.
- Produces: exact text/binary asset proof and public sample Driver target.

- [x] **Step 1: Write failing asset, typed-gap, and Driver assertions**

Require fixture.txt and fixture.bin, compare exact bytes, and exercise missing, traversal,
low-byte-cap, and unsupported-scheme errors. Assert UnsupportedCapability for logical tree,
pseudo-class, style-class search, input, and input-raw. Point the opt-in Driver test at
WinUiProcessFixture.StartSampleAsync and target openDialogButton.

- [x] **Step 2: Run and verify RED**

Expected: asset test fails because fixture.bin is absent; Driver target lookup fails because
openDialogButton is absent.

- [x] **Step 3: Add deterministic assets and native dialog**

Add an eight-byte binary fixture: 00 01 02 03 FC FD FE FF. Reuse the bounded GetOpenFileNameW
pattern from WinUiTestHost, owned by the sample HWND. Update dialogStatus to dialog-opening, the
selected path, or dialog-cancelled:<code>.

- [x] **Step 4: Document and verify a fresh publish**

Document visible launch and focused test commands:

~~~powershell
dotnet run --project samples/WinUiSampleApp -c Debug -p:Platform=x64
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj -c Debug --filter FullyQualifiedName~LiveWinUiSampleTests
~~~

Publish to a fresh GUID directory under artifacts/winui-sample. Assert the executable, XBF, PRI,
Assets/fixture.txt, and Assets/fixture.bin; launch only the published executable. Delete the fresh
publish directory after success and retain it on failure.

The accepted proof uses a Release, unpackaged, self-contained `win-x64` publish with
`-p:Platform=x64 -p:WindowsPackageType=None`. Debug MCP behavior is exercised from the unpacked
development output by the live sample suite.

- [x] **Step 5: Run final verification and commit**

~~~powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj -c Debug --no-restore
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj -c Release --no-restore
& ./research/M14.WinUI.Spikes/verify-contract-ledger.ps1
git diff --check
git add -- samples/WinUiSampleApp tests/XamlMcp.WinUI.Tests README.md
git commit -m "feat(winui): complete the sample control lab"
~~~

Expected: both suites pass with only documented skips; the ledger hash matches; diff check is clean.
