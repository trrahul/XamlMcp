# XamlMcp.Driver UIA Feasibility Spike Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (inline —
> the spike launches GUI apps on the real desktop and reads their UIA trees; there is no
> parallelizable work and the harness is throwaway). Steps use checkbox (`- [ ]`) syntax.

**Goal:** Record the real UIA trees of Avalonia's native save/open dialogs and a Win32
message box, answering the feasibility questions gating the
[XamlMcp.Driver design](../specs/2026-07-17-xamlmcp-driver-design.md) — output is a
committed findings doc; the harness is throwaway.

**Architecture:** Two tiny programs in the session scratchpad (outside the repo — the
M5.5 rename is executing in the tree): **DialogHost**, a code-only Avalonia app that
opens a save picker / open picker / Win32 MessageBox on command (CLI-arg auto-mode, so no
human clicking is needed) with a dispatcher heartbeat in its window title; and
**UiaDump**, a FlaUI.UIA3 console app that dumps every top-level window of a pid with
ownership chains, control trees, AutomationIds, and pattern support. Recordings run on
both Avalonia lines; conclusions land in `docs/specs/`.

**Tech Stack:** .NET 8, Avalonia 11.3.18 / 12.1.0, FlaUI.UIA3 5.0.0, Win32 P/Invoke.

## Global Constraints

- **The repo is hands-off except the findings doc** — M5.5 is renaming `src/`/`tests/`
  right now. The only repo write is `docs/specs/2026-07-18-driver-uia-spike-findings.md`
  (frozen name), committed **path-scoped** (never `git add -A`), plus checking boxes in
  this plan file. No AI trailers in commit messages.
- Harness root: `C:\WINDOWS\TEMP\claude\d--workspace-repos-AvaloniaAiInspector\fb93afcb-62c9-4312-924a-bf905b081c1c\scratchpad\driver-spike\`
  (any temp directory outside the repo works — substitute consistently). Every PowerShell
  snippet below assumes `$env:SPIKE` is set to this path first:
  `$env:SPIKE = "C:\WINDOWS\TEMP\claude\d--workspace-repos-AvaloniaAiInspector\fb93afcb-62c9-4312-924a-bf905b081c1c\scratchpad\driver-spike"`.
  Throwaway: never committed, deleted or abandoned after.
- **Raw recordings may contain personal data**: UIA dumps of file dialogs capture real
  file and folder names from the user's machine (recent-files lists, navigation pane).
  Raw dumps stay in `$SPIKE\rec\` and are never committed; the findings doc quotes only
  dialog *chrome* (title bar, file-name edit, Save/Open/Cancel buttons, message-box
  buttons) — never file-list contents.
- **No TDD for the harness** — deliberate deviation: it is a recording instrument, not a
  product; its "test" is whether the recordings answer the questions. The findings doc is
  the deliverable and follows the repo's verified-facts format.
- Interactive desktop required: dialogs will appear on screen during recording runs. Do
  not run while the user is actively working full-screen; each run takes seconds.
- Questions the spike must answer (from the driver spec — the findings doc is structured
  around these):
  - **Q1** Is the native file dialog a top-level window of the *app's own pid* (in-proc
    `IFileDialog`), and does UIA report the app's pid on its elements?
  - **Q2** Is it owned (`GW_OWNER`) by the app window, and does `WindowPattern` report
    `IsModal`?
  - **Q3** Can the file-name edit be located by AutomationId/ClassName (not localized
    Name), and does it support `ValuePattern` set?
  - **Q4** Can Save/Open ("accept") and Cancel buttons be located by AutomationId, and do
    they support `InvokePattern`?
  - **Q5** Same questions for a Win32 `MessageBoxW` owned by the app window.
  - **Q6** Is the Avalonia UI thread's dispatcher live or frozen while the native dialog
    is open (heartbeat title still incrementing?) — this validates or corrects the driver
    spec's `outcome-indeterminate` choreography.
  - **Q7** Does baseline-then-delta hold: dialog appears as a *new* top-level HWND for
    the pid, absent before, gone after?
  - **Q8** Do answers Q1–Q7 hold on both Avalonia 11.3.18 and 12.1.0?
  - **Q9 (locale)** Are the selectors from Q3/Q4 locale-independent (AutomationIds
    stable on a non-English Windows)? — may be answered "unverified, user-assisted step
    pending" if no second-locale environment exists; the findings doc must say which.

---

### Task 1: DialogHost — the instrumented Avalonia app

**Files:**
- Create: `$SPIKE\DialogHost\DialogHost.csproj`
- Create: `$SPIKE\DialogHost\Program.cs`

**Interfaces:**
- Produces: `DialogHost.exe [save|open|msgbox]` — opens its main window (title
  `DialogHost hb=<n>`, heartbeat `<n>` incrementing every 100 ms), waits 1.5 s, then
  auto-triggers the named dialog. No arg → window only, buttons for manual use.
  Build pivot: `-p:AvaloniaVersion=11.3.18` (default) or `12.1.0`.

- [x] **Step 1: Write the project file**

`$SPIKE\DialogHost\DialogHost.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <AvaloniaVersion Condition="'$(AvaloniaVersion)' == ''">11.3.18</AvaloniaVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Avalonia" Version="$(AvaloniaVersion)" />
    <PackageReference Include="Avalonia.Desktop" Version="$(AvaloniaVersion)" />
    <PackageReference Include="Avalonia.Themes.Fluent" Version="$(AvaloniaVersion)" />
  </ItemGroup>
