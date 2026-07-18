# M9: SampleApp, End-to-End, Packaging, Docs Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> for `[subagent]` tasks and superpowers:executing-plans for `[inline]` tasks (mixed
> execution per the roadmap status table). Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The public face of the toolkit — `samples/SampleApp` wired with `.AttachXamlMcp()`,
the design §11 SampleApp e2e (inspect → set-prop → input+digest → screenshot → verify through
the real MCP server), a README that lets a stranger install and use everything, the M8
review carry-ins, and the packaging proof: all three packages install into a **fresh
`avalonia.app` template project** and work by following only the README.

**Architecture:** SampleApp is a small XAML-first Avalonia app (Fluent theme) that
demonstrates the attach patterns and gives every tool something interesting to touch; it
carries the same `--headless` switch as TestHost so the e2e can boot it without a display
(commented as a test hook consumers can delete). The e2e reuses the M8 `McpClient`-over-stdio
pattern. Packaging verification runs against a local NuGet feed in the scratchpad.

**Tech Stack:** Avalonia 11.3.18 (compile floor) + Avalonia.Themes.Fluent for the sample;
ModelContextProtocol 1.4.1 client for the e2e; `dotnet new avalonia.app` for the fresh-app
gate.

## Global Constraints

- **Both Avalonia legs** before every commit: `dotnet test` and
  `dotnet test -p:AvaloniaTestVersion=12.1.0`; capture **per-leg exit codes immediately**.
- **Test naming:** `Calling_Foo_Should_Increment_Bar`. **No AI signatures/trailers in
  commit messages — ever.** Applies to subagents.
- **Roadmap-exit adaptation (recorded here per change control):** the M9 exit says "e2e
  green in CI". The repo has no GitHub remote yet (roadmap governance defers external
  infra to the remote's creation), so the criterion is satisfied by the local both-leg
  matrix; a CI workflow lands together with the future remote. Everything else in the M9
  exit applies verbatim.
- **NuGet push is a USER ACTION** (API key stays with the user). This milestone packs and
  proves install from a local feed; pushing `0.1.0-preview.2` to nuget.org is offered to
  the user at close, not performed.
- Entry-point ground truth (src/XamlMcp.Avalonia/AttachExtensions.cs): `void
  AttachXamlMcp(this Application)` is `[Conditional("DEBUG")]`; `AppBuilder
  AttachXamlMcp(this AppBuilder)` is inert unless `XAML_MCP=1`. Discovery dir
  `%LOCALAPPDATA%/XamlMcp/instances/` (override `XAML_MCP_DIR`), pipe `xamlmcp.<pid>`.
