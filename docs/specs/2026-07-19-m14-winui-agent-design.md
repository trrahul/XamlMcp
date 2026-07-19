# M14 WinUI agent architecture

- **Date:** 2026-07-19
- **Status:** approved design; implementation assigned to M17; no WinUI support ships in M14
- **Contract:** protocol v1, classified by the [M14 ledger](2026-07-19-m14-winui-contract-ledger.md)
- **Deployment:** self-contained unpackaged WinUI 3 only

## 1. Package and ownership boundary

```text
WinUI application
  -> XamlMcp.WinUI
       -> XamlMcp.Agent.Hosting
            -> XamlMcp.Protocol
       -> XamlMcp.Protocol
       -> Microsoft.WindowsAppSDK 2.3.1
```

`XamlMcp.WinUI` targets `net8.0-windows10.0.26100.0`, declares
`SupportedOSPlatformVersion=10.0.17763.0`, and is a normal NuGet library consumed by an unpackaged
application. It owns every WinUI type, UI-thread service, window/popup subscription, registry, and
value codec. `XamlMcp.Agent.Hosting` remains unchanged and references no presentation framework.

There is no generic cross-framework UI object model. Avalonia, WPF, and WinUI share Protocol and
desktop Hosting because those seams already exist and are smaller than the frameworks' different
tree, property, rendering, input, and automation models.

## 2. Application integration and lifecycle

The public integration is explicit because WinUI has no global `Application.Windows` collection:

```csharp
private readonly WinUiXamlMcpSession _xamlMcp = WinUiXamlMcp.Attach();

protected override void OnLaunched(LaunchActivatedEventArgs args)
{
    _window = new MainWindow();
    _xamlMcp.RegisterWindow(_window);
    _window.Activate();
}
```

`Attach()` is development-gated in the same way as the other agents and returns one process
session. `RegisterWindow(Window)` must run on the session's owning UI thread before or immediately
after activation. It is idempotent for the same live Window, hooks activation/closed events, and
returns a registration token for explicit early removal. A Window on a different
`DispatcherQueue` is rejected at registration; M17 supports multiple windows on one queue, not
multiple independent UI threads.

The first registered Window with a live XamlRoot starts one `DesktopAgentServer`; activation binds
or refreshes the XamlRoot and discovery title. Closing/unregistering removes the root and journals
the lifecycle, but the process-scoped server and authentication token remain stable across Window
churn. `DisposeAsync` permanently closes the server and removes its discovery credential before it
attempts DispatcherQueue cleanup; an unavailable queue cannot keep the credential alive. The agent
never shuts down the application or its DispatcherQueue.

Attach flow:

1. The app creates the session and registers its Window.
2. The registry records the Window and owning DispatcherQueue, then binds content/XamlRoot on activation.
3. Hosting writes the normal current-user discovery file with `frameworkId=winui`.
4. `list-apps` returns sanitized metadata; `attach` authenticates over the existing named pipe.
5. The server receives one immutable capability map, then forwards requests to the endpoint.
6. The endpoint validates capability and request syntax before dispatching to the owning queue.
7. Window close removes that registration; session disposal removes all subscriptions, invalidates
   snapshots, and deletes discovery state before a replacement session may attach.

## 3. Service composition

`WinUiInspectorEndpoint : IAgentEndpoint` composes focused internal services over shared registries:

| Service | Responsibility |
|---|---|
| `WinUiWindowRegistry` | Explicit Window/XamlRoot ownership, lifecycle, primary-root selection |
| `WinUiPopupRegistry` | `GetOpenPopupsForXamlRoot`, nested popup roots, ordered open/close journal |
| `WinUiDispatcher` | Serialized `TryEnqueue`, timeout classification, caller cancellation |
| `WinUiNodeRegistry` | Weak snapshot-scoped IDs and owning XamlRoot/queue metadata |
| `WinUiTreeService` | Bounded visual forest, search, visual ancestors |
| `WinUiPropertyService` / `WinUiValueCodec` | Known dependency-property catalog, read/set/clear, bounded values |
| `WinUiStyleService` / `WinUiResourceService` | Explicitly degraded style reconstruction and bounded dictionary walk |
| `WinUiScreenshotService` | Root/element/open-popup `RenderTargetBitmap`, PNG and size limits |
| `WinUiActionService` | Automation providers, explicit control fallbacks, command slots, postconditions |
| `WinUiAssetService` | Approved unpackaged asset roots and opaque identifier round-trip |
| `WinUiObservationService` | Fingerprints, settle interval, render hash, top-level journal diff |

