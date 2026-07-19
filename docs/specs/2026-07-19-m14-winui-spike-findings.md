# M14 WinUI spike findings

- **Date:** 2026-07-19
- **Status:** completed research evidence; production WinUI support remains unshipped
- **Harness:** `research/M14.WinUI.Spikes`, Windows App SDK 2.3.1, unpackaged self-contained x64
- **Machine:** Windows build 26200, .NET SDK 10.0.301

## 1. Reading the evidence

Each case exits zero only when its assertions and capability verdict pass. The JSON record captures
the case id, pass/fail state, Windows App SDK package version, projected WinUI assembly version, OS
build, deployment mode, duration, and sanitized error. Generated records live under ignored
`artifacts/m14`; this document preserves the reproducible command and conclusion.

Source citations use the pins in the [support baseline](2026-07-19-m14-winui-support-baseline.md).
Documentation links below were accessed on 2026-07-19.

## 2. Result index

| Case | Command | Result | Contract conclusion |
|---|---|---|---|
| `harness-smoke` | `pwsh -File research/M14.WinUI.Spikes/run-spikes.ps1 -Cases harness-smoke -Deployment unpackaged -OutputDirectory artifacts/m14/harness` | Pass; deterministic repeated JSON records | The unpackaged self-contained WinUI app launches from the CLI, owns a UI-thread `DispatcherQueue`, activates one window, and supplies a non-null `XamlRoot` |
| `lifecycle-windows` | same runner with `-Cases lifecycle-windows` | Pass; two live windows have two `XamlRoot` identities; closing the second removes it | Window discovery requires an explicit agent-owned registry; attach cannot depend on an application-global window collection |
| `tree-popup` | same runner with `-Cases tree-popup` | Pass; two nested popups discovered, then one and zero after close | Visual roots and popup roots are enumerable per `XamlRoot`; popup content is not reached by walking only the ordinary visual root |
| `dispatcher` | same runner with `-Cases dispatcher` | Pass; 300 ms blocker held later work past a 100 ms probe; started 300 ms work also exceeded its 100 ms probe | Pre-start cancellation must be implemented by a callback guard; work that has started and times out is outcome-indeterminate |
| `dependency-properties` | same runner with `-Cases dependency-properties` | Pass; known properties enumerated; local set/read/clear round-tripped; styled and default values were both only `non-local` | Known-property reads and writes are full; enumeration and source priority are degraded on stable public APIs |
| `styles-resources-states` | same runner with `-Cases styles-resources-states` | Pass; nearest/app/merged resources, Light/Dark theme values, style setters, and visual-state transitions verified | Resources have a public path; styles are reconstructive/degraded; visual states warrant a separate feature and never map to pseudo-classes |

## 3. Application and window lifecycle

### Finding W1: there is no application-global window collection

The projected `Microsoft.UI.Xaml.Application` type has no `Windows` property. Microsoft's desktop
template stores the one window it creates in an application field and activates it directly
(`WindowsAppSDK@c0462929`,
`dev/Templates/Source/ProjectTemplates/Desktop/CSharp/SingleProjectPackagedApp/App.xaml.cs:22-42`).
Microsoft's migration guidance likewise replaces UWP `Window.Current` with an app-owned property:
[WinUI migration guide](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/migrate-to-windows-app-sdk/guides/winui3).

The case first proved the failure mode: activating a second `Window` did not make it visible to a
registry containing only the primary window. After explicit registration, both live windows were
present exactly once, their content had distinct `XamlRoot` objects, and the `Closed` event removed
the secondary entry.

**Verdict:** the future attach surface must register every supported `Window`. A convenient
`Attach(Application, Window)` overload may register the first window, but the design must expose a
safe `RegisterWindow(Window)` path for later windows. Unregistered windows are outside the agent's
advertised root set; the agent must state this limitation rather than claim process-global
discovery.

### Finding W2: one attached UI thread remains a viable boundary

Both test windows used the attached window's `DispatcherQueue` and ran on one thread. A `Window`
exposes its queue even to callers on other threads, while most other members require the creation
thread: [Window.DispatcherQueue](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.window.dispatcherqueue).

