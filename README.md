# XamlMcp

An MCP-based AI inspection toolkit for XAML UI frameworks — let an AI assistant inspect and
drive a running app you build: walk the visual/logical tree, read and write properties, inspect
styles and resources, take screenshots, synthesize input, invoke commands and automation
patterns, and observe what changed — over a local named pipe.

**Status: early preview.** Avalonia, modern .NET WPF, self-contained unpackaged WinUI 3, and a
Windows-only logical .NET MAUI agent ship. Protocol version 1 is stable for desktop, in-process
agents with one supported UI dispatcher. Native MAUI nodes and device transports require later
work and may require protocol version 2.

See the [framework feature and tool matrix](docs/framework-feature-matrix.md) for per-tool support,
capability limits, and milestone evidence.

## Packages

| Package | What it is |
|---|---|
| `XamlMcp.Avalonia` | In-process agent for Avalonia apps (net8.0, Avalonia 11.3.18+ and 12.x) |
| `XamlMcp.Wpf` | In-process agent for modern .NET WPF apps (net8.0-windows) |
| `XamlMcp.WinUI` | In-process agent for unpackaged WinUI 3 apps (Windows App SDK 2.3.1) |
| `XamlMcp.Maui` | Windows-first logical agent for .NET MAUI 10.0.80 (`net10.0-windows10.0.19041.0`) |
| `XamlMcp.Windows.Input` | Shared guarded Win32 raw-input core used by Windows framework agents |
| `XamlMcp.Agent.Hosting` | Framework-neutral desktop discovery, authentication, and named-pipe host |
| `XamlMcp.Protocol` | Shared JSON-RPC contract — DTOs and framing; no UI-framework dependency |
| `XamlMcp.Server` | Stdio MCP server: a `dotnet tool` named `xamlmcp` that connects AI clients to running agents |

## Install

Prerequisite: the app you inspect can target .NET 8 or later, but the `xamlmcp` tool (and
building this repo or the sample from source) needs the **.NET 10 SDK/runtime**.

Add the agent for the framework you want to inspect (all packages are previews for now — the
`--prerelease` flag is required until a stable version ships):

```
dotnet add package XamlMcp.Avalonia --prerelease
dotnet add package XamlMcp.Wpf --prerelease
dotnet add package XamlMcp.WinUI --prerelease
dotnet add package XamlMcp.Maui --prerelease
```

The agent's floor is **Avalonia 11.3.18**. If your project pins older references (the
current `avalonia.app` template pins 11.3.0) restore fails with a NU1605 package-downgrade
error — bump your `Avalonia.*` package references to at least 11.3.18.

Install the MCP server as a global tool:

```
dotnet tool install --global XamlMcp.Server --prerelease
```

(Installing from a local preview feed instead: `dotnet add package` takes
`--source <path-to-feed>`, `dotnet tool install` takes `--add-source <path-to-feed>`. If
your NuGet configuration uses package source mapping, source flags are rejected — map
`XamlMcp.*` to the feed in a `nuget.config` instead.)

## Attach the Avalonia agent

Two entry points, both **dev-gated** — nothing listens unless you opt in per build
(option B) or per launch (option A):

```csharp
using XamlMcp.Avalonia;

// Option A - fluent, in BuildAvaloniaApp. Compiled in, but INERT unless the
// XAML_MCP=1 environment variable is set when the app launches.
public static AppBuilder BuildAvaloniaApp()
    => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .AttachXamlMcp();

// Option B - on the Application instance (e.g. in OnFrameworkInitializationCompleted).
// Marked [Conditional("DEBUG")]: the CALL SITE disappears from YOUR Release builds.
public override void OnFrameworkInitializationCompleted()
{
    this.AttachXamlMcp();
    base.OnFrameworkInitializationCompleted();
}
```

Why two shapes? `[Conditional]` requires a `void` method, so the fluent `AppBuilder`
overload can't use it and gates on the environment variable instead. And why not a plain
`#if DEBUG` inside the package? That would gate on how *this package* was compiled at pack
time and could never see *your* app's configuration at all. Both overloads instead gate
on your build configuration or your launch environment.

Know the difference: option B's call is **gone** from your Release binaries; option A's
code ships in Release but stays inert unless `XAML_MCP=1` is present at launch — anyone
who controls the launch environment can enable it. If you need hard exclusion with the
fluent shape, wrap the `.AttachXamlMcp()` line in your own `#if DEBUG`.

## Attach the WPF agent

Call the extension on the WPF `Application` in `OnStartup`:

```csharp
using System.Windows;
using XamlMcp.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        this.AttachXamlMcp();
        base.OnStartup(e);
    }
}
```