No `WinUiInputService` is registered while `input=false`. Disabled methods are still recognized by
the endpoint and fail with error 1012 before service lookup.

## 4. Trees, identity, and dispatch

Each snapshot walks the registered Window content roots and the currently open popups associated
with each XamlRoot. Roots are deduplicated by object identity. `VisualTreeHelper` supplies children
and ancestors. `scope=logical` is rejected under `tree.logical=false`; a visual walk is never
mislabelled logical.

Node IDs are weak references scoped to one snapshot. Each entry also records its registered root
and DispatcherQueue. A later tree/search/observed snapshot invalidates old IDs. Detach, collection,
unregistration, wrong XamlRoot, or snapshot mismatch maps to the existing stale errors.

All UI operations are serialized on the owning queue. `TryEnqueue=false`, application teardown,
or caller cancellation before delegate entry maps to `app-unresponsive` only when the guard proves
the delegate did not run. A deadline after entry maps to `outcome-indeterminate`. Since
DispatcherQueue exposes no operation handle, cancellation after entry is cooperative between
bounded service steps; it never aborts the framework dispatcher.

## 5. Capability source of truth

One immutable descriptor table owns RPC name, capability key, enabled state, handler, and any
detail-key requirements. `BuildCapabilities` and `HandleAsync` read that table, preventing
advertisement/routing drift.

| Capability | M17 value | Fidelity/behavior |
|---|---:|---|
| `tree`, `search`, `ancestors` | true | Visual scope; `tree.logical=false`; registered windows/popups only |
| `props`, `set-prop` | true | Known-DP inventory; `props.complete=false`; source is local/non-local |
| `styles` | true | Every result is explicitly degraded with a reason |
| `resources` | true | Bounded public resource dictionaries |
| `screenshot` | true | Software rendering; detached/collapsed/native-airspace targets fail honestly |
| `pseudo-class`, `search.pseudoClass`, `search.styleClass` | false | No VisualState alias |
| `input`, `input-raw` | false | No global OS synthesis and no fabricated routed-event equivalence |
| `action`, `action.command` | true | Per-verb provider/control path with postcondition; node-dependent |
| `assets`, `open-asset` | true | Approved unpackaged roots and opaque IDs |
| `observe` | true | Bounded sample and journal, not a global-quiescence claim |

Provider absence, `NotImplementedException`, failed action postcondition, unsupported render target,
unrecognized asset, incomplete logical scope, and disabled input are translated at their service
boundaries. Existing protocol error numbers and kebab-case names remain unchanged. Unexpected
exceptions remain internal errors and acquire no stable wire meaning.

## 6. Properties, rendering, actions, and observation

The property catalog combines dependency properties publicly reachable from registered framework
types and local values encountered on live nodes. It returns only properties it can identify
honestly; it does not claim complete attached-property discovery. Effective values round-trip
through the existing ValueDto vocabulary. Set/clear uses `SetValue`/`ClearValue`, with owner
selection and read-only/conversion failures mapped deliberately.

Resources walk element/ancestor/application dictionaries with bounded precedence. Styles expose
reachable `Style`, `BasedOn`, setters, templates, and visual-state metadata but always mark the
result degraded. Visual-state inspection is a possible later additive feature, not pseudo-class
support.