**Verdict:** M14 keeps the M13 single-dispatcher boundary. Windows registered from a different
dispatcher are rejected with a typed capability/invalid-attachment error; a production agent does
not coordinate multiple UI threads.

## 4. Visual, content, and popup trees

### Finding T1: visual traversal is public and complete within one XamlRoot

`VisualTreeHelper.GetChildrenCount`, `GetChild`, and `GetParent` expose ordinary visual traversal.
The source funnels the public methods through the framework's relative-child and relative-parent
implementation (`microsoft-ui-xaml@3cae15f`,
`dxaml/xcp/dxaml/lib/VisualTreeHelper.cpp:103-132,352-407`). The executable case traversed the
activated root and preserved each registered window's separate `XamlRoot` identity. See also
[GetChild](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.media.visualtreehelper.getchild).

**Verdict:** version-1 `TreeRequest.Scope=visual`, search, ancestors, bounded snapshots, and
snapshot-scoped ids have a full WinUI path per registered window.

### Finding T2: popup roots require a separate per-XamlRoot query

`VisualTreeHelper.GetOpenPopupsForXamlRoot` returns open `Popup` instances for one `XamlRoot`; its
source resolves the root's visual tree and enumerates its popup list
(`microsoft-ui-xaml@3cae15f`,
`dxaml/xcp/dxaml/lib/VisualTreeHelper.cpp:191-203,659-690`). The case opened a popup containing a
nested popup. The query returned both distinct popup/content roots, then one after the nested popup
closed, then zero after both closed. See
[GetOpenPopupsForXamlRoot](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.media.visualtreehelper.getopenpopupsforxamlroot).

**Verdict:** tree roots are the deduplicated union of registered window content and each live
`XamlRoot`'s open popup children. Open/close transitions must also feed the top-level journal so a
popup that opens and closes inside one observation window is not lost.

### Finding T3: WinUI has no complete generic logical-child traversal

`FrameworkElement.Parent` describes an object/content relationship and usually agrees with the
visual parent, but can differ. WinUI exposes no matching generic API that enumerates every logical
child across arbitrary content models. Type-specific `Content`, `Children`, and `Items` properties
cannot establish a complete framework-wide logical tree. See
[FrameworkElement.Parent](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.frameworkelement.parent).

**Verdict:** a visual walk must not be returned under `TreeRequest.Scope=logical`. Native generic
logical traversal is unsupported. Protocol v1 expresses that fact with the additive capability
detail `tree.logical=false`; a request for that scope receives `unsupported-capability`. This
preserves the existing word `logical` rather than weakening it.

## 5. Dispatcher and cancellation

### Finding D1: TryEnqueue provides acceptance, not an operation handle

Both `TryEnqueue` overloads return `Boolean`: true means the callback entered the queue. Callbacks
run serially and by priority; the API supplies no per-callback abort handle. Once queue shutdown has
started, new callbacks are rejected. See
[DispatcherQueue.TryEnqueue](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.dispatching.dispatcherqueue.tryenqueue).

The case used a high-priority 300 ms blocker and a later low-priority callback. The later callback
had not started at the 100 ms deadline but ran after the blocker. This proves that a true return from
`TryEnqueue` does not mean the UI operation began.

**Verdict:** the agent wrapper checks cancellation before enqueue and again at callback entry. If a
deadline expires before entry, the callback observes the cancelled token and performs no service
work, so the host may return `app-unresponsive`. It cannot remove the accepted callback from the
framework queue.

### Finding D2: a timeout after callback entry remains outcome-indeterminate

The case enqueued a callback that marked entry, occupied the UI thread for 300 ms, and completed
after a 100 ms background deadline probe. `DispatcherQueue` offers no safe interruption of that
running callback.

**Verdict:** after the callback begins, a timeout or caller cancellation returns
`outcome-indeterminate`. The callback may complete later. This matches the M13 desktop hosting
model and does not require a protocol change.

### Finding D3: the agent must not own dispatcher shutdown

