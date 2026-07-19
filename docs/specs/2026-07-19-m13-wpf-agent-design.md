# M13 — WPF agent implementation and desktop protocol stabilization

- **Date:** 2026-07-19
- **Status:** implemented and verified (2026-07-19)
- **Depends on:** approved M10 contract and architecture design

## 1. Decision

M13 implements `XamlMcp.Wpf` for modern .NET WPF applications. The agent uses WPF-native APIs
for inspection and rendering, automation providers for semantic actions, and the shared desktop
host for discovery and transport. It implements the existing tool surface wherever WPF preserves
the contract and advertises explicit gaps elsewhere.

M13 validates the provisional protocol against a second desktop, single-process XAML framework.
After the live WPF, MCP, and package gates pass, the protocol becomes stable for desktop
in-process agents. This is a supported-scope guarantee, not proof that the same contract fits
WinUI or cross-platform MAUI unchanged.

Both wire ends ship from this repository, and `XamlMcp.Server` remains the only protocol client.
An exact-match version bump is therefore cheap before external protocol consumers exist. M14 or
M15 may require version 2 or later when WinUI, MAUI logical/native identity, multi-dispatcher
models, or device transport invalidates an M13 assumption.

## 2. Scope

M13 adds:

- `src/XamlMcp.Agent.Hosting` targeting `net8.0`;
- `src/XamlMcp.Wpf` targeting `net8.0-windows`;
- `tests/XamlMcp.Wpf.Tests` targeting `net10.0-windows`;
- `tests/WpfTestHost` for live out-of-process tests;
- `samples/WpfSampleApp` as the public WPF sample;
- Protocol, Server, and Avalonia corrections approved by M10;
- WPF live compatibility gates for the existing M11 Driver surface;
- WPF packaging and documentation.

M13 supports modern .NET WPF only. .NET Framework 4.8 remains outside scope.

### 2.1 Inspector prior art