Screenshot capture uses `RenderTargetBitmap` and preserves premultiplied-alpha/DPI evidence in a
bounded PNG. Action mechanism is selected per verb: invoke uses automation providers and selection
prefers them, with a selection-mode-aware `SelectorItem` fallback when a peer is unavailable. Known
WinUI controls may use public control APIs for toggle, value, range, expand/collapse, and scroll,
with automation providers covering generic or custom elements. Protocol-v1 `ActionResult`
has no mechanism member, so results report only the executed pattern and available resulting state,
not `automation-provider`/`control-api` attribution. State-bearing control paths read state back,
three-state toggles preserve Indeterminate, and disabled controls reject command execution.
Commands use explicit stable property names when multiple populated slots exist.

Observation records a before fingerprint and journal version, runs the mutation, waits the clamped
0–5000 ms interval, yields accepted queue work, then records the after state. Structural/property
diffs, optional render hash, and monotonic Window/Popup journal entries form the digest. Repeating
animations may continue; `SettleMs` is a bounded sample interval, never a quiescence guarantee.

## 7. Unpackaged assets and publish design

M17 develops and tests only `WindowsPackageType=None` with `WindowsAppSDKSelfContained=true` and
`win-x64`. The app has no package identity. The service enumerates only configured content roots
under the published app directory and emits `xamlmcp-asset:///...` identifiers. Canonicalization,
root containment, identifier scheme, byte limit, MIME inference, and exact round-trip are checked
before bytes leave the process.

The WinUI project includes a publish target that copies generated application XBF and PRI files to
`PublishDir`; a fresh publish must contain and launch with those resources outside `bin`. NuGet
package version inherits the repository's `0.1.0-dev` during M17. MSIX manifests, certificates,
package identity, Store upload, framework-dependent deployment, and single-file publishing are not
implementation gates.

## 8. Verification architecture

`WinUiDispatcherFixture` owns one STA test thread, initializes WinUI, creates a hidden/visible test
Window, registers it, and disposes the session on the same queue. Tests split into:

- pure unit tests for DTO validation, registries, IDs, capability routing, codecs, asset path
  policy, journal diff, and error translation;
- live WinUI tests for XamlRoot, popup, rendering, automation providers, resources, dispatcher
  races, and observation;
- `WinUiTestHost` for real pipe/auth/discovery tests;
- `WinUiSampleApp` as the public integration sample and real MCP workflow target;
- a fresh unpackaged template consumer that references the produced NuGet package, publishes
  self-contained, and launches only from its publish directory.

The initial CI image is the explicit GitHub-hosted `windows-2025` x64 label, not the moving
`windows-latest` alias. The job installs/pins .NET 8 and 10 SDKs, restores Windows App SDK 2.3.1,
and runs unit/live tests in an interactive desktop-capable session where required. GitHub currently
lists `windows-2025` as a supported hosted-runner label in its
[runner reference](https://docs.github.com/en/actions/reference/runners/github-hosted-runners).

| Enabled capability | Required production proof |
|---|---|
| attach/auth/capabilities | `WinUiTestHost` discovery, wrong/right token, live getCapabilities, cleanup |
| tree/search/ancestors | Multi-window and nested-popup visual forest, paging/bounds/stale IDs; logical rejection |
| props/set-prop | Known/local/attached DP rows, source degradation, codecs, clear/read-only/ambiguity |
| styles/resources | Theme/resource precedence plus non-empty style degradation reason |
| screenshot | Window/element/open popup, DPI/alpha/background/cap and unsupported targets |
| action/command | At least one real control for every advertised verb; resulting-state, selection-guard, disabled-command, and no-op coverage |
| assets/open-asset | Fresh publish exact bytes/MIME plus cap/traversal/missing/scheme failures |
| observe | Add/remove/property/render-only, popup/window transients, animation, settle/cancel/caps |
| Driver tools | One WinUI native dialog and window choreography through MCP |

Every disabled capability has a table-driven endpoint and MCP test asserting error 1012. Final M17
gates also run all Avalonia 11.3/12.x, WPF, Protocol, Server, and Driver suites to prove isolation.

## 9. M17 boundary

M17 implements this design without expanding into input synthesis, logical-tree emulation,
visual-state tooling, multiple UI threads, MSIX, XAML Islands, UWP, MAUI, or exhaustive
control-by-control certification. A later WinUI control matrix can follow the M12/M16 pattern after
the representative tool surface ships.