WinUI desktop owns the message pump and dispatcher controller. XAML remains active until dispatcher
shutdown; the framework controls last-window-close behavior
(`microsoft-ui-xaml@3cae15f`,
`docs/design-notes/xaml-islands/xaml-islands-and-dispatcherqueue.md:128-188`).

**Verdict:** disposing XamlMcp stops only the desktop agent server, subscriptions, and registries.
It never calls dispatcher shutdown. Application/window lifecycle owns process exit.

## 6. Dependency properties and value sources

### Finding P1: known dependency properties support public read, set, and clear

The public contract exposes `GetValue`, `SetValue`, `ClearValue`, and `ReadLocalValue`, while
`DependencyProperty.UnsetValue` marks an empty local slot
(`microsoft-ui-xaml@3cae15f`,
`dxaml/xcp/dxaml/idl/winrt/core/microsoft.ui.xaml.coretypes.idl:1654-1671`). Microsoft documents the
same local-value test and clear pattern:
[DependencyProperty.UnsetValue](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.dependencyproperty.unsetvalue).

The case discovered `WidthProperty` and `ContentProperty` through public static projected members,
observed a styled width of 222 with no local slot, set a local width of 123, then cleared it and
restored the styled value of 222. It also proved an inherited `DataContext`, a one-way binding, a
timed animation, and rejection when `SetValue` targeted read-only `ActualWidthProperty`. CLR setter
presence plus an attempted-write guard supplies the read-only classification for catalogued
properties.

**Verdict:** `getProps` and `setProp` have a full path for dependency properties present in the
agent's catalog. `ValueKind.Unset` retains its version-1 meaning: clear the local slot.

### Finding P2: stable public APIs do not enumerate the complete runtime property set

Walking public static `DependencyProperty` members across an element's type hierarchy found its
built-in and custom type-owned properties. An attached property owned by an unrelated type was set
locally on the same element but did not appear in that type-local catalog. `DependencyObject` has no
public `GetLocalValueEnumerator` equivalent.

The agent can expand the catalog by scanning public static dependency-property owners in loaded
assemblies and by including known framework attached-property owners. That remains a catalog, not a
proof that every dynamically registered or unreferenced attached property is present.

**Verdict:** property enumeration is degraded. The production design must say that results contain
catalogued dependency properties, preserve owner/name identity, and never claim exhaustive runtime
registration coverage. An additive `props.complete=false` capability detail is preferable to
silently presenting the list as complete.

### Finding P3: public source fidelity is local versus non-local

`ReadLocalValue` distinguished a value set by `SetValue` from an unset local slot. It could not
distinguish a style-provided effective width from a default-provided effective opacity: both were
`non-local`. Inherited `DataContext` and animated opacity also appeared non-local. A binding occupied
the local slot, but `ReadLocalValue` alone did not identify that slot as a binding source. The
framework internally tracks `BaseValueSource` and exposes it to its diagnostics
components, but that path is not part of the stable WinUI projection
(`microsoft-ui-xaml@3cae15f`,
`dxaml/xcp/components/xamlDiagnostics/inc/RuntimeProperty.h:29-49` and
`dxaml/xcp/dxaml/lib/InternalDebugInterop.cpp:1108-1179`).

**Verdict:** WinUI reports normalized priority `local` or `non-local`; it does not fabricate
`style`, `theme`, `visual-state`, `binding`, `animation`, or `default`. Because `PropertyInfoDto`
already carries a string priority, this is a degraded result rather than a wire-shape break.

## 7. Styles, resources, themes, and visual states

### Finding S1: public style inspection is useful but reconstructive

The effective `TextBlock.Style` exposed its `Style.Setters` collection and retained each setter's
dependency-property identity. Public APIs do not expose a complete applied cascade or the internal
value-source chain, and visual-state setters are stored outside `Style.Setters`. See
[Style](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.style).

**Verdict:** `styles` can be enabled only with `StylesResult.Degraded=true`. It walks explicit
`Style`, `BasedOn`, setters, templates, and visual-state metadata where public, while the degradation
reason states that the result is not a complete active cascade.

### Finding R1: resource scopes, merged dictionaries, and theme dictionaries are public