Visual Studio's [Live Visual Tree and Live Property Explorer](https://learn.microsoft.com/en-us/visualstudio/debugger/debugging-wpf?view=visualstudio)
are the closest first-party behavioral benchmark for inspecting a running WPF app, but their
implementation is proprietary. M13 therefore uses them only to calibrate user expectations.
[Snoop](https://github.com/snoopwpf/snoopwpf) is
the relevant open-source implementation reference; the implementation plan pins commit `c04241f`
where it informed public visual-tree, dependency-property, and resource traversal techniques. M13
does not copy Snoop's private-field shortcuts or treat either inspector's behavior as protocol
proof: repository tests and live package gates remain authoritative.

## 3. Package boundaries

### 3.1 `XamlMcp.Agent.Hosting`

Hosting contains security-sensitive desktop infrastructure shared by Avalonia and WPF:

- `DesktopAgentServer` owns the named pipe and connection loop;
- `DiscoveryFile` owns credential-file lifecycle;
- `DesktopAgentServerOptions` supplies test-only directory and handler overrides;
- `IAgentEndpoint` builds capabilities and handles authenticated requests.

Hosting references `XamlMcp.Protocol`. It references no UI package and defines no UI element,
dispatcher, property, input, rendering, or observation abstraction.

Avalonia migrates to Hosting before WPF uses it. The migration changes namespaces and composition
only; the existing Avalonia host, malformed-frame, authentication, discovery, and live tests must
remain green.

### 3.2 `XamlMcp.Wpf`

The WPF package contains:

```text
AttachExtensions
WpfInspectorEndpoint
Dispatch/
Hosting/
Nodes/
Values/
Interaction/
Observation/
Assets/
```

Each directory owns framework-native code. WPF services share a node registry and roots provider
but otherwise communicate through Protocol DTOs or small WPF-specific collaborators.

### 3.3 Tests and samples

`XamlMcp.Wpf.Tests` runs service and integration tests on dedicated STA threads. `WpfTestHost`
proves discovery, authentication, framing, and RPC behavior in another process. `WpfSampleApp`
shows installation and provides a presentable target for every supported tool.

## 4. Attachment lifecycle

The public entry point is:

```csharp
[Conditional("DEBUG")]
public static void AttachXamlMcp(this System.Windows.Application application);
```

Consumers call it from `App.OnStartup`. `[Conditional("DEBUG")]` removes the call site from the
consumer's Release build. WPF receives no environment-gated attach overload in M13.

Attachment supports the `Application` object's dispatcher as the process's single XamlMcp UI
dispatcher. It filters roots by dispatcher identity and excludes windows created on secondary WPF
UI threads.

Attachment:

1. rejects a null application;
2. returns when the process already owns an agent;
3. composes services over `application.Dispatcher` and `application.Windows`;
4. starts the desktop host;
5. posts a title refresh after initial window creation;
6. registers best-effort shutdown cleanup.

The process owns at most one agent. Repeated calls do not create another pipe or discovery file.

## 5. Request and dispatch flow

```text
MCP client
  -> XamlMcp.Server
  -> named pipe and token authentication
  -> DesktopAgentServer
  -> WpfInspectorEndpoint method registry
  -> serialized WpfDispatcher operation
  -> WPF service
  -> Protocol DTO
  -> MCP content block
```

The endpoint registry binds each RPC method to its capability key, enabled state, and handler.
Capability output derives from this registry plus behavior flags such as search predicates,
raw input, commands, and observation.

Every supported WPF object belongs to the attachment dispatcher, and every access runs there. The
agent neither enumerates nor interacts with objects owned by secondary dispatchers. The pipe loop
and framing stay on background threads.

## 6. Dispatcher semantics

`WpfDispatcher` serializes UI operations through the application's `Dispatcher`. It preserves the
existing timeout contract:

- aborting queued work before execution returns `app-unresponsive`;
- timing out after work starts returns `outcome-indeterminate`;
- caller cancellation attempts to abort queued work and observes abandoned task completion;
- observation settle time extends the mutation timeout budget;
- no mutation runs fire-and-forget.

Tests force both the queued and started timeout branches. Dispatcher priorities must be named in
the tests so a future priority change cannot silently alter ordering.

## 7. Node identity and roots

### 7.1 Identity

`WpfNodeRegistry` uses a weak object-to-id association and a snapshot-scoped dictionary of weak
id-to-object references. A new tree or search snapshot invalidates earlier references. Resolution
validates snapshot id, node id, expected type, and object liveness.

### 7.2 Roots

`WpfRootsProvider` returns visible application windows and separately hosted popup roots.
`Application.Windows` supplies normal windows. Open WPF popups create presentation sources; M13
must enumerate them without exposing unrelated processes or framework-owned invisible sources.

`WpfTopLevelJournal` records window and popup open/close transitions during observation. It must
report a popup that opens and closes within one settle window even when the before and after trees
match.

### 7.3 Traversal

Tree traversal combines visual children from `VisualTreeHelper` with logical children from
`LogicalTreeHelper`. It:

- preserves a deterministic order;
- deduplicates objects reached through both trees;
- prevents cycles;
- applies depth and result limits before allocating unbounded lists;
- reports child counts using the same traversal policy;
- omits Avalonia `classes` key data.

Search supports type, name, and text. Style-class and pseudo-class predicates fail with
`unsupported-capability` before traversal begins.

## 8. Properties and values

`WpfPropertyService` enumerates dependency properties through type descriptors and local values.
It includes supported CLR properties only when the M10 ledger defines stable read semantics.

For each dependency property, the service reports:

- owner and property name;
- normalized value through `ValueDto`;
- read-only state;
- local/default/inherited/style/trigger source through `DependencyPropertyHelper.GetValueSource`;
- automation action verbs and command slots where applicable.

Set and clear use `DependencyObject.SetValue` and `ClearValue`. The service rejects read-only
properties before mutation. `WpfValueCodec` maps Protocol kinds through WPF and BCL type
converters, uses invariant culture for wire values, and preserves existing size limits.

The property source vocabulary stays framework-neutral. WPF-specific detail may appear only in
an additive field approved by M10.

## 9. Styles and resources

### 9.1 Styles

WPF exposes `FrameworkElement.Style`, setters, triggers, and per-property value sources but no
public complete applied-cascade diagnostic. `WpfStyleService` therefore returns:

- reachable explicit and implicit styles;
- declared setters and triggers that the public API exposes;
- normalized source information for requested properties;
- `Degraded: true` with a stable explanation.

The `styles` capability remains true because the method returns useful, specified data.

### 9.2 Resources

`WpfResourceService` walks element resources, logical hosts, windows, application resources, and
merged dictionaries in WPF lookup order. It distinguishes enumerated dictionary entries from a
resolved lookup. Theme-variant legs absent from WPF return an empty collection rather than a
fabricated equivalent.

Resource keys and values pass through bounded `ValueDto` conversion. Lookup failures and
non-serializable values return explicit per-entry degradation instead of aborting the whole list.

## 10. Screenshots

`WpfScreenshotService` captures a window or visual subtree with `RenderTargetBitmap` and encodes
PNG through `PngBitmapEncoder`. It validates:

- target attachment to a presentation source;
- finite positive layout dimensions;
- requested scale and DPI;
- maximum pixel count;
- maximum encoded response size.

The result reports logical size, pixel size, and DPI. Unsupported airspace content such as hosted
child HWNDs may render blank; the result metadata documents this limitation. Capture errors map to
typed contract errors and never return partial PNG data.

## 11. Input and actions

### 11.1 Routed input

`WpfInputService` implements routed click, move, wheel, key, and text operations. It resolves the
target, coordinates, button, and protocol key name before raising events. WPF's public routed-event
constructors cannot inject modifier state, so any non-empty `modifiers` request returns
`unsupported-capability` instead of silently running unmodified. Live tests prove the supported
event and state behavior without claiming focus, capture, or physical-input equivalence.

The protocol key vocabulary remains all 223 names accepted by both shipping Avalonia lines. WPF
maps the 202 same-named `System.Windows.Input.Key` members, returns `unsupported-capability` for the
21 defined protocol names WPF cannot represent, and returns `invalid-query` for names outside the
protocol vocabulary. It does not narrow the protocol to WPF's enum.

Routed injection is attributed as a synthetic mechanism, not physical-input equivalence. Raising
events cannot reproduce every WPF global input state, including `Mouse.DirectlyOver`, capture, and
all focus transitions. Live proofs define the supported behavior; unsupported effects remain
documented capability gaps rather than inferred success.

### 11.2 Raw input

Raw input remains disabled until an executable M13 spike proves that `InputManager` processing
produces correct focus, routing, coordinates, modifiers, and event ordering. Passing only a unit
test is insufficient. The minimum set is click, move, key, and type, matching the shipping Avalonia
raw path. When that set passes, WPF advertises `input-raw`; raw wheel remains
`unsupported-capability` unless separately proved, matching the existing coarse mechanism
capability. If the minimum set fails, `input-raw` remains false.

### 11.3 Actions

`WpfActionService` creates or retrieves WPF automation peers and maps provider interfaces to the
existing verb vocabulary:

- invoke;
- toggle;
- value and range value;
- expand and collapse;
- select, add to selection, and remove from selection;
- scroll.

The advertised `patterns` list contains exactly the verbs dispatch accepts. Unsupported provider
operations return typed errors; they never succeed without changing or confirming state.

`WpfCommandSlots` discovers public `ICommand`-typed properties and matching parameter properties.
Command execution checks `CanExecute` immediately before `Execute`.

## 12. Assets

WPF has public APIs to open a known pack URI but no public API to enumerate all pack resources.
`WpfAssetService` therefore reads the compiler-generated `*.g.resources` manifest through
`ResourceManager`, a stable SDK/compiler convention rather than a WPF enumeration contract. The
`assets` result returns opaque agent-issued identifiers whose WPF representation is an absolute
pack URI. `open-asset` accepts only an identifier returned by enumeration or a pack URI that
resolves under the same application resource scope, and echoes it unchanged.

The service preserves request and server byte caps, probes one byte beyond the effective cap, and
infers content type from the resource path. It never accepts arbitrary file paths or remote URIs.
Both asset capabilities remain false until live and fresh-template package tests prove enumeration
and opening for standard SDK-style WPF `Resource` items.

## 13. Observation

`WpfObservationService` implements the current cycle:

1. fingerprint the selected scope;
2. run one mutation;
3. wait the bounded settle period;
4. fingerprint again;
5. merge structural, property, top-level, and optional render changes;
6. optionally mint a fresh scoped snapshot.

Fingerprints use stable structural paths rather than snapshot node ids. The service caps each
change category while preserving total counts. `WpfTopLevelJournal` supplies transient window and
popup events. Pixel hashing uses the WPF screenshot path and reports unavailable rendering as a
typed or degraded result defined by M10.

## 14. Capabilities

The initial WPF capability table is:

| Capability | State at M13 exit |
|---|---|
| tree/search/ancestors | true |
| search.styleClass/search.pseudoClass | false |
| props/set-prop | true |
| styles | true, degraded result |
| resources | true |
| screenshot | true |
| pseudo-class | false |
| input | true |
| input-raw | false; the public `InputManager.ProcessInput` proof failed target/state/order requirements |
| action/action.command | true |
| assets/open-asset | true; convention-based enumeration passed live and fresh-package proofs |
| observe | true |

Authentication returns this table, and attach surfaces the same values to the MCP client.

### 14.1 Closing evidence

- The direct out-of-process WPF agent loop authenticates by discovery pid/start time and exercises
  every enabled RPC, every disabled predicate, stale refs, PNG bytes, mutation observation, and
  packaged asset opening.
- A real `ModelContextProtocol` 1.4.1 client lists and invokes the complete 15-tool MCP surface and
  verifies image plus text/metadata content blocks.
- The opt-in Driver loop verifies all four Driver tools against a live WPF process: window
  activation/move/resize, baseline-then-delta native picker discovery, structure-only dialog data,
  cancellation, and stale dialog refs.
- The raw-input probe delivered routed events but failed physical target/state/order invariants, so
  `input-raw` remains false. See
  [the findings](2026-07-19-wpf-raw-input-proof-findings.md).
- A fresh SDK 10.0.301 WPF template installed `XamlMcp.Wpf` 0.1.0-dev from a local feed, copied the
  README attach snippet, appeared in `list-apps`, and returned a non-empty tree in Debug. Its
  Release build emitted no discovery file.
- WPF resource enumeration/open passed in both the dedicated fresh-template proof and the package
  consumer gate. It remains explicitly convention-based because WPF exposes no public enumeration
  API.
- Tree output now defaults to and rejects requests above a wire-safe depth of 24, closing M12's
  serializer-depth failure with a typed `invalid-query` for over-depth requests.

## 15. Error handling

WPF services translate expected framework failures at their boundary:

| Condition | Contract result |
|---|---|
| old or dead node reference | `stale-snapshot` |
| unsupported pseudo/style predicate | `unsupported-capability` |
| malformed key, URI, property, pattern, or value | `invalid-query` |
| read-only property mutation | `not-settable` |
| value conversion or set validation fails | `invalid-query` |
| command reports `CanExecute == false` | `cannot-execute` |
| target lacks requested automation provider | `cannot-execute` |
| queued dispatcher work aborted | `app-unresponsive` |
| started dispatcher work times out | `outcome-indeterminate` |
| image, asset, tree, or list exceeds bounds | `too-large` or truncated result as specified |
| target closes during operation | `stale-node` |

Unexpected exceptions become bounded internal errors with no token, pipe name, filesystem secret,
or unrestricted framework object text.

## 16. Testing strategy

### 16.1 STA fixture

Tests create a dedicated STA thread, install a WPF `Dispatcher`, and host controls in a hidden
`HwndSource` or hidden `Window`. Fixture disposal closes presentation sources, drains dispatcher
work, requests shutdown, and joins the thread with a timeout.

### 16.2 Service tests

Each service tests success, limits, stale references, unsupported inputs, and disposal races.
Property tests cover read/write/clear and value-source categories. Tree tests cover mixed
visual/logical children, popups, deduplication, and cycles. Interaction tests assert actual control
events and state on representative controls. M16 owns the exhaustive WPF control-pattern matrix.

### 16.3 Contract tests

Serialization tests pin every WPF-used DTO and normalized vocabulary. Capability tests prove that
routing and advertisement cannot drift. Server tests prove framework-neutral MCP descriptions and
image content blocks.

### 16.4 Live tests

`WpfTestHost` runs as another process. Tests discover it, authenticate, and call every enabled RPC.
One live loop executes:

```text
list-apps -> attach -> tree -> search -> props -> set-prop -> screenshot
                    -> input -> action -> observe -> assets -> open-asset
```

The loop also asserts disabled pseudo-class and search predicates as typed capability errors.

A separate opt-in Driver loop starts the server with `--enable-driver` and executes:

```text
window-list -> window-act activate/move/resize
input/action opens native dialog -> dialog-wait -> dialog-act cancel
```

The dialog uses a native file or folder picker supported by the M11 Driver matrix. The test proves
process ownership, baseline-then-delta matching, WPF window discovery, dialog-ref lifetime, and
typed Driver errors. M13 may change Driver code only to fix a verified WPF compatibility defect;
it does not widen the Driver tool surface.

### 16.5 Real MCP gate

A real MCP client lists and invokes every exposed agent tool against `WpfSampleApp`. A second run
with `--enable-driver` invokes `window-list`, a non-destructive `window-act`, `dialog-wait`, and
`dialog-act cancel`. The client receives screenshots as image content, observes a mutation digest,
and opens a text or image resource.

### 16.6 Package gate

A fresh modern .NET WPF template installs `XamlMcp.Wpf` from the local package feed, follows only
the README, compiles the debug-only attach call, appears in `list-apps`, and completes a tree call.
A Release build proves that the attach call site is absent.

## 17. Implementation sequence

M13 uses contract-first vertical slices:

1. apply approved Protocol, Server, package-description, and support-matrix corrections;
2. extract Hosting and migrate Avalonia;
3. add WPF project and STA fixture;
4. implement attach, dispatcher, endpoint, roots, tree, search, and ancestors;
5. implement properties, styles, and resources;
6. implement screenshots and assets;
7. implement routed input, actions, and commands;
8. implement observation and popup/window journaling;
9. add live host, sample, Driver, MCP, and package gates;
10. run review gates and stabilize the protocol.

Each slice ends green. Experimental raw-input work stays isolated until its live proof passes.

## 18. Exit criteria

M13 closes when:

- all enabled tools pass unit and live tests;
- all disabled features return typed capability errors;
- Avalonia retains its behavior after Hosting and protocol migration on both supported package
  lines (11.3.x and 12.x);
- malformed framing and authentication tests remain green;
- the WPF hidden-HWND suite has no leaked dispatchers or presentation sources;
- a real MCP client completes the full WPF workflow;
- all four opt-in Driver tools complete the WPF live choreography;
- a fresh WPF template passes the package gate;
- documentation describes WPF capabilities and degraded styles accurately;
- the living framework feature matrix reflects live-verified WPF and Driver support;
- review gates find no unresolved findings;
- the protocol version and desktop in-process stability statement match the implementation.

## 19. Non-goals

M13 excludes:

- .NET Framework WPF;
- visual-state mutation;
- style-class or pseudo-class emulation;
- arbitrary-process inspection;
- windows or controls owned by secondary WPF UI-thread dispatchers;
- UI Automation as the primary tree or property model;
- WinUI or MAUI implementation;
- new Driver tools or broader Driver scope;
- exhaustive per-control interaction coverage, which belongs to M16;
- mobile or remote transport;
- broad cross-framework UI adapters.
