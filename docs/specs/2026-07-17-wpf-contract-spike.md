# WPF contract spike — findings

> **Superseded coverage notice (2026-07-19):** this M5.5-era mapping remains historical input. It
> predates assets, interaction-effect observation, MCP descriptions, and Driver verification. The
> complete source-derived result is the [M10 contract ledger](2026-07-19-m10-contract-ledger.md),
> with the [protocol recommendation](2026-07-19-m10-protocol-recommendation.md). Production WPF
> implementation belongs to M13.

Paper-only mapping of every XamlMcp wire-contract member onto WPF facilities, per the
[rename/neutrality spec](2026-07-17-xamlmcp-rename-design.md) (Codex #2). Verified against a
shallow clone at `_reference/wpf` (github.com/dotnet/wpf, main, HEAD `83e6cbd`, 2026-07-16);
all paths below are under `src/Microsoft.DotNet.Wpf/src/`. **Exit criterion: no
common-classified member lacks a concrete WPF implementation path — holds; see table.**

Classification: **common** (both frameworks implement it), **capability-gated** (implementable
with reduced fidelity; a capability flag reports the difference), **framework extension**
(concept absent; flag false / field omitted; `unsupported-capability` on use).

| Contract member | Classification | WPF path (citation) |
|---|---|---|
| `authenticate`, pipe host, framing, discovery lifecycle | common | pure BCL (`NamedPipeServerStream`, `PipeOptions.CurrentUserOnly` — dotnet/runtime, no WPF interference) |
| `getCapabilities` | common | static + `FrameworkId: "wpf"`, `FrameworkVersion` from the PresentationFramework assembly |
| `getTree` roots | common | `Application.Current.Windows` (`PresentationFramework/System/Windows/Application.cs:764`); popups surface via `PresentationSource.CurrentSources` (`PresentationCore/System/Windows/PresentationSource.cs:369`) — each open `Popup` creates its own `HwndSource` (`Popup.cs:3327,3352`), so popup roots are enumerable exactly like the Avalonia popup registry's output |
| `getTree` walk / `ChildCount` | common | `VisualTreeHelper.GetChildrenCount/GetChild` (`VisualTreeHelper.cs:47,70`); logical scope via `LogicalTreeHelper` |
| `getAncestors` | common | `VisualTreeHelper.GetParent` walk (`VisualTreeHelper.cs:119`) |
| `TreeNodeDto.Name` | common | `FrameworkElement.Name` (`FrameworkElement.cs:3209`) |
| `KeyProps["classes"]` tree key | framework extension | no element-level class/pseudo-class list exists (searched `UIElement.cs`/`FrameworkElement.cs`: no `Classes` member); key omitted entirely |
| `search` Type/Name/Text predicates | common | type name; `FrameworkElement.Name`; text via `TextBlock.Text`/`ContentControl.Content` |
| `search` StyleClass/PseudoClass predicates | framework extension | none — flags `search.styleClass`/`search.pseudoClass` false; `unsupported-capability` (1012) on use |
| `getProps` enumeration | common | `DependencyPropertyDescriptor.FromProperty` (`WindowsBase/System/ComponentModel/DependencyPropertyDescriptor.cs:17,58`) over `TypeDescriptor.GetProperties` (BCL), plus `DependencyObject.GetLocalValueEnumerator()` (`DependencyObject.cs:2186`) for local values |
| `getProps` source/priority | common | **public** `DependencyPropertyHelper.GetValueSource` → `ValueSource.BaseValueSource` (`DependencyPropertyHelper.cs:19-45,51-71,162-178`) — category-level source (Default/Inherited/Style/StyleTrigger/Local…), same granularity our `Priority` string carries |
| `setProp` / clear | common | `DependencyObject.SetValue` (`DependencyObject.cs:407`) / `ClearValue` (`:918`); read-only guard via `DependencyProperty.ReadOnly` (`DependencyProperty.cs:904`); conversion via BCL `TypeConverter`s, same codec |
| `getStyles` | capability-gated | `FrameworkElement.Style` (`FrameworkElement.cs:145`) + `Style.Setters`/`Triggers` (`Style.cs:246,219`). **No applied-cascade diagnostic exists** (repo-wide search for `GetValueStoreDiagnostic`-analogues: zero) — WPF permanently serves the degraded shape our Avalonia shim-off path already defines (`Degraded: true`, reachable styles + per-property `GetValueSource` category) |
| `getResources` | common | `FrameworkElement.Resources` (`FrameworkElement.cs:664`), `Application.Resources` (`Application.cs:851`), `TryFindResource` (`FrameworkElement.cs:842`), `MergedDictionaries` (`ResourceDictionary.cs:108`); no theme-variant dictionaries — that enumeration leg is simply empty |
| `screenshot` | common | `RenderTargetBitmap(int, int, double, double, PixelFormat)` + `Render(Visual)` (`PresentationCore/System/Windows/Media/Imaging/RenderTargetBitmap.cs:24-30,181`) + `PngBitmapEncoder`; same §8.4-style caveats (software render path) |
| `pseudoClass` tool | framework extension | flag false; VSM `GoToState` is a *different* capability, deferred to the M10 spec |
| input/actions (M6 surface) | capability-gated | **`InputManager.Current.ProcessInput` is public** (`InputManager.cs:16,31,506`) — raw injection has a first-class path, better than the seed hypothesis; UIAutomation via `UIElementAutomationPeer.CreatePeerForElement` (`UIElementAutomationPeer.cs:12,41`) + `IInvokeProvider` (`IInvokeProvider.cs:26,35`; public in normal build configs). Gated because mechanism/event-args shapes differ per framework, not because a path is missing |
| discovery file | common | identical schema; `FrameworkId: "wpf"`, `FrameworkVersion` from the WPF assembly |

## Risk register (accepted, from the spec)

- **No headless platform**: repo-wide search for `Headless` in `_reference/wpf` → zero matches.
  The WPF test harness is a hidden-HWND STA thread (`HwndSource` is the only route to a
  `PresentationSource`); CI for `XamlMcp.Wpf` is Windows-only.
- **STA/Dispatcher differences**: WPF's `Dispatcher` is per-thread STA with different
  priorities/idle semantics than Avalonia's; the §4 serialized-dispatch/timeout/abort design
  maps conceptually (`DispatcherOperation.Abort` exists in WPF) but needs its own verification
  pass in the M10 spec.
- **Paper mapping ≠ implementation feasibility**: the protocol stays **provisional until M10
  validates this mapping in code**; both ends ship from this repo, so `ProtocolVersion` may
  still be bumped if a mapping fails in practice.