`FrameworkElement.Resources` and `Application.Resources` are enumerable dictionaries. The case
resolved the nearest element value ahead of an application value, fell back to an application-only
value, and resolved a merged dictionary. The public IDL exposes both `MergedDictionaries` and
`ThemeDictionaries` (`microsoft-ui-xaml@3cae15f`,
`dxaml/xcp/dxaml/idl/winrt/core/microsoft.ui.xaml.coretypes.idl:2043-2051`). Microsoft documents
primary-before-merged lookup and the `Light`, `Dark`, and fallback theme dictionaries:
[MergedDictionaries](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.resourcedictionary.mergeddictionaries),
[ThemeDictionaries](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.resourcedictionary.themedictionaries).

Switching a fixture control between Light and Dark updated a `{ThemeResource}` string to the
matching dictionary value.

**Verdict:** `resources` has a viable full bounded-enumeration path. The spike proves public
element/application lookup, merged dictionaries, and theme switching. M17 must prove the complete
ancestor walk, precedence ordering, theme-row enumeration, and caps in the production service; rows
must name element/ancestor/application, merged-dictionary position, and theme key explicitly.

### Finding V1: visual states are public, active, and not pseudo-classes

`VisualStateManager.GetVisualStateGroups` exposes groups and states; `GoToState` transitioned a
`UserControl` from `Normal` to `Active`, updated `CurrentState`, applied an opacity setter, and
restored the style value on return. The public IDL includes group enumeration
(`microsoft-ui-xaml@3cae15f`,
`dxaml/xcp/dxaml/idl/winrt/core/microsoft.ui.xaml.coretypes2.idl:907-914`). See
[VisualStateManager](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.visualstatemanager).

`FrameworkElement` exposes no Avalonia-style `Classes` collection. State groups, transitions, and
setters carry semantics that version-1 pseudo-class request/result DTOs cannot represent.

**Verdict:** `pseudo-class`, `search.pseudoClass`, and `search.styleClass` remain false. Evidence is
strong enough to justify a separate cross-framework `visual-state` feature design after M14; M14
does not add or implement that wire surface.

## 8. Rendering and screenshots

### Finding G1: RenderTargetBitmap covers live XAML roots, elements, and popup children

The public `RenderTargetBitmap` projection accepts a `UIElement`, returns physical `PixelWidth` and
`PixelHeight`, and exposes premultiplied BGRA8 pixels. The case captured the window content root, a
96-by-48 element, and an open popup child. The element dimensions matched
`ActualWidth * XamlRoot.RasterizationScale` within one physical pixel. A 50%-alpha red fixture
produced the expected premultiplied red/alpha bytes, while a transparent fixture retained zero
alpha. `BitmapEncoder` emitted a valid PNG from the captured buffer
(`microsoft-ui-xaml@3cae15f`,
`dxaml/xcp/tools/XCPTypesAutoGen/XamlOM/Model/Microsoft.UI.Xaml.Media.Imaging.cs:112-159`). See
[RenderTargetBitmap](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.media.imaging.rendertargetbitmap)
and [XamlRoot.RasterizationScale](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.xamlroot.rasterizationscale).

Collapsed content returned no supported non-empty image, and detached content rejected
`RenderAsync`. The encoded fixture exceeded a deliberately small byte cap, establishing the
production rejection condition; M17 must prove that its encoder applies the cap after encoding.
Native HWND airspace is outside the XAML render target and was not promoted to supported coverage.

**Verdict:** `screenshot` is supported for live XAML content, including separately discovered popup
children. The result is degraded for collapsed/detached elements and native-airspace descendants;
those paths return explicit errors rather than blank images. DPI is reported from the target's
`XamlRoot`, and encoded bytes remain subject to the protocol cap.

## 9. Input mechanisms

### Finding I1: stable public WinUI APIs do not synthesize routed pointer or key input

`PointerRoutedEventArgs` and `KeyRoutedEventArgs` expose no public constructors, and `UIElement`
exposes no public generic `RaiseEvent` method. Public hit testing can identify the target, but it
does not create the `Pointer` object required by `CapturePointer`. An automation `Invoke` action
raised `Button.Click` without raising `PointerPressed` or `PointerMoved`, without pointer focus, and
without pointer capture. A direct text-property edit changed `TextBox.Text` without raising
`KeyDown`. These are useful semantic operations, not routed-input evidence.