The WPF method is `[Conditional("DEBUG")]`, so the call site disappears from the consuming app's
Release build. There is no environment-enabled WPF overload. M13 supports modern .NET WPF and the
`Application.Dispatcher` that performs attachment. Windows and controls owned by secondary WPF UI
threads are deliberately excluded.

## Attach the WinUI agent

Attach on the WinUI UI thread, explicitly register each `Window`, and keep the calls inside the
consuming application's development gate:

```csharp
using Microsoft.UI.Xaml;
using XamlMcp.WinUI;

public partial class App : Application
{
    private WinUiXamlMcpSession? _xamlMcp;
    private IDisposable? _windowRegistration;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var window = new MainWindow();
#if DEBUG
        var session = WinUiXamlMcp.Attach();
        _xamlMcp = session;
        _windowRegistration = session.RegisterWindow(window);
        window.Closed += async (_, _) =>
        {
            _windowRegistration?.Dispose();
            await session.DisposeAsync();
        };
#endif
        window.Activate();
    }
}
```

`Attach()` is not conditionally compiled: the caller owns the `#if DEBUG` (or equivalent)
development gate. M17 supports one `DispatcherQueue` per session and explicit windows on that
queue. The supported floor is Windows App SDK 2.3.1, target framework
`net8.0-windows10.0.26100.0`, Windows 10 1809 (`10.0.17763.0`), and `win-x64`.

WinUI development and publishing are unpackaged. Use `WindowsPackageType=None`,
`WindowsAppSDKSelfContained=true`, and publish to a fresh directory:

```powershell
dotnet publish MyWinUiApp.csproj -c Release -r win-x64 --self-contained true -o artifacts/winui
```

The publish output must retain the generated `.xbf` and `.pri` resources. MSIX/package identity,
certificates, Store distribution, XAML Islands, and multiple UI threads are outside M17.

## Attach the .NET MAUI agent on Windows

Call `UseXamlMcp()` while building the MAUI app, inside the consuming application's debug gate:

```csharp
using XamlMcp.Maui;

public static MauiApp CreateMauiApp()
{
    var builder = MauiApp.CreateBuilder()
        .UseMauiApp<App>();

#if DEBUG
    builder.UseXamlMcp();
#endif

    return builder.Build();
}
```

M15 supports unpackaged Windows MAUI applications on MAUI 10.0.80. The package does not inspect
the consumer's configuration, so the caller must own the `#if DEBUG` or equivalent development
gate. Android, iOS, and Mac Catalyst attach are not shipped.

When attached, the agent writes a discovery file under `%LOCALAPPDATA%/XamlMcp/instances/`
(override the directory with `XAML_MCP_DIR`) and serves JSON-RPC 2.0 on the named pipe
`xamlmcp.<pid>`, guarded by a per-launch token from the discovery file.

## Connect an AI client

Register the server with your MCP client. For Claude Code:

```
claude mcp add xamlmcp -- xamlmcp
```

or in `.mcp.json`:

```json
{
  "mcpServers": {
    "xamlmcp": { "command": "xamlmcp" }
  }
}
```

The flow: launch your app (with `XAML_MCP=1` if you used option A), then in the AI client
call **`list-apps`** → **`attach(pid)`** → any tool below.

| Tool | Purpose |
|---|---|
| `list-apps` | Running instrumented apps (pid, process, window title, framework) |
| `attach` | Connect to one app; reports its per-tool capability flags |
| `tree` | Visual/logical tree snapshot; the source of node ids |
| `search` | Find nodes by type / name / style class / pseudo-class / text |
| `ancestors` | Ancestor chain of a node |
| `props` | Properties with value, source/priority, automation patterns, command slots |
| `set-prop` | Write a property, or clear a local value (`unset`) |
| `styles` | Applied style selectors and setters (capability-gated) |
| `resources` | Resolved resources visible at a node or app scope |
| `pseudo-class` | Toggle `:pointerover`, `:pressed`, … |
| `screenshot` | PNG of a window or node — returned as a real MCP image |
| `input` | Synthesized clicks, keys, text, wheel |
| `action` | Automation patterns (invoke/toggle/select/…) and bound `ICommand`s |
| `assets` | Enumerate opaque framework asset identifiers (`avares://`, WPF pack, or `xamlmcp-asset:///`) |
| `open-asset` | Read an asset (images as images, text as text) |
| `dialog-wait` | Driver, opt-in: wait for a native dialog (file picker, message box) the app opened |
| `dialog-act` | Driver, opt-in: act on it — `set-file-name`, `accept`, `cancel`, `select-button` |
| `window-list` | Driver, opt-in: the app's top-level windows with state and bounds |
| `window-act` | Driver, opt-in: `activate` / `move` / `resize` / `close` a window |

Two things AI-client authors should know:

- **Observation:** every mutating tool (`set-prop`, `pseudo-class`, `input`, `action`)
  waits a settle window (default 250 ms) and returns a digest of what changed. For rapid
  sequences pass `settleMs: 0` or `observe: false`.
- **Snapshots:** node ids are valid for the snapshot that issued them. `tree`, `search`,
  and any call requesting a non-`"none"` snapshot mint a new one and invalidate all
  earlier ids — a `stale-snapshot` error means re-query, not retry.

### WPF capability notes

- `tree`, type/name/text `search`, `ancestors`, properties, resources, screenshots, routed input,
  actions, observation, and packaged assets are enabled and live-verified.
- WPF has no Avalonia-style class or pseudo-class collection. Style-class/pseudo-class search and
  `pseudo-class` mutation return `unsupported-capability`.
- `styles` is enabled but deliberately degraded: WPF exposes declared styles, setters, triggers,
  and value sources, not a complete applied selector cascade. Read `degraded` and
  `degradationReason` in the result.
- Routed input raises WPF events and reports mechanism `routed`; it does not claim physical mouse,
  focus, capture, or `Mouse.DirectlyOver` equivalence. Non-empty `modifiers` return
  `unsupported-capability` because routed event construction cannot inject modifier state.
  `input-raw` is false because the public `InputManager.ProcessInput` proof failed those
  requirements too.
- WPF screenshots render through `RenderTargetBitmap`. Separate popups must be captured by their
  own tree ref; native child HWND and GPU/airspace content are outside that render.
- `assets` enumerates SDK-generated `*.g.resources` and opens only identifiers it issued. This is a
  compiler convention—WPF has no public package-resource enumeration API—and ordinary copied
  `Content` files are not advertised.

### WinUI capability notes

- Visual `tree`, type/name/text `search`, ancestors, resources, screenshots, semantic actions,
  command slots, unpackaged assets, and bounded observation are enabled and live-verified.
- `tree.logical=false` and `props.complete=false`. Property enumeration uses the documented known
  dependency-property catalog; reads and writes outside it return typed errors rather than a
  completeness claim.
- `styles` is enabled but degraded because WinUI does not expose a complete applied selector
  cascade. Screenshots use `RenderTargetBitmap`; native HWND, airspace/GPU content, and separate
  top-level surfaces retain the documented rendering limits.
- `input` is enabled only for `mechanism: "raw"`; routed injection returns
  `unsupported-capability`. Raw click, move, wheel, key, and type use guarded `SendInput`: the
  registered owner must be the exact foreground root, pointer coordinates must still resolve to
  that HWND, and an explicit keyboard target must accept focus. These checks and injection are not
  atomic, so the residual foreground/z-order race makes this a development-only capability.
- Pseudo-class mutation and style-class/pseudo-class search remain disabled. Visual states are not
  presented as pseudo-classes.
- Assets are rooted in the unpackaged application directory, use opaque `xamlmcp-asset:///`
  identifiers, enforce containment and byte limits, and reject traversal and reparse-point paths.
- Observation is a bounded sampled diff with Window/Popup journaling. Requesting a scoped snapshot
  mints a fresh snapshot and invalidates older node refs, as on the other desktop agents.

### .NET MAUI capability notes

- `tree` must use `scope: "logical"`. Node refs identify MAUI `IVisualTreeElement` objects only;
  native handler `PlatformView` objects are never returned.
- Type/name/text search, ancestors, bindable properties, resources, and command actions are
  enabled and live-verified on Windows.
- Property enumeration uses public static `BindableProperty` fields and is incomplete by design.
  Scalar, enum, color, thickness, rectangle, and point writes are supported where the target type
  permits them; complex object writes return typed errors.
- The only action verb is `command`, discovered from public `ICommand` properties and guarded by
  `CanExecute`.
- Styles, pseudo-classes, screenshots, routed/raw input, non-command actions, assets, observation,
  and native nodes return `unsupported-capability`.
- Pass `observe: false` to MAUI `set-prop` and `action` calls. Omitted observation options mean
  enabled-by-default in protocol v1 and are therefore rejected by the MAUI endpoint.

## Native dialogs & window management (Windows, opt-in)

Native file pickers and message boxes are separate Win32 windows — invisible to `tree` and
unreachable by `input`. The **driver** covers them, off by default and Windows-only:

```
claude mcp add xamlmcp -- xamlmcp --enable-driver
```

The choreography: click the button that opens the dialog (`input`/`action`), then
`dialog-wait` returns a dialog ref plus its structure (button automation ids, whether a
file-name edit exists — never control values), then `dialog-act` drives it semantically.
`window-list`/`window-act` manage the app's own top-level windows (`close` requires
`confirm: true`).

Scope and safety:

- Only dialogs **owned by the attached app's process** are ever matched, and only ones that
  appeared after your last mutating call — pre-existing windows are never touched.
- `set-file-name` paths are validated against `--driver-file-roots <p1;p2;…>` (default: your
  user profile); anything outside is a typed `path-not-allowed` error.
- Elevated (UAC) apps and non-interactive sessions are unsupported and report typed errors.
- Dialog refs go stale on detach, dialog close, or app exit — re-run `dialog-wait`.

## Security model

- **Dev-gated by default** — see the two overloads above; nothing listens unless you
  opted in for that build or launch.
- **Token-first handshake.** Every pipe connection must authenticate with the per-launch
  token from the discovery file before any other method is dispatched; unauthenticated
  calls get a typed error and the connection closes. The token is mandatory, not
  defense-in-depth: OS pipe protection is asymmetric on .NET 8 — Windows gets a real
  current-user ACL via `PipeOptions.CurrentUserOnly`; on Linux/macOS the pipe is a Unix
  socket under `/tmp` where `CurrentUserOnly` is only a connect-time peer-UID check.
  `CurrentUserOnly` is still always set on both sides as best-effort hardening.
- **Discovery files** are written owner-only on Unix (0700 directory, 0600 file) and
  deleted on graceful shutdown; the MCP server prunes entries whose pid is dead or reused
  (process start time mismatch). The token and pipe name never appear in any MCP tool
  output or error message.
- **One authenticated session at a time**; later clients queue at the OS until the
  current session ends.

## Sample

[`samples/SampleApp`](https://github.com/trrahul/AvaloniaAiInspector/tree/master/samples/SampleApp)
is a small Avalonia app wired with
`.AttachXamlMcp()` and something for every tool to touch: a menu bar plus tabbed pages covering
selection, tree, toggle, text, picker, and scroll/virtualization controls — the same pages the
control-interaction matrix suite drives end-to-end. Run it and drive it:

```
XAML_MCP=1 dotnet run --project samples/SampleApp
```

[`samples/MauiSampleApp`](samples/MauiSampleApp) is the Windows MAUI fixture. It is already
debug-gated and runs unpackaged:

```powershell
dotnet run --project samples/MauiSampleApp -f net10.0-windows10.0.19041.0
```

(PowerShell: `$env:XAML_MCP="1"; dotnet run --project samples/SampleApp`.)

[`samples/WpfSampleApp`](https://github.com/trrahul/AvaloniaAiInspector/tree/master/samples/WpfSampleApp)
is the WPF playground. Its Debug build attaches automatically:

```
dotnet run --project samples/WpfSampleApp
```

[`samples/WinUiSampleApp`](samples/WinUiSampleApp) is the self-contained, unpackaged WinUI control
lab. It exposes stable names for inspection, styles and resources, every supported action pattern,
observation digests, screenshots, popup and secondary-window roots, text and binary assets, and a
native file dialog for Driver. Agent attachment remains inside `#if DEBUG`.

```powershell
dotnet run --project samples/WinUiSampleApp -c Debug -p:Platform=x64
```

For unattended inspection, pass the sample's off-screen launch switch:

```powershell
dotnet run --project samples/WinUiSampleApp -c Debug -p:Platform=x64 -- --hidden
```

Run its real-process MCP coverage with:

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj -c Debug --filter FullyQualifiedName~LiveWinUiSampleTests
```

The interactive Driver fact is opt-in because it opens a native desktop dialog:

```powershell
$env:XAMLMCP_DESKTOP_TESTS = "1"
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj -c Debug --filter FullyQualifiedName~WinUiDriverLiveTests
```

The guarded raw-input proof is also desktop opt-in because it moves the real pointer and requires
the test host to receive foreground ownership:

```powershell
$env:XAMLMCP_DESKTOP_TESTS = "1"
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj -c Debug --filter FullyQualifiedName~LiveWinUiInputTests
```

To verify the deployable unpackaged output, publish Release to a fresh directory:

```powershell
$publishDir = "artifacts/winui-sample/$([Guid]::NewGuid().ToString('N'))"
dotnet publish samples/WinUiSampleApp/WinUiSampleApp.csproj -c Release -r win-x64 `
  --self-contained true -p:Platform=x64 -p:WindowsPackageType=None -o $publishDir
```

The output must contain `WinUiSampleApp.exe`, `WinUiSampleApp.pri`, the generated `.xbf` files,
and both `Assets/fixture.txt` and `Assets/fixture.bin`.

## Building from source

```
dotnet build                                 # XamlMcp.slnx
dotnet test                                  # suite on Avalonia 11.3.x
dotnet test -p:AvaloniaTestVersion=12.1.0    # same suite on the 12.x line
```

## License

Apache-2.0 — see [LICENSE](LICENSE).