</Project>
```

- [x] **Step 2: Write the app**

`$SPIKE\DialogHost\Program.cs`:

```csharp
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .StartWithClassicDesktopLifetime(args);
}

public sealed class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow(desktop.Args ?? []);
        }
        base.OnFrameworkInitializationCompleted();
    }
}

public sealed class MainWindow : Window
{
    private long _heartbeat;

    public MainWindow(string[] args)
    {
        Width = 480;
        Height = 240;
        var save = new Button { Content = "Save picker" };
        save.Click += async (_, _) => await OpenSaveAsync();
        var open = new Button { Content = "Open picker" };
        open.Click += async (_, _) => await OpenOpenAsync();
        var msg = new Button { Content = "Win32 MessageBox" };
        msg.Click += (_, _) => OpenMessageBox();
        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Left,
            Children = { save, open, msg },
        };

        // Heartbeat: the title is readable through UIA (window Name), so two dumps taken
        // ~1 s apart reveal whether the dispatcher still runs while a dialog is open (Q6).
        DispatcherTimer.Run(() =>
        {
            Title = $"DialogHost hb={++_heartbeat}";
            return true;
        }, TimeSpan.FromMilliseconds(100));

        var mode = args.FirstOrDefault();
        if (mode is "save" or "open" or "msgbox")
        {
            // Give the window time to render and the operator time to start UiaDump.
            DispatcherTimer.RunOnce(() =>
            {
                _ = mode switch
                {
                    "save" => OpenSaveAsync(),
                    "open" => OpenOpenAsync(),
                    _ => Task.Run(OpenMessageBox),
                };
            }, TimeSpan.FromMilliseconds(1500));
        }
    }

    private Task OpenSaveAsync() => StorageProvider.SaveFilePickerAsync(
        new FilePickerSaveOptions { Title = "Spike Save", SuggestedFileName = "spike.txt" });

    private Task OpenOpenAsync() => StorageProvider.OpenFilePickerAsync(
        new FilePickerOpenOptions { Title = "Spike Open", AllowMultiple = false });

    private void OpenMessageBox()
    {
        // Must run on the UI thread so the box is modal to this window (Q5).
        Dispatcher.UIThread.Post(() =>
        {
            var owner = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            _ = MessageBoxW(owner, "Spike message box body.", "Spike Title",
                0x00000003 /* MB_YESNOCANCEL */);
        });
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
```

- [x] **Step 3: Build and smoke-run (no dialog)**

```powershell
dotnet build "$env:SPIKE\DialogHost" -c Release
Start-Process "$env:SPIKE\DialogHost\bin\Release\net8.0\DialogHost.exe"
```

Expected: a window titled `DialogHost hb=<n>` with `<n>` visibly increasing; three
buttons. Close it.

---

### Task 2: UiaDump — the recorder

**Files:**
- Create: `$SPIKE\UiaDump\UiaDump.csproj`
- Create: `$SPIKE\UiaDump\Program.cs`

**Interfaces:**
- Consumes: a running process id.
- Produces: `UiaDump.exe <pid> <output.txt> [--setname <text>] [--invoke <aid>]` — writes
  two sections: `== WIN32 TOP-LEVELS ==` (every top-level HWND of `<pid>` via
  `EnumWindows`: class, title, visible/enabled, full `GW_OWNER` chain with owner pids —
  this is where owned dialogs appear; UIA parents them *under* their owner element, not
  as desktop children) and `== UIA TREE ==` (per desktop-child-of-pid: `IsModal`, then
  the descendant tree, depth ≤ 12, ≤ 60 children per node: ControlType, AutomationId,
  Name, ClassName, element pid, Value/Invoke/Toggle pattern support, and `isModal=` on
  any nested element supporting WindowPattern). Optional act mode (exercises the exact
  `dialog-act` primitives): `--setname` does `ValuePattern.SetValue` on the dialog's
  file-name edit and reads it back; `--invoke` does `InvokePattern.Invoke` on the
  dialog's direct Button child with that AutomationId, then reports whether the dialog
  is still visible. Exit 0 on success, 2 if the pid has no UIA desktop children.

- [x] **Step 1: Write the project file**

`$SPIKE\UiaDump\UiaDump.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0-windows</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="FlaUI.UIA3" Version="5.0.0" />
  </ItemGroup>
</Project>
```

If 5.0.0 fails to restore, check the actual latest stable with
`dotnet package search FlaUI.UIA3 --exact-match` and pin that (4.0.0 is the known-good
fallback; the property/pattern API used below exists in both). Record the version used
in the findings doc's environment section.

- [x] **Step 2: Write the dumper**

`$SPIKE\UiaDump\Program.cs`:

Two hard-won facts baked into this code (cost a debug cycle each): FlaUI's convenience
accessors (`element.ClassName`, `.Name`, …) throw `PropertyNotSupportedException` on
some Avalonia elements — always read `Properties.X.ValueOrDefault`; and owned dialogs
never appear as UIA desktop children — the Win32 `EnumWindows` section is the only
place baseline-delta works.

```csharp
using System.Runtime.InteropServices;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;

if (args.Length < 2 || !int.TryParse(args[0], out var pid))
{
    Console.Error.WriteLine("usage: UiaDump <pid> <output.txt> [--setname <text>] [--invoke <aid>]");
    return 1;
}

var output = new StringBuilder();

// Win32-level view first: UIA parents owned dialogs *under* their owner element, so
// desktop-children-by-pid alone misses them. EnumWindows sees every real top-level HWND.
output.AppendLine($"UiaDump pid={pid} utc={DateTime.UtcNow:O}");
output.AppendLine();
output.AppendLine("== WIN32 TOP-LEVELS ==");
var win32Tops = new List<IntPtr>();
EnumWindows((hwnd, lparam) =>
{
    GetWindowThreadProcessId(hwnd, out var windowPid);
    if (windowPid == pid) win32Tops.Add(hwnd);
    return true;
}, IntPtr.Zero);
foreach (var hwnd in win32Tops)
{
    output.AppendLine($"hwnd=0x{hwnd:X} class='{ClassOf(hwnd)}' title='{TitleOf(hwnd)}' " +
        $"visible={IsWindowVisible(hwnd)} enabled={IsWindowEnabled(hwnd)}");
    var o = GetWindow(hwnd, 4 /* GW_OWNER */);
    while (o != IntPtr.Zero)
    {
        _ = GetWindowThreadProcessId(o, out var oPid);
        output.AppendLine($"  owner-> hwnd=0x{o:X} pid={oPid} class='{ClassOf(o)}' " +
            $"title='{TitleOf(o)}' enabled={IsWindowEnabled(o)}");
        o = GetWindow(o, 4);
    }
}

using var automation = new UIA3Automation();
var desktop = automation.GetDesktop();
var topLevels = desktop.FindAllChildren(cf => cf.ByProcessId(pid));

output.AppendLine();
output.AppendLine($"== UIA TREE == desktopChildrenOfPid={topLevels.Length}");
foreach (var window in topLevels)
{
    var hwnd = window.Properties.NativeWindowHandle.ValueOrDefault;
    var owner = GetWindow(hwnd, 4 /* GW_OWNER */);
    _ = GetWindowThreadProcessId(owner, out var ownerPid);
    var isModal = window.Patterns.Window.IsSupported
        ? window.Patterns.Window.Pattern.IsModal.ValueOrDefault.ToString()
        : "no-window-pattern";
    output.AppendLine();
    output.AppendLine($"== TOPLEVEL hwnd=0x{hwnd:X} class='{window.Properties.ClassName.ValueOrDefault}' " +
        $"name='{window.Properties.Name.ValueOrDefault}' ownerHwnd=0x{owner:X} ownerPid={ownerPid} isModal={isModal}");
    Dump(window, 1);
}

// Act mode: exercise the exact primitives the driver's dialog-act would use.
// --setname <text>: ValuePattern.SetValue on the file-name edit, read back the value.
// --invoke <aid>:   InvokePattern.Invoke on the dialog's direct Button child with that aid.
var setIdx = Array.IndexOf(args, "--setname");
var invIdx = Array.IndexOf(args, "--invoke");
if ((setIdx >= 0 || invIdx >= 0) && topLevels.Length > 0)
{
    output.AppendLine();
    output.AppendLine("== ACT ==");
    var dlg = topLevels[0].FindFirstDescendant(cf => cf.ByClassName("#32770"));
    if (dlg is null)
    {
        output.AppendLine("act: no #32770 dialog found under the app top-level");
    }
    else
    {
        if (setIdx >= 0 && setIdx + 1 < args.Length)
        {
            var edit = dlg.FindFirstDescendant(cf =>
                cf.ByControlType(FlaUI.Core.Definitions.ControlType.Edit).And(cf.ByClassName("Edit")));
            if (edit is null)
            {
                output.AppendLine("act setname: no Edit(class='Edit') found in dialog");
            }
            else
            {
                edit.Patterns.Value.Pattern.SetValue(args[setIdx + 1]);
                var readBack = edit.Patterns.Value.Pattern.Value.ValueOrDefault;
                output.AppendLine($"act setname: aid='{edit.Properties.AutomationId.ValueOrDefault}' " +
                    $"set='{args[setIdx + 1]}' readBack='{readBack}'");
            }
        }
        if (invIdx >= 0 && invIdx + 1 < args.Length)
        {
            var btn = dlg.FindFirstChild(cf =>
                cf.ByControlType(FlaUI.Core.Definitions.ControlType.Button).And(cf.ByAutomationId(args[invIdx + 1])));
            if (btn is null)
            {
                output.AppendLine($"act invoke: no direct Button child with aid='{args[invIdx + 1]}'");
            }
            else
            {
                var dlgHwnd = dlg.Properties.NativeWindowHandle.ValueOrDefault;
                btn.Patterns.Invoke.Pattern.Invoke();
                Thread.Sleep(500);
                output.AppendLine($"act invoke: aid='{args[invIdx + 1]}' invoked; " +
                    $"dialogStillVisible={IsWindowVisible(dlgHwnd)}");
            }
        }
    }
}

File.WriteAllText(args[1], output.ToString());
Console.WriteLine($"wrote {args[1]}");
return topLevels.Length == 0 ? 2 : 0;

void Dump(AutomationElement element, int depth)
{
    if (depth > 12)
    {
        output.AppendLine($"{new string(' ', depth * 2)}[depth cap]");
        return;
    }
    var children = element.FindAllChildren();
    foreach (var child in children.Take(60))
    {
        var patterns = new List<string>();
        if (child.Patterns.Value.IsSupported) patterns.Add("Value");
        if (child.Patterns.Invoke.IsSupported) patterns.Add("Invoke");
        if (child.Patterns.Toggle.IsSupported) patterns.Add("Toggle");
        // Owned dialogs show up as nested Window elements — probe modality there too.
        var modal = "";
        if (child.Patterns.Window.IsSupported)
            modal = $" isModal={child.Patterns.Window.Pattern.IsModal.ValueOrDefault}";
        output.AppendLine($"{new string(' ', depth * 2)}{child.Properties.ControlType.ValueOrDefault} " +
            $"aid='{child.Properties.AutomationId.ValueOrDefault}' " +
            $"name='{child.Properties.Name.ValueOrDefault}' " +
            $"class='{child.Properties.ClassName.ValueOrDefault}' " +
            $"pid={child.Properties.ProcessId.ValueOrDefault} " +
            $"patterns=[{string.Join(',', patterns)}]{modal}");
        Dump(child, depth + 1);
    }
    if (children.Length > 60)
    {
        output.AppendLine($"{new string(' ', depth * 2)}[{children.Length - 60} more]");
    }
}

static string ClassOf(IntPtr hwnd)
{
    var sb = new StringBuilder(256);
    _ = GetClassName(hwnd, sb, sb.Capacity);
    return sb.ToString();
}

static string TitleOf(IntPtr hwnd)
{
    var sb = new StringBuilder(512);
    _ = GetWindowTextW(hwnd, sb, sb.Capacity);
    return sb.ToString();
}

[DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int pid);
[DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr hWnd, StringBuilder sb, int max);
[DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
[DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hWnd);

internal delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
```

- [x] **Step 3: Build and smoke-run against DialogHost**

```powershell
dotnet build "$env:SPIKE\UiaDump" -c Release
$p = Start-Process "$env:SPIKE\DialogHost\bin\Release\net8.0\DialogHost.exe" -PassThru
Start-Sleep -Seconds 2
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\smoke.txt"
Stop-Process -Id $p.Id
Get-Content "$env:SPIKE\smoke.txt" | Select-Object -First 5
```

Expected: exit 0; `smoke.txt` shows one TOPLEVEL with `name='DialogHost hb=<n>'` and the
three buttons with `Invoke` in patterns.

---

### Task 3: Recording runs — Avalonia 11.3.18

**Files:**
- Create: `$SPIKE\rec\11\{baseline,save-t0,save-t1,save-after,open-t0,open-t1,open-act,open-act-after,msgbox-t0,msgbox-t1,save-act,save-act-after}.txt`

**Interfaces:**
- Consumes: Task 1/2 executables.
- Produces: the raw recordings Task 5's findings cite. Per dialog: `t0` and `t1` dumps
  ~1 s apart (heartbeat delta → Q6), a `baseline` dump before the dialog and an `after`
  dump post-close (→ Q7).

- [x] **Step 1: Save-picker run**

```powershell
New-Item -ItemType Directory -Force "$env:SPIKE\rec\11"
$p = Start-Process "$env:SPIKE\DialogHost\bin\Release\net8.0\DialogHost.exe" -ArgumentList save -PassThru
Start-Sleep -Milliseconds 900   # window up, dialog not yet (auto-trigger at 1.5 s)
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\rec\11\baseline.txt"
Start-Sleep -Seconds 2          # dialog now open
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\rec\11\save-t0.txt"
Start-Sleep -Seconds 1
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\rec\11\save-t1.txt"
```

Then close the dialog (Esc or Cancel — it is on the real desktop) and:

```powershell
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\rec\11\save-after.txt"
Stop-Process -Id $p.Id -ErrorAction SilentlyContinue
```

Expected (as recorded 2026-07-18 on Win11/en-US — a re-run on another cell should
compare against these): the dialog does **not** appear as a new UIA desktop child
(`desktopChildrenOfPid` stays 1 throughout — UIA parents owned dialogs under their
owner's element); the delta shows in the `== WIN32 TOP-LEVELS ==` section, where
`save-t0`/`t1` gain a visible `#32770` titled `Spike Save` whose `owner->` chain reaches
the DialogHost window (same pid, and the owner is `enabled=False` while the dialog is
up) (Q1/Q2/Q7). The dialog's nested UIA `Window` element reports `isModal=True`. The
`DialogHost hb=<n>` heartbeat **advances** between `save-t0` and `save-t1` — the
dispatcher stays live during the native modal (spec-impacting finding, findings doc F7)
(Q6). `save-after` has no `#32770` and the owner is `enabled=True` again.

To close the dialog scripted (it holds foreground focus while modal) instead of by hand:

```powershell
Add-Type -AssemblyName System.Windows.Forms
[System.Windows.Forms.SendKeys]::SendWait('{ESC}')
```

Only if the dialog is still the foreground window — otherwise close it manually.

- [x] **Step 2: Open-picker run**

```powershell
$p = Start-Process "$env:SPIKE\DialogHost\bin\Release\net8.0\DialogHost.exe" -ArgumentList open -PassThru
Start-Sleep -Seconds 3          # dialog open (auto-trigger at 1.5 s)
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\rec\11\open-t0.txt"
Start-Sleep -Seconds 1
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\rec\11\open-t1.txt"
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\rec\11\open-act.txt" --setname "spike-open.txt" --invoke 2
Start-Sleep -Milliseconds 800
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\rec\11\open-act-after.txt"
Stop-Process -Id $p.Id -Force   # kills app and any leftover owned dialog
```

Expected (as recorded 2026-07-18): `open-t0` shows the open dialog (name `Spike Open`)
owned by the app window — note it uses the **classic** template, not the save picker's
item-dialog shape: file-name edit is `Edit aid='1148' class='Edit'` inside
`ComboBox aid='1148'` (file-type combo `aid='1136'`), with Open/Cancel as
`Button aid='1'`/`aid='2'` (Q3/Q4 for the open variant — the adapter needs both
shapes). Heartbeat advances `open-t0`→`open-t1` (Q6 covers the open picker too).
The act dump reports `act setname: aid='1148' set='spike-open.txt'
readBack='spike-open.txt'` and `act invoke: aid='2' invoked;
dialogStillVisible=False`; `open-act-after` has no `Spike Open`.

- [x] **Step 3: MessageBox run**

```powershell
$p = Start-Process "$env:SPIKE\DialogHost\bin\Release\net8.0\DialogHost.exe" -ArgumentList msgbox -PassThru
Start-Sleep -Seconds 3
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\rec\11\msgbox-t0.txt"
Start-Sleep -Seconds 1
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\rec\11\msgbox-t1.txt"
Stop-Process -Id $p.Id -Force
```

Expected: `msgbox-t0` shows a `#32770` window named `Spike Title`, owned by the app
window, containing three Button children (Yes/No/Cancel) with **distinct AutomationIds**
and `Invoke` support (Q5). `msgbox-t0` vs `msgbox-t1` heartbeat delta answers Q6 for the
`MessageBoxW` case — this one runs synchronously on the UI thread, so frozen is the
strong expectation; if it advances, something about the dispatcher survives native modal
loops and the driver spec's choreography section must be amended.

- [x] **Step 4: Verify the recordings answer Q1–Q7 before moving on**

```powershell
Select-String -Path "$env:SPIKE\rec\11\*-t0.txt" -Pattern "TOPLEVEL|isModal"
Select-String -Path "$env:SPIKE\rec\11\*.txt" -Pattern "hb=\d+" | Select-Object Filename, Line
Select-String -Path "$env:SPIKE\rec\11\save-t0.txt" -Pattern "aid='1001'|class='Edit'|patterns=\[Value"
```

Every question Q1–Q7 must have a citable line in some `rec\11\*.txt` file. If a dump is
empty, the dialog is missing, or elements have no AutomationIds, debug the harness
(timing, pid, dialog focus) — do **not** proceed to Task 4 with unusable recordings; if
they are genuinely unusable after debugging, that is the spike's answer (see Task 5's
exit-criterion verdict).

- [x] **Step 5: Act run — exercise SetValue + Invoke (the dialog-act primitives)**

Observing `patterns=[Value]`/`[Invoke]` is not proof they work; this step performs them:

```powershell
$p = Start-Process "$env:SPIKE\DialogHost\bin\Release\net8.0\DialogHost.exe" -ArgumentList save -PassThru
Start-Sleep -Seconds 3
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\rec\11\save-act.txt" --setname "spike-set.txt" --invoke 2
Start-Sleep -Milliseconds 800
& "$env:SPIKE\UiaDump\bin\Release\net8.0-windows\UiaDump.exe" $p.Id "$env:SPIKE\rec\11\save-act-after.txt"
Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
Select-String -Path "$env:SPIKE\rec\11\save-act.txt" -Pattern "act "
```

Expected: `act setname: aid='1001' set='spike-set.txt' readBack='spike-set.txt'` and
`act invoke: aid='2' invoked; dialogStillVisible=False` (Q3/Q4 exercised end-to-end;
invoking Cancel means nothing is written to disk). `save-act-after.txt` shows no
`Spike Save`.

---

### Task 4: Recording runs — Avalonia 12.1.0

**Files:**
- Create: `$SPIKE\rec\12\` — same file set as Task 3's `rec\11\`.

**Interfaces:**
- Consumes: Tasks 1–3 (harness + procedure).
- Produces: the 12.x recordings for Q8.

- [x] **Step 1: Rebuild DialogHost on the 12.x line**

```powershell
dotnet build "$env:SPIKE\DialogHost" -c Release -p:AvaloniaVersion=12.1.0
```

Expected: `Build succeeded`. If 12.x breaks a harness API (theme, lifetime, storage
options, `DispatcherTimer.Run`), fix the harness in place and note the 11-vs-12 source
difference in the findings doc — it is itself a finding about the surface the Driver and
WPF work will touch.

- [x] **Step 2: Repeat Task 3's four steps writing into `$SPIKE\rec\12\`**

Same commands with `rec\11` → `rec\12`. Expected: same structural answers as 11.3.18;
any difference (window classes, AutomationIds, ownership, heartbeat behavior) is a
finding, not a failure (Q8).

- [x] **Step 3: Rebuild back on 11.3.18 (leave the scratchpad in default state)**

```powershell
dotnet build "$env:SPIKE\DialogHost" -c Release
```

---

### Task 5: The findings doc

**Files:**
- Create: `docs/specs/2026-07-18-driver-uia-spike-findings.md`

**Interfaces:**
- Consumes: all recordings in `$SPIKE\rec\`.
- Produces: the committed findings doc the Driver v1 adapter selectors will be written
  from — referenced by `docs/specs/2026-07-17-xamlmcp-driver-design.md` §Feasibility
  spike.

- [x] **Step 1: Write the doc from the recordings, using this skeleton**

Verified-facts format (like `2026-07-16-stress-test-findings.md`): every fact is a
statement plus the recording file(s) it comes from. Respect the sanitization rule from
Global Constraints — dialog chrome only, no file-list contents.

```markdown
# XamlMcp.Driver UIA spike — findings

Status: recorded 2026-07-18. Feeds the v1 adapters in
[2026-07-17-xamlmcp-driver-design.md](2026-07-17-xamlmcp-driver-design.md).
Harness: throwaway (not committed); recipe in
[../plans/driver-uia-spike.md](../plans/driver-uia-spike.md).

## Environment & coverage matrix

Recorded on: Windows 11 <build from `cmd /c ver`>, display language <locale>,
FlaUI.UIA3 <version used>, .NET SDK <version>.

| Cell (spec matrix: 11.3.x + 12.x × Win10 + Win11 × ≥2 locales) | Status |
|---|---|
| Avalonia 11.3.18, Windows 11, <locale> | RECORDED |
| Avalonia 12.1.0, Windows 11, <locale> | RECORDED |
| Windows 10 (either Avalonia line) | UNVERIFIED — USER ACTION: re-run the plan's Tasks 3–4 on a Win10 box/VM |
| Second locale (non-English) | UNVERIFIED — USER ACTION: install a language pack, switch display language, re-run Tasks 3–4 |

Locale-independence argument (unverified until the second-locale pass): every selector
below uses AutomationId/ClassName/ControlType, never localized Name text. Localized
names quoted here are informational only.

## Verified facts

One subsection per spike question Q1–Q8 (statement → evidence file). Q6 (UI-thread
liveness) must state the heartbeat verdict per scenario and, if any dialog left the
dispatcher live, flag that the driver spec's "canonical choreography" section needs
amending before the Driver plan is written.

## Draft v1 adapter selectors

| Adapter | Element | Selector (AutomationId / ClassName / ControlType) | Evidence |
|---|---|---|---|
(file dialog: accept button, cancel button, file-name edit; message box: window class,
buttons-by-AutomationId — derived only from facts above)

## Exit criterion (design §Feasibility spike)

Verdict: trees USABLE / UNUSABLE for adapter-writing. If unusable in any recorded cell,
the Driver design returns to brainstorming — state what broke.

## Open items

- Win10 and second-locale passes (USER ACTIONs above) — the spec's matrix is not
  satisfied by this recording alone; they must land before the Driver *plan* is written.
```

- [x] **Step 2: Fill every `<...>` placeholder from the actual recordings**

No cell may say RECORDED unless the named files exist and contain the cited evidence.
Grep `$SPIKE\rec\` for each fact as you write it. If Q1–Q5 cannot be answered from the
dumps (empty trees, missing AutomationIds), write the UNUSABLE verdict honestly — that
outcome is a valid spike result, not a failure of this plan.

---

### Task 6: Path-scoped commit and checkpoint

**Files:**
- Commit: `docs/plans/driver-uia-spike.md` and
  `docs/specs/2026-07-18-driver-uia-spike-findings.md` — nothing else.

- [x] **Step 1: Verify only our two files would be committed**

```powershell
git status --short docs/plans/driver-uia-spike.md docs/specs/2026-07-18-driver-uia-spike-findings.md
```

Expected: exactly those two paths. Everything else in the tree belongs to the in-flight
M5.5 work — untouched.

- [x] **Step 2: Commit with an explicit pathspec (immune to whatever the M5.5 agent has staged)**

```powershell
git commit docs/plans/driver-uia-spike.md docs/specs/2026-07-18-driver-uia-spike-findings.md -m "docs(driver): UIA feasibility spike findings for native dialog adapters"
```

The `git commit <pathspec>` form commits the working-tree state of exactly those paths,
ignoring the index — safe even if the M5.5 agent has files staged. Verify with
`git show --stat HEAD`: exactly two files. No AI signature trailers.

- [x] **Step 3: Checkpoint with the user**

Report: the exit-criterion verdict (usable/unusable), the Q6 heartbeat answer (and
whether the driver spec's choreography section needs amending), and the outstanding
USER ACTION cells (Win10, second locale). The Driver *implementation plan* is not
written now — the milestone slot is decided at M9 close (design §Decision checkpoint);
this spike ends here.