The spike also rejected Win32 `SendInput` as an agent mechanism. It has no target parameter, depends
on the foreground window, and can send input to an unrelated process if foreground ownership
changes. That violates the existing v1 security boundary documented in
`2026-07-17-xamlmcp-driver-design.md`; OS-global injection is not an in-process WinUI pipeline.

**Verdict:** `input=false` and `input-raw=false` for the initial WinUI agent. Click-like and
value-like operations belong to `action` with `automation-provider` or `control-api` mechanism
labels. Move, wheel, key, and type are unsupported as input operations until a stable targeted
in-process pipeline is proven. Event receipt from a semantic action never changes that verdict.

## 10. Automation actions and commands

### Finding A1: most semantic action patterns are callable in process

`FrameworkElementAutomationPeer.CreatePeerForElement` and `AutomationPeer.GetPattern` exposed
providers for the loaded fixtures. The case invoked a button, toggled a toggle button, set a slider
through `IRangeValueProvider`, expanded and collapsed a combo box, selected a list item through the
selector item peer, and discovered/operated a horizontal scroll provider. Provider calls are made
on the UI thread. See
[AutomationPeer.GetPattern](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.automation.peers.automationpeer.getpattern).

Two fidelity caveats were executable. `CalendarDatePickerAutomationPeer` exposed
`IValueProvider`, but `SetValue` threw `NotImplementedException` even when passed its own localized
value. `IScrollProvider.Scroll` and `SetScrollPercent` did not change the owner within one dispatcher
turn; the public `ScrollViewer.ChangeView` path changed the offset after the asynchronous view
update and the provider then reported the new percentage.

**Verdict:** `action=true`, with per-verb dispatch and postcondition checks. Invoke, toggle, range,
expand/collapse, and selection use automation providers. Value is enabled only when the concrete
provider passes a mutation postcondition; text-property mutation remains `setProp`, not `type`.
Scroll uses the public control API fallback and reports `control-api`. Provider absence,
`NotImplementedException`, or a failed postcondition returns unsupported for that target rather
than claiming success.

### Finding A2: command slots are public but may be ambiguous

`ButtonBase.Command` and `CommandParameter` expose one unambiguous `ICommand` slot. The case proved
parameter-preserving execution when `CanExecute` was true and no execution when it was false.
`ContentDialog` simultaneously exposed populated `PrimaryButtonCommand` and
`SecondaryButtonCommand` properties, proving that type-wide reflection can return multiple valid
slots.

**Verdict:** `action.command=true`. A request with an explicit command-property name evaluates and
executes that slot. An omitted name is accepted only when exactly one populated command slot exists;
zero slots returns unsupported and multiple slots returns an ambiguity error listing stable
property names. `CanExecute=false` is a normal non-executed result, not an exception.

## 11. Unpackaged assets and deployment

### Finding U1: opaque asset IDs do not require package identity

The self-contained publish ran with `WindowsPackageType=None` and
`WindowsAppSDKSelfContained=true`. `GetCurrentPackageFullName` returned
`APPMODEL_ERROR_NO_PACKAGE`, as expected for the development target. The agent can still enumerate
its controlled published `Assets` directory and issue opaque identifiers of the form
`xamlmcp-asset:///Assets/<escaped-name>`; the protocol already requires clients to pass identifiers
back unchanged rather than interpret their scheme.

The case enumerated XAML, text, SVG image, and binary fixtures. Every emitted identifier reopened to
the exact published bytes and the expected MIME type. A one-byte cap rejected the fixtures, and
missing names, `..`, percent-encoded traversal, path separators, and non-agent URI schemes were all
rejected before filesystem access.

**Verdict:** `assets=true` and `open-asset=true` for the unpackaged agent. Enumeration is bounded to
agent-approved content roots; it is not arbitrary application-directory browsing. IDs stay opaque
and deployment-neutral without requiring package identity.