- Design §9 security facts for the README: token mandatory (typed error + close before
  auth); `PipeOptions.CurrentUserOnly` best-effort on both sides; Unix pipe is
  `/tmp/CoreFxPipe_<name>` with a connect-time peer-UID check only (filesystem gap until
  .NET 11); discovery files 0700 dir / 0600 file on Unix, deleted on graceful shutdown;
  the `#if DEBUG`-inside-the-package anti-pattern must be explained (it would gate on OUR
  pack-time configuration, not the consumer's).

## File structure

- Create: `samples/SampleApp/{SampleApp.csproj, Program.cs, App.axaml, App.axaml.cs,
  MainWindow.axaml, MainWindow.axaml.cs, Assets/greeting.txt}`
- Modify: `XamlMcp.slnx` (add SampleApp), `README.md` (full rewrite),
  `tests/XamlMcp.Tests/XamlMcp.Tests.csproj` (build-order ref to SampleApp)
- Create: `tests/XamlMcp.Tests/EndToEnd/LiveSampleAppTests.cs`
- Modify (carry-ins): `src/XamlMcp.Server/Tools/InteractionTools.cs`,
  `src/XamlMcp.Server/Tools/InspectionTools.cs`, `src/XamlMcp.Server/AgentSession.cs`,
  `src/XamlMcp.Server/AppCatalog.cs` (doc only), `tests/XamlMcp.Tests/Mcp/*` (tests +
  FakeAgent/hang-test hygiene)

---

### Task 0: Preflight `[inline]`

- [x] `git tag --list m8` shows the tag; tree clean apart from this plan; both legs
  347/347.
- [x] Commit plan + roadmap row `plan written`:
  `git commit -m "docs(m9): SampleApp/e2e/packaging/docs implementation plan"`.

---

### Task 1: SampleApp `[subagent]`

**Files:** create the six files above; add the project to `XamlMcp.slnx` (copy the
existing `<Project Path="..."/>` style); tests csproj gains
`<ProjectReference Include="..\..\samples\SampleApp\SampleApp.csproj"
ReferenceOutputAssembly="false" />` (build ordering for Task 2, same pattern as the
TestHost reference).

**csproj** — net10.0 exe, `IsPackable=false`, Avalonia pinned 11.3.18:
packages `Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent`, `Avalonia.Fonts.Inter`,
`Avalonia.Headless`, `Avalonia.Skia` (headless test hook — comment why), ProjectReference
to `src/XamlMcp.Avalonia`; `<AvaloniaResource Include="Assets/**" />`.
`ApplicationManifest`/trimming settings NOT needed (dev sample).

**Program.cs** — mirrors TestHost's switch, with the consumer-facing comment:

```csharp
using Avalonia;
using Avalonia.Headless;
using Avalonia.Skia;
using XamlMcp.Avalonia;

namespace SampleApp;

public static class Program
{
    public static void Main(string[] args) => BuildAvaloniaApp(args).StartWithClassicDesktopLifetime(args);

    private static AppBuilder BuildAvaloniaApp(string[] args)
    {
        var builder = AppBuilder.Configure<App>();

        // --headless exists so the repo's end-to-end suite can boot this sample without a
        // display; a real app does not need it - delete this branch and keep UsePlatformDetect.
        builder = args.Contains("--headless")
            ? builder.UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            : builder.UsePlatformDetect().WithInterFont();

        // Inert unless XAML_MCP=1 is set at launch (the README's dev-gating section
        // explains this and the [Conditional("DEBUG")] Application overload).
        return builder.AttachXamlMcp();
    }
}
```

**App.axaml/.cs** — FluentTheme, standard `Application` with
`ApplicationLifetime.MainWindow = new MainWindow()` in `OnFrameworkInitializationCompleted`.
(`WithInterFont` only on the desktop branch — headless doesn't need it.)

**MainWindow.axaml** — one window, Title "XamlMcp Sample", ~450x350, giving every tool a
target (all controls **named**, x:Name):

```xml
<Window xmlns="https://github.com/avaloniaui"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        x:Class="SampleApp.MainWindow"
        Width="450" Height="350" Title="XamlMcp Sample">
  <Window.Resources>
    <SolidColorBrush x:Key="AccentBrush" Color="#FF6A5ACD" />
  </Window.Resources>
  <Window.Styles>
    <Style Selector="TextBlock.status">
      <Setter Property="Foreground" Value="{DynamicResource AccentBrush}" />
    </Style>
  </Window.Styles>
  <StackPanel Margin="16" Spacing="8">
    <TextBlock x:Name="heading" Classes="status" Text="XamlMcp sample - drive me from an AI client" />
    <StackPanel Orientation="Horizontal" Spacing="8">
      <Button x:Name="incrementButton" Content="Increment" Click="OnIncrement" />
      <TextBlock x:Name="counterText" Text="0" VerticalAlignment="Center" />
    </StackPanel>
    <TextBox x:Name="inputBox" Watermark="Type here (input tool: kind=type)" />
    <CheckBox x:Name="optionCheck" Content="Toggle me (action tool: toggle)" />
    <Slider x:Name="volumeSlider" Minimum="0" Maximum="100" Value="25" />
    <ListBox x:Name="fruitList" SelectionMode="Single">
      <ListBoxItem Content="Apple" /><ListBoxItem Content="Banana" /><ListBoxItem Content="Cherry" />
    </ListBox>
    <Button x:Name="flyoutButton" Content="Open flyout (popup journal)" Click="OnFlyout">
      <FlyoutBase.AttachedFlyout>
        <Flyout><TextBlock x:Name="flyoutContent" Text="A transient popup" /></Flyout>
      </FlyoutBase.AttachedFlyout>
    </Button>
    <Button x:Name="commandButton" Content="Run command" Command="{Binding RunCommand}" CommandParameter="sample-42" />
    <TextBlock x:Name="commandStatus" Text="(command not run)" />
  </StackPanel>
</Window>
```

**MainWindow.axaml.cs** — code-behind: counter click handler
(`counterText.Text = (++_count).ToString()`), `OnFlyout` →
`FlyoutBase.ShowAttachedFlyout(flyoutButton)`, `DataContext = this`, and a
`RunCommand` `ICommand` property (tiny inline DelegateCommand, like TestHost's) writing
`$"ran:{parameter}"` into `commandStatus`. `Assets/greeting.txt` content:
`hello-from-sampleapp`.

**Steps:** build (`dotnet build samples/SampleApp`), launch once WINDOWED manually
(`XAML_MCP=1`) as a smoke check — verify the window renders and a discovery file
appears+disappears on close; then both legs (the suite must stay 347/347 — this task adds
no tests); commit `feat(samples): public SampleApp wired with AttachXamlMcp`.
Note for the implementer: the XAML above is a spec of intent — adjust syntax to what
Avalonia 11.3.18 actually accepts (verify Flyout/ListBox usage against `_reference/Avalonia-11`
samples if the build complains), keeping all the x:Name'd controls present.

---

### Task 2: SampleApp e2e `[inline]`

**File:** `tests/XamlMcp.Tests/EndToEnd/LiveSampleAppTests.cs`

One test, `A_Real_Mcp_Client_Should_Run_The_Full_Loop_Against_SampleApp`, reusing the
LiveMcpTests helpers (copy the small private helpers; do not extract a shared base — two
e2e files stay independently readable): boot `SampleApp --headless` with `XAML_MCP=1` +
temp `XAML_MCP_DIR`; spawn the server via `StdioClientTransport`; then the design §11 loop:

1. `list-apps`/`attach` (SampleApp pid; `processName` is `dotnet`).
2. `tree` → refs for `counterText`, `incrementButton`, `inputBox`, `commandButton`,
   `commandStatus`.
3. **inspect:** `props` on `counterText` shows `Text = "0"`; `styles` on `heading`
   non-error (Fluent theme active); `resources` contains `AccentBrush`.
4. **set-prop:** write `inputBox.Text = "sample-e2e"` (settleMs 0), read back via props.
5. **input+digest:** click `incrementButton` with `observe` ON (settleMs 100) — assert
   the digest reports `counterText` text `0 → 1` (the §8.5 loop through the FULL stack:
   MCP client → server → pipe → agent).
6. **action:** `command` pattern on `commandButton` → `commandStatus` becomes
   `ran:sample-42`.
7. **screenshot → verify:** image block, `image/png`, PNG magic; `open-asset` on
   `avares://SampleApp/Assets/greeting.txt` → text `hello-from-sampleapp`.
8. Kill SampleApp in `finally`; client disposed via `await using`.

Run the new test, then both legs + Release build. Commit
`test(e2e): SampleApp full-loop e2e through the MCP server (design §11)`.

---

### Task 3: M8 review carry-ins `[subagent]`

**Files:** `src/XamlMcp.Server/Tools/InteractionTools.cs` (BuildValue),
`src/XamlMcp.Server/Tools/InspectionTools.cs` (ParseMediaType),
`src/XamlMcp.Server/AgentSession.cs` (volatile), `src/XamlMcp.Server/AppCatalog.cs`
(doc only), `tests/XamlMcp.Tests/Mcp/ToolContractTests.cs` + `AgentClientTests.cs` +
`FakeAgent.cs` (tests + test hygiene).

Red-test-then-fix (two commits) for the behavioral items:

1. **BuildValue hardening:** `Enum.TryParse<ValueKind>` currently accepts numeric strings
   (`"20"` → undefined member) and `"unset"`. Fix: reject when the string parses as a
   number OR `!Enum.IsDefined`; `valueKind:"unset"` → McpException telling the caller to
   use the `unset` parameter. Error text starts `invalid-query: unknown valueKind` (keep
   the existing prefix contract). Tests: numeric string rejected; `"unset"` rejected with
   the pointer; casing still accepted (`"String"`).
2. **ParseMediaType null/empty guard:** null or whitespace `contentType` routes to the
   base64-fallback branch instead of NRE. Test: FakeAgent scripts an `openAsset` result
   with `"contentType": null` → base64 fallback block, no raw exception.
3. **`AgentSession._current` → `volatile`** (or `Volatile.Read` in the two lock-free
   readers) + one-line comment that reads are intentionally lock-free and rely on the
   dead-client semantics. No test (hygiene).
4. **Test hygiene (test-only, no red-commit needed, fold into the fix commit):**
   the `AgentClientTests` infinite-hang FakeAgent handler switches
   `Thread.Sleep(Timeout.Infinite)` → a cancellation-aware wait so teardown reclaims the
   thread; FakeAgent's server pipe gains `PipeOptions.CurrentUserOnly` for fidelity with
   `InspectorServer` (both were final-review DEFERs — closing them here).
5. **Resolved without code change (record in the report):**
   `AppCatalog.DeleteIfUnchanged` STAYS public — the repo's policy is public+XML-doc'd
   over `InternalsVisibleTo` (established M6); sharpen its doc to say it is a test seam.

Both legs + Release; commits
`test(server): failing tests for M8 carry-ins - valueKind hardening, null contentType` and
`fix(server): M8 carry-ins - valueKind IsDefined guard, media-type null guard, volatile session read, test hygiene`.

---

### Task 4: README + docs `[inline]`

Rewrite `README.md` (root; it is also the NuGet package readme via Directory.Build.props):

1. **What/status** — keep the current framing; update the `XamlMcp.Server` row ("in
   development" → real: `dotnet tool`, command `xamlmcp`).
2. **Install** — agent: `dotnet add package XamlMcp.Avalonia`; server:
   `dotnet tool install --global XamlMcp.Server` (note: preview — until the tool is on
   nuget.org, `--add-source <local-feed>`).
3. **Attach** — BOTH overloads with the dev-gating semantics spelled out (§9): the
   `Application` overload `[Conditional("DEBUG")]` (call compiled out of the CONSUMER's
   Release build), the `AppBuilder` overload env-gated by `XAML_MCP=1`, and why the
   package does not use `#if DEBUG` internally (it would gate on pack-time configuration
   and ship enabled).
4. **Connect an AI client** — `claude mcp add xamlmcp -- xamlmcp` plus the equivalent
   `.mcp.json` block; the flow (`list-apps` → `attach(pid)` → tools); a 15-tool table
   (one line each); the two caveats client authors must know: observation adds settleMs
   (default 250 ms — pass 0/false for rapid sequences) and snapshot-minting calls
   invalidate earlier node ids (`stale-snapshot` → re-query).
5. **Security model** — a real section from the §9 facts in Global Constraints
   (token-first handshake, CurrentUserOnly asymmetry incl. the Unix caveat, discovery
   file permissions/lifecycle, one session at a time, dev-gating).
6. **Sample** — `samples/SampleApp`: run with `XAML_MCP=1 dotnet run`, then drive it.
7. **Building from source / test matrix** — the two `dotnet test` legs, one line.

Accuracy rule: every command and code snippet must be verified against the tree (names,
env vars, paths) — the README is the fresh-app gate's script; if the gate stumbles on a
README step in Task 5, the README (not the gate) is wrong. Commit
`docs: README - install, dev-gating, MCP client setup, security model`.

---

### Task 5: Packaging + fresh-app gate `[inline]`

- [x] `dotnet pack src/XamlMcp.Protocol -c Release -p:Version=0.1.0-preview.2` — repeat
  for `src/XamlMcp.Avalonia` and `src/XamlMcp.Server` (one at a time; multi-project pack
  fails on this SDK). Collect the three `.nupkg` into a scratchpad local feed dir.
- [x] **Fresh-app gate (this is the milestone's verify gate):** in the scratchpad,
  `dotnet new avalonia.app`, then follow ONLY the README: add the local feed
  (`nuget.config`), install `XamlMcp.Avalonia` (+ Protocol arrives transitively), wire
  `.AttachXamlMcp()` per the README's AppBuilder snippet, `dotnet tool install --tool-path
  <scratch> XamlMcp.Server --add-source <feed>`, launch the app with `XAML_MCP=1`
  (windowed is fine), register/drive via an MCP client (the M8 scratchpad verify client or
  `claude mcp add`): `list-apps` → `attach` → `tree` → `screenshot` → `set-prop`.
  Every friction point found = a README fix in the same task.
- [x] Record the gate transcript summary in this file under "Fresh-app gate".
- [x] Commit any README/metadata fixes: `docs: fresh-app gate fixes`.

---

### Task 6: Gates + closeout `[inline]`

- [x] Both legs green; `dotnet build -c Release` clean.
- [x] Review gates on `git diff m8..HEAD`: `/code-review` (opus adversarial) +
  `/codex-review`; triage below (fixed, or rejected with reasons).
- [x] Closeout: roadmap row `done (date)` + note the CI adaptation; plan boxes checked;
  ledger updated; USER ACTION offered: push `0.1.0-preview.2` (all three packages incl.
  the Server tool's first publish) to nuget.org; tag `m9`.

## Review triage (m8..HEAD)

Gates: opus whole-milestone review READY (1 Important, 3 Minor); codex FAIL (2 HIGH /
3 MEDIUM / 1 NIT). Consolidated — 7 fixed (red test 0919357 + fix wave ab9d0ea),
2 accepted-as-convention with reasons:

**Fixed:**
1. (codex HIGH + opus Important) Install commands lacked `--prerelease` — the only
   published versions are previews, so a stranger copying the README post-push hits "no
   stable version found" on step one. Also `--add-source` vs `--source` were conflated
   (`dotnet add package` takes `--source`). Both commands and the local-feed parenthetical
   corrected.
2. (codex HIGH) "Both entry points prevent the inspector from running in your users'
   builds" overclaimed: the AppBuilder overload ships in Release and enables under
   `XAML_MCP=1`. README now states the difference plainly (option B's call is GONE from
   Release; option A is present-but-inert, env-enableable) and suggests a consumer-owned
   `#if DEBUG` for hard exclusion.
3. (codex HIGH, second half) The `#if DEBUG` rationale's polarity was wrong everywhere it
   appeared: a Release-packed internal guard would ship permanently DISABLED, not enabled.
   The essential argument (it gates on the wrong party's configuration) survives; README,
   `AttachExtensions` XML doc, and design §9 corrected (fact fix, recorded inline there).
4. (codex MEDIUM) `Enum.TryParse<ValueKind>` accepts comma-separated member lists even
   for non-[Flags] enums, summing values — `"Boolean, Number"` = 3 = the DEFINED String
   member, slipping past `IsDefined`. Composite kinds now rejected (red test first).
5. (codex MEDIUM) SampleApp e2e skipped the documented `list-apps` step — added, with the
   credential pin (token + pipe-name values absent from the listing) against the sample's
   own discovery file.
6. (codex MEDIUM, cleanup half) e2e killed the child without waiting → `WaitForExit(5000)`
   before the directory delete, and the Dispose catch broadened to IOException.
7. (codex NIT + opus Minor) Relative sample link would 404 on nuget.org → absolute URL;
   package-table "11.3+" tightened to "11.3.18+".

**Accepted as convention (with reasons):**
- (codex MEDIUM, drain half; opus Minor) Redirected child stdout/stderr are not drained in
  the e2e files. Headless TestHost/SampleApp write ~nothing; this mirrors LiveAttachTests
  and LiveMcpTests (pre-existing convention since M3). Revisit only if a child ever grows
  chatty enough to fill a 64 KB pipe buffer.
- (opus Minor) SampleApp ships Avalonia.Headless/Skia as unconditional deps for the
  `--headless` e2e hook — documented in both the csproj and Program.cs as deletable; the
  cost of a conditional package reference outweighs a sample's cleanliness.

Final state: 353/353 both legs, Release clean, fresh-app gate PASS. NOTE for the push:
the scratch-feed `0.1.0-preview.2` nupkgs predate this fix wave — re-pack from the `m9`
tag before any nuget.org push.

## Fresh-app gate

Run 2026-07-18 on Windows, entirely from the packed `0.1.0-preview.2` packages (local
feed), no repo project references anywhere:

1. `dotnet new avalonia.app` (template: Avalonia 11.3.0, net9.0).
2. `dotnet add package XamlMcp.Avalonia` — **friction #1:** NU1605 package downgrade
   (template pins Avalonia 11.3.0 < the agent's 11.3.18 floor). Fixed by bumping the
   app's `Avalonia.*` refs to 11.3.18 → README now documents the floor and the NU1605
   symptom. **Friction #2:** the machine's NuGet package source mapping excluded both the
   local feed and `--add-source` (also for `dotnet tool install`) → README notes the
   `nuget.config` mapping workaround for preview feeds.
3. Wired `.AttachXamlMcp()` exactly per the README's option-A snippet — compiled first try.
4. `dotnet tool install --tool-path <scratch> XamlMcp.Server` from the feed (via
   `--configfile` with the mapping) → command `xamlmcp` available.
5. Launched the app WINDOWED with `XAML_MCP=1` + `XAML_MCP_DIR`; discovery file appeared.
6. Drove through the tool-installed server with a real MCP client: 15 tools listed →
   `attach` → `tree` (Window root) → `set-prop` window `Title` + props read-back →
   `screenshot` returned a genuine image block (PNG magic verified). All clean.

Verdict: PASS — a stranger following only the README gets a working setup; both friction
points found are now README'd.

