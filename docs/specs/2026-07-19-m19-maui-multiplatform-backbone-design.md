# M19: .NET MAUI multiplatform inspector backbone

**Status:** implemented and verified (2026-07-20); amended by the approved Android release-gate
amendment and the M18 local-preview compatibility decision (2026-07-23)

**Date:** 2026-07-19

**Builds on:** `docs/specs/2026-07-19-m15-maui-agent-design.md` and the immutable `m15` tag

**Amends:** the roadmap's M19 Android milestone into the Windows/Android MAUI backbone milestone

> **2026-07-23 compatibility amendment:** M19 originally required Android API 26 so every supported
> Android consumer could use `PixelCopy`. M18 supersedes that package-floor decision: the package
> floor becomes API 24, inspection and non-screenshot capabilities remain supported on API 24–25,
> and screenshot capability is advertised only on API 26+. A direct screenshot request on API
> 24–25 returns the established typed unavailable-capability result without calling `PixelCopy`.
> API 24 is deliberately preferred over .NET 10's technically supported API 21 floor because
> [.NET 11 raises its Android minimum to API 24](https://learn.microsoft.com/en-us/dotnet/core/compatibility/maui/11/android-minimum-api-level).
> The original API-26 evidence and completed M19 implementation plan remain historical records;
> `docs/plans/M18-packaging-release.md` owns the code, fresh-consumer, emulator, and feature-matrix
> changes required to implement this amendment.

## 1. Decision

M19 will ship one multi-target `XamlMcp.Maui` package with a shared MAUI inspection core and
working Windows and Android backends. The package will define the seams required by an iOS backend,
but it will not advertise iOS support until a later milestone passes Mac-hosted simulator and
physical-device gates.

M19 keeps protocol version 1 and keeps MAUI node references logical. Platform views remain an
internal execution detail. This design does not introduce a native-node protocol, change Avalonia's
agent architecture, or claim that one framework's platform adapter fits another framework.

M15 remains the shipped Windows logical-slice anchor. Its design, closeout commit, and `m15` tag
remain immutable evidence. M19 extends that slice, completes the Windows backend, and adds Android.
M19 remains open until every exit gate in section 18 passes.

## 2. Goals

M19 has six goals:

1. Keep one public package and one `UseXamlMcp()` integration call across MAUI targets.
2. Share logical inspection behavior across Windows, Android, and a future iOS backend.
3. Ship complete, honest Windows and Android capability maps backed by live evidence.
4. Isolate lifecycle, transport, rendering, input, automation, and packaged-file behavior behind
   small platform interfaces.
5. Preserve existing desktop named-pipe behavior and protocol-v1 node identity.
6. Leave an iOS implementation boundary that can be completed on a Mac without restructuring the
   shared core.

"Complete" means every applicable public MCP tool either works and passes its required live gate or
returns the established typed capability error. It does not mean inventing MAUI pseudo-classes,
claiming complete bindable-property enumeration, or exposing native objects as logical nodes.

## 3. Non-goals

M19 excludes:

- public WinUI, Android `View`, or UIKit node IDs;
- protocol v2 or a cross-framework layered-node model;
- iOS or Mac Catalyst support claims;
- Avalonia Linux, macOS, Android, or iOS implementation work;
- Android system-dialog automation comparable to `XamlMcp.Driver`;
- release-mode or production-app enablement;
- trimming, NativeAOT, single-file, Store, Play Store, or App Store distribution;
- exhaustive control-by-control certification.

M19 may change shared hosting and server transport internals when Android requires it. Such changes
must remain transport-neutral and preserve the behavior of Avalonia, WPF, and WinUI agents.

## 4. Package and target shape

`XamlMcp.Maui` remains the only public MAUI agent package. Its project will contain these targets:

| Target | Purpose |
|---|---|
| `net10.0` | Shared core, pure tests, and the unsupported-platform fallback |
| `net10.0-windows10.0.19041.0` | Windows lifecycle, named pipe, WinUI rendering/actions, and Win32 input |
| `net10.0-android` | Android lifecycle, ADB-forwarded transport, rendering, routed input, and actions |

The implemented M19 baseline raised MAUI 10.0.80's template floor from API 21 to API 26 because
API 26 provides the `PixelCopy` window path used by its advertised screenshot fidelity. The
2026-07-23 compatibility amendment lowers the supported package floor to API 24 while retaining
API 26 as the screenshot floor. The Android target and build-transitive check must reject a
consumer below API 24. On API 24–25 the agent reaches runtime, advertises its supported
non-screenshot capabilities, omits screenshot capability, and returns the established typed
unavailable-capability result for a direct screenshot request without calling `PixelCopy`.

A future Mac-hosted build will add `net10.0-ios`. Until then, the neutral target contains only the
interfaces and shared logic required by that backend. The package must not advertise iOS
capabilities or imply that a Windows build verified UIKit behavior.

Platform source files use target-specific folders and compile items, not a growing set of
method-level `#if` branches. Conditional code remains at composition and public-entry boundaries.

Adding `net10.0-android` makes the .NET MAUI Android workload a documented prerequisite for a full
solution restore, build, or pack. Repository setup and CI install the pinned workload before those
commands. Android device/emulator tests remain opt-in, so ordinary `dotnet test` does not require
ADB, a running emulator, or a connected device.

## 5. Component model

The shared core and platform adapters have separate responsibilities:

| Component | Responsibility |
|---|---|
| `MauiInspectorComposition` | Composes one endpoint from shared services and the current platform adapter |
| `MauiNodeRegistry` | Issues weak, snapshot-scoped IDs for MAUI logical objects only |
| `MauiTreeService` | Logical tree, type/name/text/style-class search, and logical ancestors |
| `MauiPropertyService` | Public `BindableProperty` catalog, read/set/clear, value conversion |
| `MauiStyleService` | XAML `Style`/`BasedOn`, setters, CSS class names, and visual-state frames |
| `MauiResourceService` | Nearest-first element and application resource dictionaries |
| `MauiCommandService` | Public `ICommand` slot discovery, `CanExecute`, invocation, and postcondition |
| `MauiObservationService` | Before/mutate/settle/after orchestration, logical diff, journal, snapshot, pixel hash |
| `IMauiPlatformLifecycle` | Application/window/activity start, resume, stop, destroy, and current roots |
| `IMauiPlatformDispatcher` | Serialized UI dispatch with pre-entry and post-entry timeout classification |
| `IMauiPlatformViewResolver` | Resolves a logical element's current `Handler.PlatformView` for one operation |
| `IMauiScreenshotBackend` | Captures a root or logical node and returns bounded PNG data |
| `IMauiInputBackend` | Implements the platform's honest input mechanism and supported input kinds |
| `IMauiActionBackend` | Discovers and invokes platform accessibility/automation actions |
| `IMauiPackagedFileBackend` | Opens manifest-approved packaged files on the current platform |
| `IMauiPlatformJournal` | Records transient window/activity and platform-view changes during observation |

These interfaces stay narrow. Rendering does not own node identity; input does not own transport;
transport does not know MAUI objects. A future iOS implementation can replace each platform service
without changing the shared endpoint or logical services.

## 6. Composition and request flow

`UseXamlMcp()` registers the shared services and the current target's platform composition. The
platform lifecycle starts one agent after the first inspectable root exists and stops it when the
application process exits. Repeated lifecycle callbacks are idempotent.

One request follows this path:

1. The transport authenticates the connection before exposing capabilities or accepting a tool
   request.
2. `MauiInspectorEndpoint` validates the method, capability, DTO, and observation options.
3. The platform dispatcher serializes the operation on the owning UI thread.
4. The logical registry resolves the protocol node ref.
5. A shared service handles logical behavior, or the platform-view resolver obtains the element's
   current handler and delegates one operation to a platform backend.
6. A mutating request runs inside the shared observation cycle unless the caller disables it.
7. The endpoint returns the protocol DTO and releases all strong platform references acquired for
   that operation.

Capabilities and routes come from one immutable descriptor table. A route cannot remain executable
when its capability is false, and the agent cannot advertise a service that composition omitted.

## 7. Logical identity and platform views

Protocol-v1 refs continue to identify MAUI `IVisualTreeElement` objects in one logical snapshot.
The registry never stores `IElementHandler.PlatformView`, WinUI objects, Android views, activities,
or future UIKit views.

`IMauiPlatformViewResolver` validates all of these conditions on each platform operation:

- the logical node still resolves in the current snapshot;
- the element has a connected handler;
- `handler.VirtualView` still identifies the logical element;
- `handler.PlatformView` has the expected platform type;
- the platform view is attached to the owning window/activity;
- the operation runs on the owning UI dispatcher.

Handler replacement between requests is valid. Handler replacement during a dispatched operation
fails with a typed node-dependent capability error before mutation when detectable. Once a
platform mutation begins, a timeout or handler teardown may produce `outcome-indeterminate`.

Native-only popups and platform controls without a MAUI logical owner remain outside `tree`. On
Windows, `XamlMcp.Driver` continues to own native dialogs and top-level Win32 window management.

## 8. Transport, discovery, and attachment

### 8.1 Shared stream transport

The existing framing and authenticated JSON-RPC connection will operate on a duplex `Stream`
instead of assuming `NamedPipeClientStream` in the client. Shared hosting will define transport
listener and connector seams. Named pipes and TCP forwarding supply streams; framing, limits,
authentication, serialization, call ordering, and fatal-stream behavior stay common.

Desktop discovery files remain compatible. The Windows MAUI backend continues to use
`DesktopAgentServer`, current-user named pipes, and the existing per-launch token.

### 8.2 Transport-neutral app catalog

The server will merge several `IAgentCatalogSource` implementations into one app catalog:

- the existing desktop discovery-file source;
- an Android ADB source configured by package ID and, optionally, device serial.

Each internal catalog item has an opaque `InstanceId`, transport kind, connection factory,
process metadata, framework metadata, and optional local-process identity. Desktop items retain
their PID. Android items include the device, package, and device PID internally but do not pretend
that the device PID is unique on the host.

`list-apps` adds `instanceId`, `platform`, and sanitized device/package fields while retaining the
desktop `pid` field. `attach` accepts either `instanceId` or the existing desktop PID. Existing
desktop callers remain source- and behavior-compatible. Android callers use `instanceId`.

The Windows Driver attaches only when the selected catalog item represents a local Windows
process. Attaching to Android leaves Driver tools unavailable with the existing typed
`driver-unavailable` result.

### 8.3 Android ADB connection

The Android agent listens on device loopback at an ephemeral TCP port. It writes a descriptor under
the application's private files directory. The descriptor contains the device port, device PID,
process start marker, framework metadata, and a fresh 256-bit authentication token.

The server receives one or more `--android-package <application-id>` options and an optional
`--android-device <serial>` filter. Its ADB catalog source performs this sequence:

1. enumerate authorized devices through ADB;
2. use `adb exec-out run-as <package>` to read the private descriptor;
3. reject release/non-debuggable packages, malformed descriptors, stale PIDs, and schema mismatch;
4. create an ephemeral `adb forward tcp:0 tcp:<device-port>` mapping;
5. connect through the allocated host port and authenticate with the descriptor token;
6. remove the forward on detach, descriptor replacement, device loss, or server shutdown.

The descriptor token never enters logs, MCP results, command-line arguments, or host discovery
files. The agent binds only device loopback. ADB supplies the authenticated developer/device trust
boundary, `run-as` restricts descriptor reads to debuggable packages, and the per-launch token
authenticates the forwarded stream. Each app restart replaces the port and token.

Suspend may leave the Android process alive but unable to dispatch UI work. The agent reports
`app-unresponsive` when it can prove a callback never entered, and `outcome-indeterminate` after
entry. Process death or a removed ADB device reports `agent-disconnected`; the caller must run
`list-apps` and attach again.

### 8.4 Future iOS transport

The shared transport accepts a future trusted-forwarding connector, but M19 does not select an iOS
forwarding utility or security policy. The iOS milestone must prove simulator and physical-device
discovery, encrypted or otherwise authenticated host forwarding, private credential storage,
suspend/reconnect behavior, and cleanup on a Mac. Android's `run-as` and ADB assumptions must not
appear in the shared transport API.

## 9. Capability contract

The following table defines the M19 result. `S` means shared behavior; `W` or `A` names a platform
implementation; `C` means enabled with documented degradation or node dependence; `U` means an
honest framework mismatch.

| Capability | Windows | Android | Design |
|---|---:|---:|---|
| `tree`, `search`, `ancestors` | S | S | MAUI logical scope only |
| `search.styleClass` | S | S | Matches MAUI `StyleClass` entries exactly |
| `search.pseudoClass` | U | U | Visual states are not pseudo-classes |
| `props`, `set-prop` | C | C | Public bindable-property inventory; `props.complete=false` |
| `styles` | C | C | XAML style/visual-state reconstruction; always degraded |
| `resources` | S | S | Bounded nearest-first dictionaries |
| `screenshot` | W | A | Bounded node/root PNG |
| `pseudo-class` | U | U | No alias to `VisualStateManager.GoToState` |
| `input` | C | C | Windows raw; Android routed |
| `input-raw` | W | U | Windows `SendInput`; Android does not claim OS injection |
| `action` | C | C | Platform action/provider support plus shared command action |
| `action.command` | S | S | Public `ICommand` slots |
| `assets`, `open-asset` | S | S | Build-generated `MauiAsset` manifest and packaged-file API |
| `observe` | S | S | Logical fingerprints, platform journal, optional pixel hash |

Capability values remain runtime-authoritative. A node without a handler may still support logical
properties, styles, resources, and commands while rejecting screenshot, input, or platform action
for that node.

## 10. Shared inspection services

### 10.1 Tree and search

The logical tree continues to walk `IVisualTreeElement.GetVisualChildren()`. It includes current
MAUI windows, pages, layouts, controls, and logical popup content reachable through public MAUI
relationships. It enforces existing depth, node-count, text, and paging limits.

Search keeps type, name, and text predicates and adds exact, case-sensitive matching against
MAUI `StyleClass` entries. Pseudo-class search remains disabled. A visual or native scope request
returns `unsupported-capability`; it never returns a logical walk under another name.

### 10.2 Properties

The property catalog continues to union public static `BindableProperty` fields across the type
hierarchy. It adds any safe public attached properties required by the sample and control tests but
does not reflect MAUI's private value store. The endpoint therefore advertises
`props.complete=false` on every platform.

Read, set, and clear use the same value codec and owner/name ambiguity rules on Windows and
Android. Bindings, templates, controls, collections, and other complex values remain readable
summaries but reject writes. Platform backends do not expose WinUI dependency properties or
Android Java properties through the logical `props` tool.

### 10.3 Styles and visual states

`MauiStyleService` returns the element's explicit XAML `Style`, its `BasedOn` chain, public setters,
and attached visual-state groups. Each visual state becomes a `StyleFrameDto` whose selector is
`<group>/<state>`, whose `IsActive` value reflects the current state, and whose priority is
`VisualState`. CSS class names appear in a separate degraded frame without claiming access to the
parsed CSS rule cascade.

Every `StylesResult` sets `Degraded=true` and explains that MAUI exposes declared styles and visual
states but not a complete resolved setter/cascade provenance. `pseudo-class` remains disabled;
changing application state through `VisualStateManager.GoToState` is behavior mutation, not a
pseudo-class toggle.

### 10.4 Resources and commands

Resource lookup remains nearest-first across the element, logical ancestors, and application
resources. It preserves truncation, serialization, and cycle limits.

Command discovery remains shared. Platform action patterns are appended to `PropsResult.Patterns`
only when the current logical node resolves to a platform view whose provider reports that action.
`PropsResult.CommandSlots` and the `command` pattern continue to use MAUI `ICommand` properties.
The action service rejects ambiguous populated command slots until the caller names one.

## 11. Screenshots and pixel hashes

Both backends accept a root request or a complete logical node ref, enforce the existing dimension,
pixel-count, and encoded-byte caps, and return a real PNG. Detached, zero-sized, collapsed, or
unrendered targets fail with a typed query/capability error instead of returning an empty image.

The Windows backend resolves the logical node to a WinUI `FrameworkElement`, renders it through
`RenderTargetBitmap`, reads BGRA8 pixels, optionally composites a background, and encodes PNG with
the target's rasterization scale. Native airspace or GPU surfaces that WinUI cannot render fail
honestly.

The Android backend resolves the logical node to an attached `Android.Views.View`, converts its
screen bounds into the owning `Activity.Window`, and captures that rectangle with `PixelCopy`.
Window requests capture the decor surface. It may use `View.Draw(Canvas)` only as a documented
fallback for an ordinary view; the fallback cannot claim pixels from independent surfaces.

Observation's `pixelHash` uses the same platform capture path and limits. A capture failure omits
that root's hash with diagnostic tracing; it does not fail an otherwise successful mutation unless
the caller invoked `screenshot` directly.

## 12. Input

### 12.1 Windows

Windows advertises `input=true` and `input-raw=true`. It accepts `mechanism="raw"`; a routed request
returns `unsupported-capability` because WinUI offers no honest public routed-event injection path.

For pointer requests, the backend resolves the logical node to a live WinUI element, maps its center
or supplied root coordinates to physical screen coordinates through its XamlRoot and HWND, brings
the owning MAUI window to the foreground, and calls Win32 `SendInput`. Click, move, wheel, and
button state use complete ordered input sequences. Keyboard requests focus the target when supplied,
map protocol key names, apply modifiers, and send down/up pairs. Text uses Unicode input records.

The backend verifies foreground ownership and target bounds before injection. Failure to activate
the app, unsupported keys/buttons, invalid coordinates, or a detached handler fails before input.
Once `SendInput` accepts a non-empty sequence, a later timeout is `outcome-indeterminate`.

### 12.2 Android

Android advertises `input=true` and `input-raw=false`. It accepts `mechanism="routed"` and rejects
`raw` because the in-process agent does not enter Android's OS input dispatcher.

Pointer input constructs a consistent `MotionEvent` sequence and dispatches it from the owning
window's decor view so Android performs normal child routing and hit testing. Click uses down/up,
move uses hover or move as appropriate, and wheel uses generic motion with horizontal/vertical
scroll axes. Unsupported button semantics return a typed error.

Key input focuses the requested platform view when present and dispatches a mapped `KeyEvent`
through the activity/decor focus path. Text commits through the focused view's input connection;
failure to obtain a valid connection returns a typed node-dependent error. Every event object is
recycled or disposed promptly.

Both backends report the mechanism they actually used. Neither silently substitutes an automation
action for input.

## 13. Platform actions

Platform actions supplement the shared `command` pattern. `props.patterns` must exactly match the
verbs the current node can execute.

The Windows backend obtains or creates the WinUI automation peer for the current platform view and
uses public provider patterns for invoke, toggle, value, range value, expand/collapse, selection,
and scrolling. A documented public control API may serve as a fallback when the peer lacks a
working provider. Results name `automation-provider` or `control-api` as the mechanism.

The Android backend calls `View.CreateAccessibilityNodeInfo()` to inspect supported actions and
invokes them through `View.PerformAccessibilityAction()`. It maps only verbs with a reliable,
observable node-local postcondition: set text, set progress, expand/collapse, and select/clear
selection. It does not call `AccessibilityNodeInfo.PerformAction()` from the app process because
Android reserves that method for accessibility services.

Android does not advertise the protocol `scroll` pattern. The protocol expresses an absolute
horizontal or vertical percentage in `[0,100]`, while the API-26 accessibility surface exposes
directional one-step scroll actions without an observable absolute offset. API 35's relative
scroll-amount argument is a percentage of the visible area and still does not satisfy the absolute
contract. An explicit Android `pattern="scroll"` request therefore returns typed
`unsupported-capability`; neither axis is silently ignored.

Android also does not advertise the protocol `invoke` pattern merely because a node exposes
`ACTION_CLICK`. A click may be accepted without producing a stable target-local state change, so it
cannot satisfy this design's postcondition requirement. An explicit Android `pattern="invoke"`
request returns typed `cannot-execute` explaining that no verifiable postcondition is available.

Every non-command action records a before state and verifies an observable postcondition. A method
returning success without the requested state change is a typed failure, not success. Provider
absence, read-only state, range violations, and unsupported selection modes remain node-dependent
capability errors.

## 14. Packaged assets

MAUI exposes raw packaged files by name but no complete runtime enumeration API. The NuGet package
will therefore ship an MSBuild target that writes a deterministic manifest from the consuming
project’s `@(MauiAsset)` items and their logical names. The target packages that manifest as a
private MAUI asset.

The manifest uses one reserved logical name and always excludes that name from its content
snapshot. The target snapshots application `@(MauiAsset)` items before adding the manifest item,
so target ordering cannot make the manifest list itself. Manifest entries are sorted and
normalized. The declared incremental dependency remains the conservative full `@(MauiAsset)` set
because later MAUI targets may supply item metadata; the byte-compare task replaces the file only
when its content changes. Consequently, even a conservative re-evaluation leaves timestamps stable
and cannot trigger a rebuild loop. Items without `LogicalName` use `Link`, then normalized
`ItemSpec`; tests cover the final fallback explicitly.

`getAssets` reads the manifest, validates count and identifier syntax, and emits sorted opaque
`maui-asset:///...` identifiers. `openAsset` accepts only an identifier issued by the latest
enumeration and opens it through `FileSystem.OpenAppPackageFileAsync`. It enforces the caller's
byte limit, the global response limit, exact-length reads, MIME inference, and cancellation.

The service excludes resized `MauiImage`, compiled XAML, fonts, splash screens, arbitrary app-data
files, and paths absent from the manifest. It never treats a user-supplied identifier as a file
system path.

## 15. Observation

All MAUI mutators support protocol-v1 observation defaults. Callers no longer need
`observe:false` for `set-prop` or `action`.

`MauiObservationService` performs this bounded sequence:

1. validate the snapshot mode and clamp `settleMs` to 0–5000;
2. capture a logical fingerprint and platform-journal baseline;
3. optionally capture root pixel hashes;
4. execute the mutation;
5. wait the settle interval and yield queued UI work;
6. capture the after fingerprint, journal slice, and optional hashes;
7. compute capped structural, property, top-level, and render diffs;
8. optionally mint a fresh target-subtree or window snapshot.

The logical fingerprint records stable paths, type, name, selected public property values, text,
visibility, enabled state, and bounds. It never uses snapshot node IDs in a digest. Common MAUI
window/child/property events and `IMauiPlatformJournal` retain transient changes that appear and
disappear inside the settle window.

The settle interval is a sampling window, not a global-quiescence promise. Repeating animations may
continue. Lists remain capped while total counts preserve magnitude. A requested observed snapshot
invalidates prior refs exactly as it does in the existing agents.

## 16. Errors, cancellation, and limits

M19 keeps the established numeric error codes and kebab-case meanings:

| Condition | Result |
|---|---|
| Disabled tool or unsupported mechanism/platform action | `unsupported-capability` |
| Malformed request, invalid coordinates/value/asset ID | `invalid-query` |
| Snapshot replaced or node collected | `stale-snapshot` / `stale-node` |
| Response, image, asset, tree, or journal exceeds a cap | `too-large` or truncated DTO where defined |
| UI callback provably never entered before its deadline | `app-unresponsive` |
| Deadline/cancellation after a mutation or input may have started | `outcome-indeterminate` |
| Pipe, forwarded socket, process, or device disappears | `agent-disconnected` at the MCP boundary |

Platform exceptions acquire stable meanings only at their owning service boundary. Unexpected
exceptions remain sanitized internal errors. Error text must not include tokens, pipe names,
forwarded ports, device-private paths, raw ADB output, or unsanitized platform exception messages.

Each stream serves one ordered request at a time. Caller cancellation before I/O leaves a client
usable; cancellation or timeout after I/O starts marks the stream dead, matching existing desktop
behavior. UI dispatch follows the same pre-entry/post-entry distinction.

## 17. Verification design

### 17.1 Shared tests

Neutral `net10.0` tests cover registries, logical traversal, style-class search, style and
visual-state reconstruction, properties, resources, commands, asset manifests, observation diffs,
capability/route parity, limits, and error translation. Platform services use small facades so pure
coordinate, key, action, and transport policies can be tested without a live UI.

### 17.2 Windows gates

Windows must pass:

- existing attach/lifetime/dispatcher/logical-service tests;
- live WinUI-handler screenshot tests for root, child, scale, alpha, cap, and invalid target;
- real `SendInput` click, key, type, move, and wheel tests with observed target evidence;
- one real control for every advertised automation action and one command action;
- style, style-class, visual-state, asset, and observation live tests;
- a real MCP workflow covering every enabled tool and every disabled-method error;
- a native-dialog and top-level-window Driver choreography;
- a fresh Windows MAUI template that consumes the packed NuGet package and launches outside the
  repository build tree.

### 17.3 Android gates

Host-side tests on Windows manage a MAUI Android test host through ADB. Android support requires:

- one clean API-26-or-later emulator run;
- debug-only activation and `run-as` descriptor protection;
- multiple-device/package catalog behavior and opaque instance attachment;
- forward creation, token rejection/acceptance, reconnect after app restart, and forward cleanup;
- activity create/resume/pause/destroy handling and main-looper dispatch races;
- logical tree, search, ancestors, props/set, styles, resources, and commands;
- PixelCopy root/node screenshot with real PNG validation;
- routed click/move/wheel/key/type with target or state evidence;
- every advertised Android accessibility action with postcondition evidence;
- manifest asset enumeration/open with exact bytes and traversal/missing/cap failures;
- structural, property, transient, snapshot, settle, and pixel-hash observation;
- a real MCP workflow and typed failures for raw input, pseudo-classes, and native scope;
- a fresh Android MAUI template that consumes the packed NuGet package, installs, launches, and
  attaches through ADB.

The physical-device lane remains an optional follow-up validation. Its recorded command/output and
device API level may add evidence after M19 closes, but an absent phone or skipped physical test
does not govern Android's shipped matrix status, M19 closeout, or the `m19` tag.

Android live tests use an `AndroidLiveFact`-style trait and skip unless
`XAMLMCP_ANDROID_LIVE=1`. Physical-device-only cells also require
`XAMLMCP_ANDROID_PHYSICAL=1`; the fixture rejects an emulator when that flag is set. Missing ADB,
an absent device, or an unconfigured package produces an explicit opt-in skip, never a default-suite
failure. CI runs the deterministic suite on every change and invokes the emulator lane as an M19
closeout job. The physical lane remains separately opt-in and optional.

### 17.4 iOS contract gates

Windows tests may prove that the shared core composes against a fake iOS adapter and that no Android
or Windows type leaks into the interface. They cannot promote iOS support. A later Mac milestone
must add `net10.0-ios`, compile with Xcode, and pass simulator plus physical-device workflows.

### 17.5 Repository regression gates

Any shared hosting, server catalog, `AgentClient`, or MCP attach change must keep these legs green:

- Avalonia 11.3.x and 12.x suites;
- WPF unit and live suites;
- Protocol, Server, Hosting, and Driver suites;
- WinUI tests present in the current branch;
- desktop PID-based `list-apps` and `attach` compatibility.

M19 must not modify or absorb unrelated WinUI implementation work.

## 18. Milestone exit gates

M19 closes only when all of these statements are true:

1. One packed `XamlMcp.Maui` package contains neutral, Windows, and Android assets and exposes one
   `UseXamlMcp()` API.
2. Windows and Android pass every platform gate in section 17 on MAUI 10.0.80, with Android's
   required runtime evidence captured on an API-26-or-later emulator.
3. Every enabled capability has unit, live-agent, and real-MCP evidence on each advertised
   platform, including the required Android emulator workflow.
4. Every disabled method, mode, and predicate returns the typed capability error.
5. Android authentication material stays inside app-private storage and authenticated streams;
   transport cleanup passes process, device, and server-shutdown tests.
6. Fresh Windows and Android MAUI template consumers install the package and complete the public
   attach/inspect/mutate/render/interact/observe/asset workflow.
7. The deterministic full repository regression matrix passes from a clean build with the
   documented Android workload installed; the separate opt-in emulator run passes with its
   evidence retained.
8. README, roadmap, transport/security notes, package metadata, and the framework feature matrix
   match the live evidence.
9. M15's design and tag remain the immutable Windows logical-slice evidence; the roadmap names M19
   as the multiplatform backbone milestone, while iOS and Mac Catalyst remain future Mac-hosted
   milestones.
10. A new `m19` tag is created only after the preceding gates pass. The `m15` tag never moves, and
    the M19 closeout commit contains no unrelated worktree changes.

## 19. Avalonia boundary

Avalonia does not implement MAUI platform interfaces. Its framework object model, lifecycle, and
rendering stack differ from MAUI's handler model.

M19 may refactor shared stream, catalog, and attach internals because those abstractions are truly
framework-neutral. Every such refactor retains the desktop named-pipe source and regression tests.
M19 also narrows documentation claims to verified operating systems: Avalonia's framework is
cross-platform, but this repository must distinguish framework availability from XamlMcp live
evidence.

A separate milestone should run Avalonia's real MCP workflow on Linux and macOS, then evaluate its
Android and iOS application lifecycles. That work does not block the MAUI backbone.

## 20. Rollout order

The implementation plan should use vertical slices in this order:

1. stream-based client/host seams and transport-neutral catalog, preserving all desktop tests;
2. one-package multi-target composition and shared MAUI service cleanup;
3. shared styles, style-class search, asset manifest, and observation;
4. complete Windows screenshot, action, raw-input, observation, and Driver workflow;
5. Android lifecycle, private descriptor, ADB catalog, and authenticated attach;
6. Android screenshot, routed input, actions, assets, and observation;
7. fresh-package gates, full regressions, documentation, and tag correction.

Each slice starts with a failing test, ends with its focused and regression tests green, and commits
only files owned by that slice.

## 21. Pinned ground truth

All MAUI facts in this design were checked against `_reference/maui` at tag `10.0.80`, commit
`f9b311be07`:

- platform lifecycle hooks:
  `_reference/maui/src/Core/src/Hosting/LifecycleEvents/AppHostBuilderExtensions.Android.cs:12-61`
  and
  `_reference/maui/src/Core/src/Hosting/LifecycleEvents/AppHostBuilderExtensions.Windows.cs:10-54`;
- handler identity and public `PlatformView`: `_reference/maui/src/Core/src/Handlers/IElementHandler.cs:7-42`
  and `_reference/maui/src/Core/src/PublicAPI/net-android/PublicAPI.Shipped.txt:965`;
- logical visual-tree contract: `_reference/maui/src/Core/src/Core/IVisualTreeElement.cs:7-16`
  and `_reference/maui/src/Controls/src/Core/Application/Application.cs:448`;
- style classes and visual states: `_reference/maui/src/Controls/src/Core/StyleableElement/StyleableElement.cs:36-55`
  and `_reference/maui/src/Controls/src/Core/VisualStateManager.cs:72,485`;
- MAUI's API-21 Android template floor: `_reference/maui/src/Templates/src/templates/maui-mobile/MauiApp.1.csproj:48`;
- raw-asset logical names: `_reference/maui/src/Templates/src/templates/maui-mobile/MauiApp.1.csproj:80`;
- packaged-file API and Android/Windows implementations:
  `_reference/maui/src/Essentials/src/FileSystem/FileSystem.shared.cs:64-65`,
  `_reference/maui/src/Essentials/src/FileSystem/FileSystem.android.cs:17`, and
  `_reference/maui/src/Essentials/src/FileSystem/FileSystem.windows.cs:60`;
- MAUI screenshot dispatch through `PlatformView`:
  `_reference/maui/src/Core/src/ScreenshotDispatch.cs:9-54` and
  `_reference/maui/src/Core/src/VisualDiagnostics/VisualDiagnostics.cs:120-171`;
- visual-tree change journal source:
  `_reference/maui/src/Core/src/VisualDiagnostics/VisualDiagnostics.cs:60-119`.

External Android platform facts remain pinned to the official
[`PixelCopy`](https://developer.android.com/reference/android/view/PixelCopy),
[`View`](https://developer.android.com/reference/android/view/View),
[`ACTION_SCROLL_FORWARD`](https://developer.android.com/reference/android/view/accessibility/AccessibilityNodeInfo.AccessibilityAction#ACTION_SCROLL_FORWARD),
[`ACTION_SET_PROGRESS`](https://developer.android.com/reference/android/view/accessibility/AccessibilityNodeInfo.AccessibilityAction#ACTION_SET_PROGRESS),
[`AccessibilityNodeInfo.recycle()`](https://developer.android.com/reference/android/view/accessibility/AccessibilityNodeInfo#recycle()), and
[`adb`](https://developer.android.com/tools/adb) references.