### Finding U2: dotnet publish needs the generated app XAML resources copied explicitly

The first self-contained publish contained the framework PRI files but omitted `App.xbf`,
`MainWindow.xbf`, and `M14.WinUI.Spikes.pri`. Starting that directory failed natively in
`Microsoft.UI.Xaml.dll`. The normal build output contained all three files. A post-publish target
that copies generated application XBF/PRI resources from `TargetDir` to `PublishDir` produced a
repeatable green standalone launch.

**Verdict:** the unpackaged production project must pin this publish check: a fresh publish must
contain the app XBF/PRI payload and launch outside the build directory. Shipping is self-contained
for Windows App SDK; it still carries the normal .NET self-contained size and servicing tradeoffs.
Packaged/MSIX distribution is deferred because initial development and agent attachment are
unpackaged.

## 12. Observation

### Finding O1: v1 observation is a bounded sample, not a quiescence guarantee

The executable case captured structural/effective-property fingerprints around mutations and
detected add, remove, and opacity changes. A separately requested `RenderTargetBitmap` hash detected
a brush-only visual change that the structural fingerprint intentionally omitted. It also proves
the `0..5000` ms clamp, 250 ms default, dispatcher yield, and cancellation primitives independently;
M17 must integrate those pieces through the production observation operation.

A forever-repeating animation changed effective opacity throughout the settle interval. There is no
stable public framework signal that means every animation, composition update, application task,
and external mutation has become globally quiet. Waiting for that condition would be unbounded.
This does not break v1: the shipping implementations already use a fixed delay plus one dispatcher
flush, and `ChangeDigestDto.SettleMs` reports the actual bounded interval.

**Verdict:** `observe=true`. WinUI preserves the existing correlated-not-causal meaning: fingerprint
before, mutate, wait the bounded settle interval, flush accepted UI work, fingerprint after. It does
not claim global quiescence. `settleMs=0`, the 250 ms default, the 5000 ms ceiling, and caller
cancellation retain their v1 meanings.

### Finding O2: transient top levels require an explicit ordered journal

An open popup followed by close had the same final popup set as the baseline. Subscribing to
`Popup.Opened` and `Popup.Closed` retained both ordered events. A secondary window similarly
produced shown/activated/closed entries while the explicit window registry removed its root after
close. Fingerprints alone cannot recover either transient sequence.

**Verdict:** the agent keeps a bounded monotonic journal for popup opened/closed and registered
window shown/activated/closed events. An observation records the journal version before mutation and
diffs entries afterward; totals come from the version delta even if retained entries are capped.
Window and popup hooks are attached by the explicit registries established in Task 3. Dispatcher or
application shutdown is never initiated by observation cleanup.

## 13. Desktop hosting

### Finding H1: XamlMcp.Agent.Hosting is reusable unchanged

The research project referenced `XamlMcp.Agent.Hosting` and implemented an `IAgentEndpoint` whose
capabilities identified `frameworkId=winui`. It started `DesktopAgentServer`, connected over the
current-user named pipe, authenticated with the per-launch token, called `getCapabilities`, then
disposed and removed discovery state. The Hosting assembly references `XamlMcp.Protocol` but no
WinUI, Avalonia, or WPF presentation assembly.

**Verdict:** reuse Hosting unchanged. The future unpackaged WinUI adapter owns its UI-thread endpoint,
explicit window registry, service composition, and `DispatcherQueue` wrapper. Application startup
calls `DesktopAgentServer.Start(endpoint)` after WinUI initialization; window activation refreshes
the discovery title; application shutdown disposes the server. No WinUI service or dispatcher type
belongs in Hosting, and M14 does not need to wait for a WPF-specific implementation detail.

## 14. Contract conclusion

The complete contract comparison is recorded in the
[M14 WinUI contract ledger](2026-07-19-m14-winui-contract-ledger.md). Protocol v1 remains sufficient:
WinUI differences fit existing false capability flags, typed `unsupported-capability` failures,
degradation fields, and additive detail keys in the capability dictionary. The future agent targets
self-contained unpackaged output only. No packaged/MSIX cell is required to implement or validate
the in-process agent.
