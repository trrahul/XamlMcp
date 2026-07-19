# M14 WinUI spike findings

- **Date:** 2026-07-19
- **Status:** in progress; lifecycle, root, popup, visual-tree, and dispatcher slices verified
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
logical traversal is unsupported. Task 8 must express that fact through an additive
`tree.logical` capability or a later exact-match protocol version; either choice preserves the
existing word `logical` rather than weakening it.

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
