# Framework feature matrix

This page summarizes support in the current source, including the Avalonia additions listed under
[Unreleased](../CHANGELOG.md#unreleased). The published `1.0.0` release predates those additions.
The capability map returned by an attached agent is authoritative for that process because some
operations depend on the platform, control, or runtime API.

## Support levels

| Level | Meaning |
|---|---|
| Supported | Available with full protocol behavior for the framework |
| Limited | Available with documented platform, fidelity, or node restrictions |
| Unsupported | The framework does not provide this capability |
| N/A | The capability does not apply |

## Supported frameworks

| Framework | Package | Runtime model | Current limits |
|---|---|---|---|
| Avalonia 11.3.18 and 12.x | `XamlMcp.Avalonia` | In-process agent on .NET 8+ | Some style and raw-input behavior is capability-gated |
| Modern .NET WPF | `XamlMcp.Wpf` | Windows desktop; one application dispatcher | No pseudo-classes; styles and routed input have documented fidelity limits |
| WinUI 3 | `XamlMcp.WinUI` | Self-contained unpackaged x64; Windows App SDK 2.3.1 | One `DispatcherQueue`; explicit windows; visual tree only |
| .NET MAUI 10.0.80 | `XamlMcp.Maui` | Windows and debuggable Android API 24+ applications | Logical tree only; Android screenshots require API 26+; iOS and Mac Catalyst unsupported |

## Discovery and transport

| Capability | Avalonia | WPF | WinUI | MAUI |
|---|---|---|---|---|
| `list-apps` and opaque instance IDs | Supported | Supported | Supported | Limited on Android |
| Token-authenticated attachment | Supported | Supported | Supported | Supported |
| Current-user Windows named pipe | Supported | Supported | Supported | Windows only |
| ADB-forwarded device-loopback transport | N/A | N/A | N/A | Android only |

Android discovery reads a per-launch descriptor from app-private storage through debuggable
`run-as`. The server creates an ADB forward only while it owns the connection.

## Inspection and mutation tools

| Tool or capability | Avalonia | WPF | WinUI | MAUI |
|---|---|---|---|---|
| `tree` | Supported | Supported | Limited: visual only | Limited: logical only |
| compact semantic `tree` profile | Supported | Supported | Limited: visual only | Limited: logical only |
| `search` by type, name, or text | Supported | Supported | Supported | Limited: logical only |
| `search` by automation id | Supported | Supported | Supported | Limited: logical only |
| durable `target` locators and typed ambiguity | Supported | Supported | Supported | Limited: logical only |
| style-class search | Supported | Unsupported | Unsupported | Limited |
| pseudo-class search | Supported | Unsupported | Unsupported | Unsupported |
| `ancestors` | Supported | Supported | Supported | Limited: logical only |
| `props` | Supported | Supported | Limited inventory | Limited inventory |
| runtime node to XAML source location | Supported | Unsupported | Unsupported | Limited: diagnostics opt-in |
| `set-prop` | Supported | Supported | Limited by property catalog | Limited by bindable-property type |
| `set-prop` `Uri` reference targets | Supported | Supported | Supported | Supported |
| `styles` | Limited | Limited | Limited | Limited |
| `bindings` | Limited: runtime and composite details | Supported | Unsupported | Unsupported |
| `failures` action-correlated XAML evidence | Supported | Supported | Unsupported | Unsupported |
| `resources` | Supported | Supported | Supported | Limited |
| `pseudo-classes` discovery | Supported: declared/inherited and active names | Unsupported | Unsupported | Unsupported |
| `pseudo-class` mutation | Supported | Unsupported | Unsupported | Unsupported |
| `screenshot` | Supported | Limited | Limited | Limited by platform and API level |
| `screenshot` same-capture node map | Supported | Supported | Unsupported | Unsupported |
| `wait-for` deterministic state polling | Supported | Supported | Unsupported | Unsupported |
| `hit-test` ordered coordinate stack | Supported | Supported | Supported | Limited: logical nodes and bounded geometry |
| `input` | Supported | Limited: routed | Limited: raw only | Limited by platform |
| `action` | Limited by node | Limited by provider | Limited by provider | Limited by platform and provider |
| command actions | Limited by node | Limited by node | Limited by node | Limited by node |
| `assets` and `open-asset` | Supported | Supported | Supported | Limited to packaged `MauiAsset` items |
| mutation digest | Supported | Supported | Limited sampled diff | Limited sampled diff |
| scoped observed snapshot | Supported | Supported | Limited | Limited |
| optional pixel hash | Supported | Limited | Limited | Limited by screenshot support |

## Action patterns

`props.patterns` lists the verbs accepted by `action` for a specific node. A framework can support
a verb while a particular node returns a typed unsupported error.

| Action verb | Avalonia | WPF | WinUI | MAUI |
|---|---|---|---|---|
| `invoke` | Limited by node | Limited by provider | Limited by provider | Limited by platform and provider |
| `toggle` | Limited by node | Limited by provider | Limited by provider | Limited by platform and provider |
| `value` | Limited by node | Limited by provider | Limited by provider | Limited by platform and provider |
| `rangeValue` | Limited by node | Limited by provider | Limited by provider | Limited by platform and provider |
| `expand` / `collapse` | Limited by node | Limited by provider | Limited by provider | Limited by platform and provider |
| `select` | Limited by node | Limited by provider | Limited by provider | Limited by platform and provider |
| `addToSelection` / `removeFromSelection` | Limited by node | Limited by provider | Limited by provider | Limited by platform and provider |
| `scroll` | Limited by node | Limited by provider | Limited by provider | Windows only for absolute percentages |
| `command` | Limited by `ICommand` and `CanExecute` | Limited by `ICommand` and `CanExecute` | Limited by `ICommand` and `CanExecute` | Limited by `ICommand` and `CanExecute` |

## Framework constraints

### Avalonia

- The compatibility layer supports Avalonia 11.3.18 and 12.x.
- Tree responses have a wire-depth bound. Node IDs remain valid only for their issuing snapshot.
- Style diagnostics and raw input depend on runtime capabilities.
- Pseudo-class discovery combines inherited `PseudoClassesAttribute` metadata with active runtime
  names. Inactive undeclared custom names are not discoverable; bounded results flag truncation.
- Binding diagnostics report effective modes for reflection, compiled, template, indexer, and
  multi-bindings. Mode inspection probes known runtime members, including private fields, on Avalonia
  11.3/12.x; an unavailable or unrecognized expression contract leaves an explicit `bindings.mode`
  gap without disabling the other diagnostics. `Default` reflects the instantiated direction,
  including property metadata overrides and template bindings' `OneWay` default. On verified
  Avalonia 11.3.18 and 12.1.0 runtimes, `MultiBinding` reports effective `OneWay` behavior even
  when the declaration requests `OneTime`: the runtime continues following child changes and
  does not write target edits back. This inference is limited to those versions because the
  expression retains no mode field; unverified versions keep an explicit mode gap for multi-bindings.
- Native `MultiBinding` inputs are inspected through guarded internal runtime members and returned
  in order under `children`, including nested bindings, their available diagnostics, and retained
  errors. The aggregate converter type is also reported. Parent path/source/sourceType are not
  applicable and remain null without gaps. Child rows keep the enclosing target property as context;
  their current values and errors belong to the individual inputs, which can fail even when the
  aggregate reports no error. For child sources, child values, and the aggregate result, inspection
  preserves scalar values and reports application objects and collections by type. This avoids
  rereading getters through `ToString()` or consuming deferred sequences.
- Binding trees share a limit of 256 rows across roots and children, with at most 8 levels including
  the root. Missing runtime contracts, truncated subtrees, cycles, and uninstantiated child slots
  produce explicit gaps. Uninstantiated slots retain their input position as an inactive unknown
  child; inspection never starts, restarts, or reevaluates bindings to fill missing state.
- Retained binding exceptions are returned as structured `errors[].exception`
  details: type, message, stack trace, inner exceptions (including aggregate branches), and `Data`.
  For aggregates with children, the message reports the direct child count to avoid recursively
  formatting unbounded branches.
  Exception capture does not re-evaluate the binding. Unavailable runtime contracts and error states
  with no retained exception remain explicit gaps; an exception that Avalonia only logs cannot be
  reconstructed later. Source, path, converter, current value, status, DataContext origin, and template
  identity remain available.
- Exception details are bounded to 8 levels, 64 nodes, and 16,384 UTF-16 text units across one
  `bindings` response. Individual messages retain at most 1,024 units and stack traces 4,096. Core
  exception fields and branches are captured before optional `Data`, so a large dictionary cannot
  displace the rest of that exception tree. Omitted details or unreadable fields set `truncated`
  and a diagnostic gap.
- Exception `Data` contains typed key/value entries, preserving non-string keys and invariant scalar
  text. Complex values expose only their type with `omitted: true`; their properties, collections,
  and arbitrary `ToString()` methods are not evaluated. Data is limited to 32 entries per exception,
  128 entries per response, and 1,024 UTF-16 units per scalar; type names and values share the existing
  exception text budget. Empty data has an empty `entries` list with both flags false; `unavailable`
  identifies failed reads (possibly after partial capture), and `truncated` identifies omitted data.
  A missing `data` field means the producing agent did not inspect it. Getter and enumerator failures
  preserve other exception details; size limits do not guarantee that application-defined getters
  or enumerators return promptly. These diagnostics may include application values and source paths;
  the separate `failures` log keeps its existing redaction policy.
- `failures` starts bounded binding/dispatcher capture before the first mutation or query. Mutation
  results provide the cursor used to retrieve only later evidence; substituted values are omitted.

### WPF

- The agent supports modern .NET WPF and one application UI dispatcher.
- WPF has no Avalonia-style class or pseudo-class collection.
- Style results describe declared styles, setters, triggers, and value sources rather than a full
  applied selector cascade.
- Routed input does not claim physical mouse, focus, capture, or global modifier equivalence.
- Screenshots cannot capture native child HWND or GPU/airspace content.
- Binding diagnostics include `Binding`, `MultiBinding`, and `PriorityBinding`. Converter failures
  retained by the binding expression are classified; exceptions that escape directly to application
  code are not retained by WPF for later inspection.
- `failures` starts bounded WPF binding/dispatcher capture before the first mutation or query and
  removes quoted values. The monitor preserves existing listeners. Its required process-wide WPF
  trace refresh cannot be reversed, but detach removes XamlMcp's listener and restores its level.

### WinUI

- The package compiles for `net8.0-windows10.0.19041.0`, runs from Windows 10 1809, and supports
  Windows App SDK 2.3.1.
- Applications must be self-contained, unpackaged, and x64. MSIX, Store distribution, XAML
  Islands, and multiple UI threads are unsupported.
- Property enumeration uses a known dependency-property catalog and reports `complete: false`.
- Raw input requires the registered owning window to remain the exact foreground destination.
  Foreground validation and OS injection are not atomic.
- Binding diagnostics are unsupported and return a typed capability error.
- `failures` is unsupported pending M38 parity work.

### .NET MAUI

- The agent exposes MAUI logical nodes, not native handler views.
- Property enumeration covers public static `BindableProperty` fields and is incomplete.
- Windows uses guarded raw input. Android uses activity/view-stack routed input.
- Android supports API 24+. PixelCopy screenshots require API 26+ and use a Canvas fallback for
  ordinary views where available.
- iOS and Mac Catalyst are unsupported.
- Binding diagnostics are unsupported and return a typed capability error.
- `failures` is unsupported pending M38 parity work.

## Windows Driver tools

The optional Driver runs in `XamlMcp.Server` when started with `--enable-driver`. It is available
for Avalonia, WPF, WinUI, and MAUI Windows processes.

| Tool | Windows | Non-Windows |
|---|---|---|
| `dialog-wait` | Supported | Unsupported |
| `dialog-act` | Supported | Unsupported |
| `window-list` | Supported | Unsupported |
| `window-act` | Supported | Unsupported |

The Driver accepts only windows owned by the attached process. It rejects elevated applications,
non-interactive sessions, stale references, and file paths outside configured roots.

## Release and local proof surface

| Capability | Status |
|---|---|
| `xamlmcp check` setup and reachability diagnostics | Supported |
| `xamlmcp init` explicit MCP client registration | Supported |
| `xamlmcp run` schema-versioned public-tool scenarios | Supported |
| Rebuild-aware `attach(waitForReplacement)` | Supported server-side; new process identity, token, and snapshot namespace |
| Local package-only release proof | Supported for all seven consumer legs |
| Repeatable inspection benchmarks | Supported locally; no regression budget is enforced yet |
