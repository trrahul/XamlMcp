# M10 contract ledger

- **Date:** 2026-07-19
- **Status:** completed
- **Source baseline:** `e39c995` plus the shipping source inventory below
- **Purpose:** classify the complete XamlMcp contract against WPF before M13 implementation

## 1. Reading the ledger

The classification vocabulary is normative for M10:

- **Common:** WPF can preserve the observable wire behavior.
- **Capability-gated:** the behavior is useful but lower-fidelity or conditional on a proved
  mechanism. The agent advertises the exact capability and rejects disabled use with
  `unsupported-capability`.
- **Framework extension:** the concept belongs to Avalonia; WPF advertises it false and rejects
  use. A similarly named WPF concept does not make it common.

Fidelity is **full**, **degraded**, **conditional**, or **unsupported**. `Contract action` says
whether M13 retains the member, clarifies framework-neutral wording, adds capability behavior, or
requires a breaking change. No row may claim shipped WPF support: all WPF entries remain planned
until their named M13 proof passes.

Driver availability is controlled by the server's opt-in `--enable-driver` switch. It is not a
member of `CapabilitiesDto`, whose `Tools` dictionary describes the attached in-process agent.

## 2. Shipping surface coverage index

This index is the mechanical completeness check for the source-derived rows in §§3–11.

| Family | Shipping members covered |
|---|---|
| Version and JSON-RPC | `ProtocolInfo.ProtocolVersion`, `DiscoverySchemaVersion`; `JsonRpcRequest.JsonRpc`, `Id`, `Method`, `Params`; `JsonRpcError.Code`, `Message`, `Data`; success/error envelope `JsonRpc`, `Id`, `Result`/`Error` |
| Protocol CLR helpers | `ProtocolInfo.DescribeMismatch`; `InspectorJson.Options`; `FrameReader.MaxHeaderBytes`, constructor, `ReadFrameAsync`; `FrameWriter` constructor, `WriteFrameAsync`; `FramingException`, `MalformedFrameException`, `FrameTooLargeException.DeclaredLength`, `MaxFrameBytes`; `JsonRpcConnection.PreAuthMaxFrameBytes`, `MaxFrameBytes`, `AuthenticateMethod`, `IsAuthenticated`, `PreAuthReadTimeout`, `RunAsync`; `InspectorRpcException.Code`; `InspectorErrorCodeNames.Name` |
| Authentication and discovery | `AuthenticateRequest.Token`; `AuthenticateResult.Capabilities`; `DiscoveryInstanceDto.SchemaVersion`, `Pid`, `ProcessStartedUtc`, `PipeName`, `Token`, `ProcessName`, `MainWindowTitle`, `StartedUtc`, `FrameworkId`, `FrameworkVersion`; `DiscoveryEntry.Path`, `Instance`; `DiscoveryPaths.ResolveDirectory`; `DiscoveryReader.TryRead`; `DiscoveryCatalog.Read`, `ReadEntries` |
| Capabilities | `CapabilitiesDto.Product`, `ProductVersion`, `ProtocolVersion`, `FrameworkId`, `FrameworkVersion`, `Tools`; `tree`, `search`, `ancestors`, `props`, `set-prop`, `styles`, `resources`, `screenshot`, `pseudo-class`, `input`, `action`, `assets`, `open-asset`, `search.styleClass`, `search.pseudoClass`, `input-raw`, `input-routed`, `action.command`, `observe` |
| Agent RPC methods | pre-auth `authenticate`; post-auth `getCapabilities`, `getTree`, `search`, `getAncestors`, `getProps`, `setProp`, `getStyles`, `getResources`, `screenshot`, `pseudoClass`, `input`, `invokeAction`, `getAssets`, `openAsset` |
| Node and tree | `NodeRef.SnapshotId`, `NodeId`; all fields of `TreeRequest`, `TreeNodeDto`, `TreeResult`, `SearchRequest`, `SearchResult`, `AncestorsResult` |
| Properties, values, styles, resources | all fields of `PropsRequest`, `PropertyInfoDto`, `PropsResult`, `SetPropRequest`, `SetPropResult`, `ValueDto`, `StyleSetterDto`, `StyleFrameDto`, `StylesResult`, `ResourcesRequest`, `ResourceInfoDto`, `ResourcesResult`; every `ValueKind` member |
| Screenshot and pseudo-class | all fields of `ScreenshotRequest`, `ScreenshotResult`, `PseudoClassRequest`, `PseudoClassResult` |
| Input, action, and assets | all fields of `InputRequest`, `InputResult`, `ActionRequest`, `ActionResult`, `CommandSlotDto`, `AssetsResult`, `OpenAssetRequest`, `OpenAssetResult` |
| Observation | all fields of `ObserveOptionsDto`, `DigestNodeDto`, `DigestPropertyChangeDto`, `DigestTopLevelChangeDto`, `ChangeDigestDto`, `ObservedSnapshotDto` |
| Agent errors | all twelve `InspectorErrorCode` values, numeric values 1001–1012, and their canonical kebab-case names |
| MCP-local tools | `list-apps`, including sanitized result fields `Apps`, `Pid`, `ProcessName`, `MainWindowTitle`, `FrameworkId`, `FrameworkVersion`, `StartedUtc`; `attach.pid` and `CapabilitiesDto` result |
| MCP agent tools | `tree`, `search`, `ancestors`, `props`, `styles`, `resources`, `assets`, `screenshot`, `open-asset`, `set-prop`, `pseudo-class`, `input`, `action`, including every public parameter and description |
| MCP Driver tools | `dialog-wait`, `dialog-act`, `window-list`, `window-act`, including every public parameter and description |
| Driver seam and DTOs | `IDriverHost.Enabled`, `OnAttached`, `OnDetached`, `NoteBaseline`, `DialogWait`, `DialogAct`, `WindowList`, `WindowAct`; `DialogKind`; every field of `DialogButton`, `DialogDescription`, `DialogWaitResult`, `DialogActResult`, `WindowInfo`, `WindowActResult`; `DriverException.Slug`. *(Amended M23, 2026-07-24: the four query/act members return the typed Contracts records — `DialogWaitResult`, `DialogActResult`, `IReadOnlyList<WindowInfo>`, `WindowActResult` — with serialization performed once in `DriverTools.Call` via `DriverJson`, relocated to `XamlMcp.Driver.Contracts`; wire JSON byte-identical.)* |
| Driver errors | `driver-unavailable`, `non-interactive-session`, `different-session`, `integrity-level-blocked`, `stale-ref`, `not-attached`, `unsupported-action`, `unsupported-dialog`, `path-not-allowed`, `ambiguous-target`, `no-dialog`, `driver-busy`, `confirmation-required`, `act-failed`. *(Amended M23, 2026-07-24 per the driver design doc's D6: `stale-dialog` → `stale-ref`/`not-attached`; unknown action verbs → `unsupported-action`; `unsupported-dialog` restricted to unadaptable dialog structures; window-act execution failures → `act-failed`.)* |

Source inventory: `src/XamlMcp.Protocol`, `src/XamlMcp.Avalonia/InspectorService.cs`,
`src/XamlMcp.Server/Tools`, `src/XamlMcp.Driver.Contracts`, and `src/XamlMcp.Driver`.

## 3. Transport, authentication, discovery, and capabilities

| Contract member | Current Avalonia/Server semantics | WPF classification and path | Fidelity | Contract action | M13 proof | Evidence |
|---|---|---|---|---|---|---|
| `ProtocolVersion` = 1; discovery schema = 1 | Exact-match agent/server protocol; independently versioned discovery file | Common; hosting package owns the check and schema | Full | Retain v1 subject to the final recommendation | Version mismatch and discovery-schema tests | `ProtocolInfo.cs`, `AgentSession.cs`, `DiscoveryReader.cs` |
| Protocol/framing CLR helpers and limits | Shared camelCase/string-enum/null-omitting JSON options; exact mismatch message; LSP-style bounded framing; pre-auth/post-auth caps and timeout; malformed/oversize exceptions close the connection; typed handler exception supplies the wire code | Common BCL desktop-host implementation | Full | Move implementation without changing constants, serialization profile, exception data, or connection behavior | Existing malformed-frame suite plus WPF hosting migration regression on both Avalonia lines | `InspectorJson.cs`, `ProtocolInfo.cs`, `Framing/*`, `JsonRpcConnection.cs`, `InspectorRpcException.cs`, `InspectorErrorCodeNames` |
| JSON-RPC request/envelopes | JSON-RPC 2.0; number/string/null ids; raw params; success has explicit result; errors have numeric code/message/optional data | Common BCL serialization and framing | Full | Retain | Existing framing suite plus WPF live request | `JsonRpcMessages.cs`, `JsonRpcConnection.cs` |
| `AuthenticateRequest.Token`; `AuthenticateResult.Capabilities` | Per-launch bearer token must be the first call; failed auth closes the connection | Common desktop host behavior | Full | Move implementation to `XamlMcp.Agent.Hosting` without wire change | Wrong token, replay/first-call, success tests | `CapabilitiesDto.cs`, `InspectorAgent.cs` |
| Discovery identity: `SchemaVersion`, `Pid`, `ProcessStartedUtc`, `PipeName`, `Token` | Private per-process rendezvous and stale-process defense | Common desktop host behavior | Full | Retain; never expose pipe/token through MCP | Fresh/stale discovery files and live attach | `CapabilitiesDto.cs`, `DiscoveryCatalog.cs` |
| Discovery display: `ProcessName`, `MainWindowTitle`, `StartedUtc`, `FrameworkId`, `FrameworkVersion` | App selection metadata; framework identity is explicit | Common; WPF derives version from WPF assembly and title on its dispatcher | Full | Retain | WPF sample appears correctly in `list-apps` | `CapabilitiesDto.cs`, `AppTools.cs` |
| `DiscoveryEntry.Path`, `Instance` | Reader-internal pairing of a file and deserialized instance | Common implementation API, not serialized wire | Full | Retain | Hosting unit test | `DiscoveryCatalog.cs` |
| `DiscoveryPaths.ResolveDirectory`; `DiscoveryReader.TryRead`; `DiscoveryCatalog.Read`, `ReadEntries` | Override → `XAML_MCP_DIR` → OS default resolution; schema-probed tolerant read; live/stale entry enumeration and pruning | Common desktop-host helpers | Full | Extract unchanged to Hosting or retain as Protocol helpers per M13 package refactor | Override/env/default, malformed/schema mismatch, dead-pid/start-time tests | `DiscoveryPaths.cs`, `DiscoveryReader.cs`, `DiscoveryCatalog.cs` |
| `CapabilitiesDto.Product`, `ProductVersion`, `ProtocolVersion`, `FrameworkId`, `FrameworkVersion`, `Tools` | Agent identity and per-tool Boolean map returned by auth/attach | Common; WPF composes the same DTO once and routing consults the same map | Full | Retain and single-source advertisement/routing | Every false capability rejected before service invocation | `CapabilitiesDto.cs`, `InspectorService.cs` |
| Method capabilities: `tree`, `search`, `ancestors`, `props`, `set-prop`, `resources`, `screenshot`, `input`, `action`, `observe` | Shipping Avalonia agent advertises true | Common candidates on WPF | Conditional until live proof | Retain | Representative live pipe loop on both Avalonia lines and WPF | `InspectorService.cs` |
| `styles` | Avalonia true only when its diagnostic compatibility path exists | Capability-gated; WPF public style walk is always degraded | Degraded | Retain existing result degradation fields | Degraded frame/source integration tests | `InspectorService.cs`; WPF `FrameworkElement.Style` |
| `assets`, `open-asset` | Avalonia enumerates/opens `avares://` assets | Capability-gated; WPF pack-resource enumeration is convention-based | Conditional | Clarify opaque agent-issued identifier; WPF uses pack URIs; advertise true only if package proof passes | Fresh SDK-style package enumeration/open test | `AssetDtos.cs`, `AssetService.cs` |
| `search.styleClass`, `search.pseudoClass`, `pseudo-class` | Avalonia class/pseudo-class predicates and mutation | Framework extensions; WPF has no element class list or equivalent pseudo-class mutation | Unsupported | Retain flags; false on WPF | False advertisement and pre-dispatch rejection | `InspectorService.cs`; WPF `FrameworkElement`/`UIElement` |
| `input-raw` | True only when the Avalonia compatibility shim resolves its raw pipeline | Capability-gated on WPF; false until a genuine input-pipeline proof passes | Conditional | Retain independent from `input` | Focus, hit-test, key/text, and mechanism-attribution live proof | `InspectorService.cs`, `InputService.cs`; WPF `InputManager` |
| `action.command` | Command-slot discovery and execution supported | Common through WPF `ICommand` | Conditional until live proof | Retain | CanExecute false/true and ambiguous-slot tests | `ActionService.cs`; WPF/BCL `ICommand` |

Capability-key semantics added during cross-framework implementation:

| Capability key | Advertised semantics | Framework values | Compatibility | MCP behavior | Proof |
|---|---|---|---|---|---|
| `input-routed` | True when the agent accepts `mechanism="routed"`; independent of `input-raw` | WPF/Avalonia true; WinUI/MAUI Windows false; MAUI Android true | Additive protocol-v1 capability | The MCP tool defaults to routed when true and raw otherwise; explicit mechanisms win | Endpoint capability tests plus MCP forwarding tests |

## 4. Tree, search, ancestors, and node identity

| Contract member | Current Avalonia/Server semantics | WPF classification and path | Fidelity | Contract action | M13 proof | Evidence |
|---|---|---|---|---|---|---|
| RPCs `getTree`, `search`, `getAncestors` | UI-thread tree snapshots; a later tree/search invalidates prior ids | Common; serialized WPF dispatcher, weak node registry | Full within one supported dispatcher | Retain; explicitly exclude secondary UI-thread windows | stale snapshot/node and dispatcher-abort branches | `InspectorService.cs`, `NodeRegistry.cs`; WPF `Dispatcher` |
| `NodeRef.SnapshotId`, `NodeId` | Opaque snapshot-scoped identity, never persistent object identity | Common for WPF in-process desktop | Full | Retain | GC/detach/stale-reference tests | `NodeRef.cs`, `NodeRegistry.cs` |
| `TreeRequest.Scope`, `Root`, `Depth`, `MaxNodes` | `visual`/`logical`; optional subtree; bounded depth/count | Common via `VisualTreeHelper`/`LogicalTreeHelper` | Full | Clarify framework-neutral wording only | visual/logical, scoped, depth, truncation matrix | `TreeDtos.cs`; WPF `VisualTreeHelper`, `LogicalTreeHelper` |
| `TreeNodeDto.NodeId`, `Type`, `Name`, `ChildCount`, `KeyProps`, `Children` | Bounded recursive row; key props are small strings; children may be omitted by depth | Common except Avalonia-only `classes` key omitted on WPF | Full with framework-specific key omissions | Retain | mixed visual/logical and child-count tests | `TreeDtos.cs`, `TreeService.cs`; WPF `FrameworkElement.Name` |
| `TreeResult.SnapshotId`, `Roots`, `Truncated`, `TotalNodes` | New snapshot and bounded forest metadata | Common | Full | Retain | multiple windows/popups, dedupe, cap tests | `TreeDtos.cs`; WPF `Application.Windows`, `PresentationSource.CurrentSources` |
| `SearchRequest.Type`, `TypeMatch`, `Name`, `Text`, `MaxResults`, `Offset` | AND-combined predicates; type exact/substring; paged result | Common with framework-native text extraction | Full | Clarify `Name`/text without Avalonia types | predicate, paging, empty-query tests | `TreeDtos.cs`, `SearchService.cs` |
| `SearchRequest.StyleClass`, `PseudoClass` | Exact Avalonia class/pseudo-class filters | Framework extensions | Unsupported | Retain fields and reject when corresponding flags are false | each disabled predicate fails before search service | `TreeDtos.cs`, `InspectorService.cs` |
| `SearchResult.SnapshotId`, `Matches`, `TotalMatches`, `Offset`, `Truncated` | Search mints a snapshot; page metadata reports full count | Common | Full | Retain | live paged search and stale-ref check | `TreeDtos.cs` |
| `AncestorsResult.SnapshotId`, `Ancestors` | Existing snapshot id; visual parent chain nearest first | Common via `VisualTreeHelper.GetParent` | Full | Retain | root-to-leaf ordering and detached node | `TreeDtos.cs`; WPF `VisualTreeHelper.GetParent` |

## 5. Properties, values, styles, and resources

| Contract member | Current Avalonia/Server semantics | WPF classification and path | Fidelity | Contract action | M13 proof | Evidence |
|---|---|---|---|---|---|---|
| `PropsRequest.Ref`, `Filter` | Enumerate one node; optional case-insensitive name filter | Common | Full | Retain | hidden-HWND property enumeration/filter | `PropertyDtos.cs` |
| `PropertyInfoDto.OwnerType`, `Name`, `PropertyType` | Dependency-property identity and declared type | Common via descriptors plus local-value enumeration | Full | Clarify property-system-neutral comments | attached/owner-collision tests | `PropertyDtos.cs`; WPF `DependencyPropertyDescriptor`, `GetLocalValueEnumerator` |
| `PropertyInfoDto.Value`, `Priority`, `IsReadOnly` | Effective bounded value, normalized source string, mutation guard | Common; WPF source category via `DependencyPropertyHelper.GetValueSource` | Full at category granularity | Define normalized source vocabulary in M13 | default/inherited/style/trigger/local/read-only matrix | `PropertyDtos.cs`; WPF `DependencyPropertyHelper`, `DependencyProperty.ReadOnly` |
| `PropsResult.Properties`, `Patterns`, `CommandSlots` | Sorted properties plus actionable automation/command discovery | Common; WPF peers/providers and `ICommand` slots | Conditional interaction fidelity | Retain | representative peers plus M16 exhaustive matrix | `PropertyDtos.cs`, `ActionService.cs` |
| `SetPropRequest.Ref`, `Owner`, `Name`, `Value`, `Observe` | Resolve property, parse bounded value, set or clear, optionally observe | Common through `SetValue`/`ClearValue` and type converters | Full for supported codecs | Clarify comments; no shape change | round-trip codecs, ambiguity, clear/inheritance | `PropertyDtos.cs`; WPF `DependencyObject.SetValue`, `ClearValue` |
| `SetPropResult.EffectiveValue`, `NewPriority`, `Digest`, `Snapshot` | Immediate post-write state plus optional observation | Common | Full | Retain | write then diff/scoped snapshot | `PropertyDtos.cs` |
| `ValueKind.Null`, `Boolean`, `Number`, `String`, `Enum`, `Color`, `Brush`, `Thickness`, `Rect`, `Point` | Scalar/value-object vocabulary serialized as text plus metadata | Common; WPF/BCL equivalents and converters | Full with framework-native type names | Remove Avalonia-only comments; preserve names/shapes | round-trip matrix on Avalonia 11/12 and WPF | `ValueDto.cs`; WPF converters |
| `ValueKind.Binding`, `Template`, `ControlRef`, `Collection`, `Complex` | Read-only bounded summaries, never recursive graphs | Common | Degraded by design | Clarify framework-neutral wording | depth/truncation/reference tests | `ValueDto.cs`, `ValueCodec.cs` |
| `ValueKind.Unset` | Mutation marker meaning clear the local value | Common via WPF `ClearValue` | Full | Clarify comment without changing JSON name | inherited-value restoration test | `ValueDto.cs`; WPF `DependencyObject.ClearValue` |
| `ValueDto.Kind`, `Text`, `TypeName`, `Summary`, `Truncated` | Bounded depth-1 value representation | Common | Full | Replace “Avalonia value” comment with “framework value” | all kind codecs and bounds | `ValueDto.cs` |
| `StyleSetterDto.Property`, `ValueText` | One normalized property assignment | Capability-gated on WPF | Degraded | Retain | setter and trigger sample | `StyleDtos.cs`; WPF `Setter` |
| `StyleFrameDto.FrameType`, `Selector`, `IsActive`, `Priority`, `Setters` | Ordered applied/reconstructed style frames | Capability-gated; WPF can expose reachable style/setter/trigger data, not a complete applied cascade | Degraded | Retain, allow null selector and explicit reason | styles sample with local/style/trigger values | `StyleDtos.cs`; WPF `Style.Setters`, `Triggers` |
| `StylesResult.Frames`, `Degraded`, `DegradationReason` | Explicitly reports fallback fidelity | Capability-gated; WPF always returns `Degraded: true` when enabled | Degraded | Retain | reason is non-empty and honest | `StyleDtos.cs` |
| `ResourcesRequest.Ref`, `MaxResources` | Optional node scope and bounded enumeration | Common | Full | Clarify “nearest framework resource scopes, then app” | local/ancestor/app/merged precedence test | `ResourceDtos.cs` |
| `ResourceInfoDto.Key`, `DefinedIn`, `Value` | String key, declaring scope label, bounded effective value | Common; non-string WPF keys use stable text representation | Full with bounded key projection | Clarify scope terminology | duplicate key and non-string key tests | `ResourceDtos.cs`; WPF `ResourceDictionary` |
| `ResourcesResult.Resources`, `Truncated` | Ordered bounded rows | Common | Full | Retain | cap and precedence test | `ResourceDtos.cs` |

## 6. Screenshot and Avalonia pseudo-class extension

| Contract member | Current Avalonia/Server semantics | WPF classification and path | Fidelity | Contract action | M13 proof | Evidence |
|---|---|---|---|---|---|---|
| `ScreenshotRequest.Ref`, `Background`, `MaxBytes` | Optional node/root render, parseable color fill, encoded-byte cap | Common via `RenderTargetBitmap` | Full with documented render caveats | Clarify color as agent-parseable | DPI, transparent/background, cap, popup tests | `ScreenshotDtos.cs`; WPF `RenderTargetBitmap` |
| `ScreenshotResult.Format`, `PixelWidth`, `PixelHeight`, `Scaling`, `Data` | PNG bytes and capture geometry/scaling | Common via `PngBitmapEncoder` and WPF DPI | Full | Retain | validate PNG and DPI at multiple scales | `ScreenshotDtos.cs`; WPF imaging APIs |
| `PseudoClassRequest.Ref`, `Name`, `On`, `Observe`; `PseudoClassResult.Classes`, `Digest`, `Snapshot` | Mutate Avalonia class state and optionally observe | Framework extension; WPF visual states are different semantics | Unsupported | Retain wire surface, flag false on WPF; do not alias VSM | pre-dispatch `unsupported-capability` | `PseudoClassDtos.cs`, `InspectorService.cs` |

## 7. Input, actions, and assets

| Contract member | Current Avalonia/Server semantics | WPF classification and path | Fidelity | Contract action | M13 proof | Evidence |
|---|---|---|---|---|---|---|
| `InputRequest.Ref`, `Kind`, `X`, `Y` | Target node or primary-root coordinates; click/move/wheel/key/type | Common candidate using WPF roots, transforms, hit testing, routed events | Conditional | Retain | focus, coordinate, hit-test and detached-target live tests | `InputDtos.cs`, `InputService.cs` |
| `InputRequest.Button`, `ClickCount`, `DeltaX`, `DeltaY` | Pointer button/count and wheel vector | Common candidate; framework event construction differs | Conditional | Retain | left/right/middle, double click, both wheel axes | `InputDtos.cs`; WPF input event args |
| `InputRequest.Key` | Case-insensitive parse of any defined Avalonia `Key` name; numeric strings rejected | Capability-gated normalized vocabulary; WPF maps the 202 common names and rejects the 21 Avalonia-only names | Full for common keys; unsupported for unavailable names | Clarify vocabulary while preserving all 223 accepted names | parser compatibility plus common/unavailable key tests | `InputDtos.cs`, `InputService.ParseKey`; key appendix §13 |
| `InputRequest.Direction`, `Text`, `Modifiers` | down/up/press; text; control/ctrl, shift, alt, meta | Common; WPF maps protocol tokens to its modifier/key/text mechanisms | Conditional | Retain exact tokens and `ctrl` alias | modifier combinations, Unicode text, direction tests | `InputDtos.cs`, `InputService.cs` |
| `InputRequest.Mechanism`, `Observe` | `routed` or capability-gated `raw`; optional observe cycle | Capability-gated; routed and raw must advertise/prove independently | Conditional | Retain; mechanism in result remains honest | real focus/capture/`DirectlyOver` and attribution checks | `InputDtos.cs`; WPF `InputManager` candidate |
| `InputResult.Mechanism`, `Kind`, `TargetType`, `TargetName`, `Digest`, `Snapshot` | Reports actual mechanism/attribution plus observation | Common if WPF can report the actual receiver/root honestly | Conditional | Retain | compare requested and actual paths | `InputDtos.cs` |
| `ActionRequest.Ref`, `Pattern` | One of invoke/toggle/value/rangeValue/expand/collapse/select/addToSelection/removeFromSelection/scroll/command | Common through WPF automation providers and `ICommand` | Conditional per verb | Retain | one live representative per verb; M16 exhaustive matrix | `ActionDtos.cs`, `ActionPatterns.cs`; WPF automation providers |
| `ActionRequest.Args`, `CommandProperty`, `CommandOwner`, `ScrollHorizontal`, `ScrollVertical`, `Observe` | Typed value/command selection/scroll percentages and observe | Common | Conditional | Retain | ambiguous command, args codec, scroll bounds | `ActionDtos.cs` |
| `ActionResult.Pattern`, `State`, `Digest`, `Snapshot` | Executed verb, bounded resulting state, observation | Common | Conditional | Retain | live state verification per representative verb | `ActionDtos.cs` |
| `CommandSlotDto.OwnerType`, `CommandProperty`, `ParameterProperty`, `CanExecute` | Discoverable command identity and executable state | Common through WPF `ICommand` properties | Full | Retain | zero/one/multiple slot tests | `ActionDtos.cs` |
| `AssetsResult.Assets` | Sorted list of absolute `avares://` URIs | Capability-gated; sorted absolute WPF pack URIs if convention proof passes | Conditional | Clarify opaque agent-issued identifiers that round-trip unchanged; no shape change | fresh-template `*.g.resources` enumeration | `AssetDtos.cs`, `AssetService.cs` |
| `OpenAssetRequest.Uri`, `MaxBytes` | Open a listed asset identifier with bounded read; the current identifier is an absolute Avalonia URI | Capability-gated; WPF known pack URI opening is public | Conditional on enumeration contract | Keep v1 field name; define it as the unchanged identifier returned by `assets` | listed asset opens; unknown/oversize errors | `AssetDtos.cs`; WPF pack URI/resource APIs |
| `OpenAssetResult.Uri`, `ContentType`, `Length`, `Data` | Echo URI, inferred media type, byte length/content | Common once assets are enabled | Full | Retain | image/text/binary content block tests | `AssetDtos.cs`, `InspectionTools.cs` |

## 8. Observation

| Contract member | Current Avalonia/Server semantics | WPF classification and path | Fidelity | Contract action | M13 proof | Evidence |
|---|---|---|---|---|---|---|
| `ObserveOptionsDto.Enabled`, `SettleMs`, `Snapshot`, `PixelHash` | Skip or run fingerprint → quiet window → diff; optional fresh target/window snapshot and pixel hash | Common only for the supported single WPF dispatcher; rendering/settling is a heuristic | Conditional | Retain; document the dispatcher and heuristic boundary | settle 0/250/5000, disabled path, scoped snapshot, pixel hash | `ObservationDtos.cs`, `ObservedMutationRunner.cs` |
| `DigestNodeDto.Path`, `Type`, `Name` | Structural digest identity, never snapshot node id | Common for WPF logical/visual fingerprints | Full within one fingerprint scope | Retain | repeated sibling and rename tests | `ObservationDtos.cs` |
| `DigestPropertyChangeDto.Node`, `Property`, `OldValue`, `NewValue` | Bounded transition for nodes present in both fingerprints | Common using selected WPF observable properties | Conditional coverage | Retain | property mutation and truncation | `ObservationDtos.cs` |
| `DigestTopLevelChangeDto.Kind`, `Type`, `Name` | Journaled popup/window lifecycle, including transient entries | Common candidate from window/presentation-source journaling | Conditional | Retain vocabulary after WPF live proof | transient popup open/close and window show/hide | `ObservationDtos.cs`, `TopLevelJournal.cs` |
| `ChangeDigestDto.NodesAdded`, `NodesAddedTotal`, `NodesRemoved`, `NodesRemovedTotal` | Capped lists plus uncapped counts | Common | Full | Retain | over-cap add/remove test | `ObservationDtos.cs` |
| `ChangeDigestDto.PropertyChanges`, `PropertyChangesTotal`, `TopLevelChanges`, `TopLevelChangesTotal` | Capped transition/lifecycle lists plus counts | Common candidate | Conditional | Retain | over-cap and transient lifecycle tests | `ObservationDtos.cs` |
| `ChangeDigestDto.RenderChanged`, `SettleMs`, `Attribution`, `Truncated` | Per-window render hashes, effective wait, mechanism attribution, any-list truncation | Common candidate with WPF render caveats | Conditional | Retain; attribution must name actual mechanism | render-only mutation, timeout-after-start, cap tests | `ObservationDtos.cs` |
| `ObservedSnapshotDto.Tree` | Fresh depth-limited scoped tree, invalidating old ids | Common | Full | Retain | targetSubtree/window and stale-old-ref tests | `ObservationDtos.cs` |

## 9. Typed agent errors

| Contract member | Current Avalonia/Server semantics | WPF classification and path | Fidelity | Contract action | M13 proof | Evidence |
|---|---|---|---|---|---|---|
| `InspectorErrorCode.StaleSnapshot` (`1001 stale-snapshot`); `StaleNode` (`1002 stale-node`) | Re-query required after snapshot replacement, collection, or detach | Common registry errors | Full | Retain values/names | stale matrix | `InspectorErrorCode.cs`, `NodeRegistry.cs` |
| `InspectorErrorCode.AppUnresponsive` (`1003 app-unresponsive`); `OutcomeIndeterminate` (`1004 outcome-indeterminate`) | Queued work aborted before start versus timed out after it may have started | Common using WPF dispatcher operation status/abort | Full only after race proof | Retain | deterministic pre-start and post-start timeout tests | `InspectorErrorCode.cs`; WPF `DispatcherOperation.Abort/Status` |
| `InspectorErrorCode.TooLarge` (`1005 too-large`) | Response/render/asset would exceed a bound | Common | Full | Retain | framing, PNG, asset caps | `InspectorErrorCode.cs`, services |
| `InspectorErrorCode.NotSettable` (`1006 not-settable`) | Value kind/property has no safe mutation codec | Common; translate converter/read-only failures deliberately | Full | Retain | unsupported codec/read-only tests | `InspectorErrorCode.cs`, `PropertyService.cs` |
| `InspectorErrorCode.CannotExecute` (`1007 cannot-execute`); `AmbiguousCommand` (`1008 ambiguous-command`) | Command refuses execution or several slots require selection | Common through WPF `ICommand` | Full | Retain | command matrix | `InspectorErrorCode.cs`, `ActionService.cs` |
| `InspectorErrorCode.Unauthenticated` (`1009 unauthenticated`) | First call was not valid authentication | Common hosting error | Full | Retain | connection close test | `InspectorErrorCode.cs`, `InspectorAgent.cs` |
| `InspectorErrorCode.InvalidQuery` (`1010 invalid-query`); `MethodNotFound` (`1011 method-not-found`) | Invalid supported-surface syntax/value versus unknown RPC | Common dispatcher/parser errors | Full | Retain | table-driven malformed requests | `InspectorErrorCode.cs`, `InspectorService.cs` |
| `InspectorErrorCode.UnsupportedCapability` (`1012 unsupported-capability`) | Known predicate/feature disabled for the agent | Common capability-routing error | Full | Retain and enforce before service code | every false WPF flag | `InspectorErrorCode.cs`, `InspectorService.cs` |

WPF exception names are implementation details, not wire contract. M13 catches and translates
expected `ArgumentException`, conversion failures, read-only dependency-property writes, dispatcher
abort/status outcomes, render failures, and automation-provider failures at service boundaries;
unclassified exceptions remain internal failures and must not acquire stable wire meaning.

## 10. MCP-local and MCP description surface

| Contract member | Current Avalonia/Server semantics | WPF classification and path | Fidelity | Contract action | M13 proof | Evidence |
|---|---|---|---|---|---|---|
| `list-apps` description and `Apps` rows (`Pid`, `ProcessName`, `MainWindowTitle`, `FrameworkId`, `FrameworkVersion`, `StartedUtc`) | Lists sanitized live discovery entries; pipe and token never leave server | Common desktop discovery | Full | Retain | WPF sample listing and stale-file pruning | `AppTools.cs` |
| `attach.pid` description and capability result | Replaces attachment by a pid returned from `list-apps`; exact protocol check | Common desktop handshake | Full | Clarify examples without assuming Avalonia | attach/detach/replace WPF sample | `AppTools.cs`, `AgentSession.cs` |
| `tree`, `ancestors`, `props` descriptions and all parameters | Explain snapshot lifetime, node refs, bounded traversal/property metadata | Common | Full | Replace framework-specific property wording where present | generated MCP schema snapshot plus live calls | `InspectionTools.cs` |
| `search` description and `type`, `typeMatch`, `name`, `styleClass`, `pseudoClass`, `text`, `maxResults`, `offset` | Documents predicates/paging but exposes extension predicates universally | Common tool with capability-gated parameters | Full when caller honors capabilities | State that attach flags gate class predicates | schema snapshot and WPF disabled-predicate calls | `InspectionTools.cs` |
| `styles`, `resources` descriptions and parameters | Styles may be unavailable/degraded; resource scope currently names Avalonia app ancestry | Capability-gated/common | Degraded/full | Make resource scope framework-neutral; preserve styles caveat | schema snapshot and live calls | `InspectionTools.cs` |
| `screenshot` description and `snapshotId`, `nodeId`, `background`, `maxBytes` | Software/local-origin render caveats and bounds | Common | Full with caveats | Generalize color parser wording | content-block and cap tests | `InspectionTools.cs` |
| `assets`, `open-asset` descriptions and `uri`, `maxBytes` | Prescribe `avares:` and `.axaml` examples; emit image/text/base64 blocks | Capability-gated | Conditional | Require identifier “returned by assets” and round-trip unchanged; keep `.xaml` text behavior | generated schema plus WPF package proof | `InspectionTools.cs` |
| `set-prop` description and all value/observe parameters | Writes/clears one dependency property and reports observe caveats | Common | Full | Replace `AvaloniaProperty.Name` with framework property name | schema snapshot plus write | `InteractionTools.cs` |
| `pseudo-class` description and all parameters | Avalonia extension presented as tool but gated by attached capability | Framework extension | Unsupported on WPF | Keep tool registered; description tells caller to check capability | schema snapshot and WPF rejection | `InteractionTools.cs` |
| `input` description and all pointer/key/text/mechanism/observe parameters | Routed/raw mechanism and actual attribution; key description names Avalonia enum | Capability-gated | Conditional | Replace key text with normalized protocol vocabulary | schema snapshot plus routed/raw matrix | `InteractionTools.cs` |
| `action` description and all pattern/argument/command/scroll/observe parameters | Eleven normalized verbs plus command slots | Common with per-pattern proof | Conditional | Retain | generated schema and representative verbs | `InteractionTools.cs` |

Every mutating MCP description retains the settle/snapshot/outcome-indeterminate caveat. A non-`none`
observation snapshot invalidates earlier node ids on every framework.

### 10.1 MCP parameter-description coverage

`CancellationToken` is host cancellation plumbing, not an MCP schema parameter. Every other public
parameter description is covered here and classified by its tool row above.

| MCP tool | Described parameters |
|---|---|
| `list-apps` | none |
| `attach` | `pid` |
| `tree` | `scope`, `snapshotId`, `nodeId`, `depth`, `maxNodes` |
| `search` | `type`, `typeMatch`, `name`, `styleClass`, `pseudoClass`, `text`, `maxResults`, `offset` |
| `ancestors` | `snapshotId`, `nodeId` |
| `props` | `snapshotId`, `nodeId`, `filter` |
| `styles` | `snapshotId`, `nodeId` |
| `resources` | `snapshotId`, `nodeId`, `maxResources` |
| `assets` | none |
| `screenshot` | `snapshotId`, `nodeId`, `background`, `maxBytes` |
| `open-asset` | `uri`, `maxBytes` |
| `set-prop` | `snapshotId`, `nodeId`, `name`, `owner`, `value`, `valueKind`, `unset`, `observe`, `settleMs`, `snapshot`, `pixelHash` |
| `pseudo-class` | `snapshotId`, `nodeId`, `name`, `on`, `observe`, `settleMs`, `snapshot`, `pixelHash` |
| `input` | `kind`, `snapshotId`, `nodeId`, `x`, `y`, `button`, `clickCount`, `deltaX`, `deltaY`, `key`, `direction`, `text`, `modifiers`, `mechanism`, `observe`, `settleMs`, `snapshot`, `pixelHash` |
| `action` | `snapshotId`, `nodeId`, `pattern`, `args`, `argsKind`, `commandProperty`, `commandOwner`, `scrollHorizontal`, `scrollVertical`, `observe`, `settleMs`, `snapshot`, `pixelHash` |
| `dialog-wait` | `timeoutMs` |
| `dialog-act` | `dialogRef`, `action`, `path`, `automationId` |
| `window-list` | none |
| `window-act` | `windowRef`, `action`, `x`, `y`, `width`, `height`, `confirm` |

## 11. Driver surface

| Contract member | Current Avalonia/Server semantics | WPF classification and path | Fidelity | Contract action | M13 proof | Evidence |
|---|---|---|---|---|---|---|
| CLI registration and `IDriverHost.Enabled` | Driver tools register only with `--enable-driver`; null host is disabled | Windows framework-agnostic candidate outside agent capabilities | Full | Retain separate server gate | server registration on/off against WPF | `DriverHostEntry.cs`, `IDriverHost.cs` |
| `OnAttached(pid, processStartedUtc)`, `OnDetached`, `NoteBaseline` | Pin process identity/generation; stale refs on detach; baseline before every mutating agent call | Common Windows process boundary | Full | Retain | attach replacement, process reuse, baseline order | `IDriverHost.cs`, `InteractionTools.Forward` |
| `dialog-wait.timeoutMs` and description | Wait up to clamped 30 s for a newly owned native dialog; bounded structure, no values | Windows framework-agnostic via Win32 ownership and UIA | Conditional until WPF live proof | Retain | WPF sample opens native file dialog; wait matches delta | `DriverTools.cs`, `DriverService.cs` |
| `DialogKind.FileDialog`, `MessageBox`, `Unsupported` | Adapter classification independent of XAML framework | Windows framework-agnostic | Full | Retain | WPF file dialog and message box | `DriverResults.cs`, `DialogAdapters.cs` |
| `DialogButton.AutomationId`, `ControlType`; `DialogDescription.Kind`, `Buttons`, `HasFileNameEdit`, `DescribedControls`, `Truncated` | Locale-independent bounded dialog structure; never reads control values | Windows framework-agnostic | Full | Retain | bounded/privacy assertions on WPF dialogs | `DriverResults.cs` |
| `DialogWaitResult.DialogRef`, `Description` | Opaque generation-scoped ref plus structure | Windows framework-agnostic | Full | Retain | close/detach/app-exit stale cases | `DriverResults.cs` |
| `dialog-act.dialogRef`, `action`, `path`, `automationId` and description | Semantic set-file-name/accept/cancel/select-button; path roots and ambiguity enforced | Windows framework-agnostic | Full | Retain | WPF open/cancel and allowed-path accept choreography | `DriverTools.cs`, `DriverService.cs` |
| `DialogActResult.State` | `closed` or `still-open` | Windows framework-agnostic | Full | Retain | both terminal states | `DriverResults.cs` |
| `window-list` description; `WindowInfo.WindowRef`, `Title`, `State`, `X`, `Y`, `Width`, `Height`, `CanMove`, `CanResize` | Owned top-level Win32 windows, physical-pixel bounds/capabilities | Windows framework-agnostic | Full | Retain | WPF window list and state/bounds | `DriverTools.cs`, `DriverResults.cs`, `WindowEnumerator.cs` |
| `window-act.windowRef`, `action`, `x`, `y`, `width`, `height`, `confirm` and description | Activate/move/resize/confirmed close; clamped work area | Windows framework-agnostic | Full | Retain | WPF move/resize/activate plus confirmed close in isolated sample | `DriverTools.cs`, `DriverService.cs` |
| `WindowActResult.State`, `X`, `Y`, `Width`, `Height` | Actual post-action bounds; state `ok`, `closed`, `still-open`, `target-exited`, or `confirmation-dialog-opened` | Windows framework-agnostic | Full | Retain | actual-bounds and close-dialog branches | `DriverResults.cs` |
| `DriverException.Slug` and MCP mapping | Server emits `slug: message` as `McpException` | Windows framework-agnostic | Full | Retain | one mapping test per slug family | `DriverException.cs`, `DriverTools.Call` |
| Preflight slugs `driver-unavailable`, `non-interactive-session`, `different-session`, `integrity-level-blocked` | Reject unsupported OS/session/integrity boundary before UIA/Win32 action | Windows framework-agnostic | Full | Retain | deterministic preflight fakes; available-path WPF live test | `IDriverHost.cs`, `WindowsDriverPreflight.cs` |
| Reference/shape slugs `stale-ref`, `not-attached`, `unsupported-action`, `unsupported-dialog`, `ambiguous-target`, `no-dialog` | Reject stale/unknown refs, detached driver, unknown action verbs, unsupported structures, ambiguous selectors, timeout with no dialog | Windows framework-agnostic | Full | Retain (slugs renamed M23 2026-07-24, D6) | WPF dialog negative matrix | `DriverService.cs`, `DialogAdapters.cs` |
| Policy/concurrency/action slugs `path-not-allowed`, `driver-busy`, `confirmation-required`, `act-failed` | Enforce file roots, exclusive operation, destructive confirmation, sanitized action failure | Windows framework-agnostic | Full | Retain | path/concurrency/confirmation/failure tests | `PathRoots.cs`, `DriverService.cs` |

The WPF proof is intentionally end-to-end. Win32/UIA similarity is not enough: M13 must run one
window-management sequence and one native-dialog choreography against `WpfSampleApp` through MCP.

## 12. Source-derived decisions still to validate

The source inventory yields these M10 decisions before external-framework evidence is applied:

1. No DTO shape is inherently Avalonia-only. Framework leaks are comments, URI wording, property
   source vocabulary, class/pseudo-class capabilities, and key mapping.
2. WPF can preserve snapshot-scoped identity within the explicitly supported single UI dispatcher.
3. Styles are honest only as degraded output.
4. WPF assets are conditional on a convention-based package proof; known-URI opening alone is not
   enough to advertise `assets` or `open-asset`.
5. Driver compatibility requires live WPF evidence even though its mechanism is Win32/UIA.

Tasks 3–5 add pinned WPF evidence, the exact key comparison, asset/observation details, and the
bounded WinUI/MAUI contradiction scan. The final recommendation is recorded separately in
`2026-07-19-m10-protocol-recommendation.md`.

## 13. Key-name inventory

The shipping parser uses case-insensitive `Enum.TryParse<Avalonia.Input.Key>` plus `Enum.IsDefined`.
It therefore accepts all named aliases and rejects numeric strings and undefined values.

Source comparison at the pinned checkouts found:

- Avalonia 11 names: **223**;
- Avalonia 12 names: **223**;
- differences between Avalonia 11 and 12: **none**;
- WPF `System.Windows.Input.Key` names: **202**;
- common names: **202**;
- WPF-only names: **none**;
- Avalonia-only names: **21**.

The Avalonia-only names are:

`FnLeftArrow`, `FnRightArrow`, `FnUpArrow`, `FnDownArrow`, `MediaHome`, `MediaChannelList`,
`MediaChannelRaise`, `MediaChannelLower`, `MediaRecord`, `MediaRed`, `MediaGreen`, `MediaYellow`,
`MediaBlue`, `MediaMenu`, `MediaMore`, `MediaOption`, `MediaInfo`, `MediaSearch`, `MediaSubtitle`,
`MediaTvGuide`, and `MediaPreviousChannel`.

The version-1-compatible protocol vocabulary is the union represented by the 223 current Avalonia
names. Avalonia preserves every accepted request. WPF maps the 202 shared names case-insensitively
and returns `unsupported-capability` for a defined vocabulary name it cannot represent. Unknown
names remain `invalid-query`. M13 must implement and test that distinction without narrowing the
Avalonia parser.

Evidence: `_reference/Avalonia-11/src/Avalonia.Base/Input/Key.cs`,
`_reference/Avalonia/src/Avalonia.Base/Input/Key.cs`, and
`_reference/wpf/src/Microsoft.DotNet.Wpf/src/WindowsBase/System/Windows/Input/Key.cs`.

## 14. WPF evidence and verification index

The pinned WPF checkout is `dotnet/wpf` main at
`83e6cbda760818a2ab885c4aa3fc7e3a39eedf58` (2026-07-16). Paths below are relative to
`_reference/wpf/src/Microsoft.DotNet.Wpf/src/`. The official-source Context7 check on 2026-07-19
also confirmed the pack-URI compiler path and public automation surface; the pinned source remains
the line-addressable evidence used by M13.

### 14.1 Hosting, roots, traversal, properties, styles, resources, and rendering

| Claim | Public WPF path | Required M13 proof |
|---|---|---|
| Primary application windows | `PresentationFramework/System/Windows/Application.cs:764` — `Application.Windows` | Two windows are separate roots; close/show journal entries do not duplicate roots |
| Popup/presentation roots | `PresentationCore/System/Windows/PresentationSource.cs:369` — `CurrentSources`; `PresentationFramework/System/Windows/Controls/Primitives/Popup.cs:3327,3352` — popup `HwndSource` lifecycle | Open nested popup and context menu; enumerate/dedupe while open; observe transient open/close |
| Single-dispatcher execution | `WindowsBase/System/Windows/Threading/DispatcherOperation.cs:127,246` — `Status`, `Abort()` | Abort-before-start maps to `app-unresponsive`; begun/timed-out work maps to `outcome-indeterminate`; secondary-dispatcher windows are explicitly out of scope |
| Visual traversal | `PresentationCore/System/Windows/Media/VisualTreeHelper.cs:47,70,119` — child count, child, parent | Hidden-HWND mixed tree, capped depth/count, detached node, and visual ancestor ordering |
| Logical traversal | `PresentationFramework/System/Windows/LogicalTreeHelper.cs` — public logical children/parent helpers | Content elements, templated elements, cycles/duplicates, and root boundaries |
| Property enumeration | `WindowsBase/System/Windows/DependencyObject.cs:2186` — local values; `WindowsBase/System/ComponentModel/DependencyPropertyDescriptor.cs:17,58` — descriptors | Local, inherited, attached, and descriptor-only dependency properties; owner/name collision |
| Property source | `PresentationFramework/System/Windows/DependencyPropertyHelper.cs:19-45,51-71,162-178` — `ValueSource`/`GetValueSource` | Normalize Default, Inherited, Style, StyleTrigger, Local, expression/animated/coerced modifiers |
| Mutation and clear | `WindowsBase/System/Windows/DependencyObject.cs:407,918` — `SetValue`, `ClearValue`; `WindowsBase/System/Windows/DependencyProperty.cs:904` — read-only metadata | Every writable `ValueKind`, read-only rejection, clear restoring inherited/style value |
| Style diagnostics | `PresentationFramework/System/Windows/FrameworkElement.cs:145`; `PresentationFramework/System/Windows/Style.cs:219,246` — `Style`, `Triggers`, `Setters` | Output is always marked degraded; active/source statements agree with `GetValueSource`; no complete cascade is claimed |
| Resource scopes | `PresentationFramework/System/Windows/FrameworkElement.cs:664,842`; `PresentationFramework/System/Windows/Application.cs:297,851`; `PresentationFramework/System/Windows/ResourceDictionary.cs:108` | Nearest element → ancestors → app precedence, reverse merged-dictionary precedence, duplicate/non-string keys, truncation |
| Screenshot | `PresentationCore/System/Windows/Media/Imaging/RenderTargetBitmap.cs:24-30,181`; `PresentationCore/System/Windows/Media/Imaging/PngBitmapEncoder.cs:42` | Hidden-HWND node/root capture, DPI/scaling, transparent/background fill, byte cap, popup separately, native-airspace caveat |
| Avalonia extensions absent | Repo-wide public surface check of WPF `UIElement` and `FrameworkElement` finds no element class/pseudo-class collection | `search.styleClass`, `search.pseudoClass`, and `pseudo-class` are false and rejected before a WPF service call; VSM is never substituted |

The single-dispatcher boundary is deliberate. WPF supports windows on multiple STA UI threads, but
M13 uses `Application.Windows` and the application's dispatcher as one consistency domain. It does
not promise to touch an object on a secondary dispatcher. The package documentation must state this
non-goal next to the general rule that all supported WPF object access occurs on its owning
dispatcher.

### 14.2 Input and action mechanisms

In this table, `.../I*Provider.cs` expands to
`UIAutomation/UIAutomationProvider/System/Windows/Automation/Provider/I*Provider.cs`.

| Claim | Public WPF path | Required M13 proof |
|---|---|---|
| Routed input event construction | `PresentationCore/System/Windows/Input/MouseEventArgs.cs:21`, `MouseButtonEventArgs.cs:23,48`, `MouseWheelEventArgs.cs:23`, `KeyEventArgs.cs:27`, `TextCompositionEventArgs.cs:27`; route through `UIElement.RaiseEvent` | Click/move/wheel/key/type reach the intended control with exact reported mechanism and attribution |
| Raw-pipeline candidate | `PresentationCore/System/Windows/Input/InputManager.cs:506` — public `ProcessInput(InputEventArgs)` | Prove that the constructed event traverses the genuine WPF input pipeline and preserves focus/hit-test/capture semantics; otherwise `input-raw` remains false |
| Synthetic-input limitations | WPF constructors accept devices, timestamps, sources, and keys, but event construction alone does not establish `Keyboard.FocusedElement`, `Mouse.DirectlyOver`, capture, or operating-system state | Live checks compare focus, `DirectlyOver`, capture, routed handlers, and control state; mechanism attribution never claims operating-system input |
| Peer creation and pattern discovery | `PresentationCore/System/Windows/Automation/Peers/UIElementAutomationPeer.cs:41`; `AutomationPeer.cs:270,2365-2380` — `CreatePeerForElement` and `GetPattern` mappings | Create peers on demand; absence is reported as an unsupported pattern, not inferred from control type |
| `invoke` | `UIAutomation/UIAutomationProvider/System/Windows/Automation/Provider/IInvokeProvider.cs:26` | Button live action changes app state |
| `toggle` | `.../IToggleProvider.cs:19` | ToggleButton live state cycle |
| `value` | `.../IValueProvider.cs:19` | TextBox live set/readback |
| `rangeValue` | `.../IRangeValueProvider.cs:36` | Slider live set/readback and bounds |
| `expand`/`collapse` | `.../IExpandCollapseProvider.cs:33` | Expander or ComboBox live state |
| `select`/`addToSelection`/`removeFromSelection` | `.../ISelectionItemProvider.cs:22` | Single- and multi-selection live behavior |
| `scroll` | `.../IScrollProvider.cs:33` | ScrollViewer horizontal/vertical percentage behavior |
| `command` | `System.Windows.Input.ICommand` plus dependency-property/property descriptors for command and optional parameter slots | `CanExecute` false/true, parameter conversion, zero/one/multiple slots |

The provider interfaces above establish a public path, not per-control parity. M13 proves one
representative control per verb. M16 owns the exhaustive WPF control-interaction matrix because
WPF peers are created on demand and controls expose patterns inconsistently.

The minimum set for advertising WPF `input-raw` is `click`, `move`, `key`, and `type`, matching the
kinds supported by the shipping Avalonia raw path. Raw `wheel` remains a known per-kind
`unsupported-capability` unless M13 separately proves and documents it; lack of raw wheel does not
turn off a capability whose existing semantics already allow that typed rejection.

### 14.3 Pack-resource assets

| Claim | Public WPF path or convention | Required M13 proof |
|---|---|---|
| Open a known resource | `PresentationFramework/System/Windows/Application.cs:555-574` documents resources inside `$(AssemblyName).g.resources` and exposes `Application.GetResourceStream(Uri)` | Open a known `.xaml`, image, text, and binary pack URI; verify media type, bytes, and cap |
| Construct pack URIs | `PresentationBuildTasks/MS/Internal/MarkupCompiler/MarkupCompiler.cs:2630` and its generated `InitializeComponent` path construct `/{Assembly};component/{resourceId}` | Returned URIs round-trip through `GetResourceStream` for app and referenced resource assembly |
| Enumerate resources | There is no public WPF “list pack resources” API. `PresentationFramework/System/Windows/SystemResources.cs:897` constructs `ResourceManager($"{assemblyName}.g", assembly)`, and build output uses the compiler convention above | Create a fresh SDK-style WPF template with Resource/Page/Content items; enumerate the manifest `ResourceSet`; compare exactly with expected logical names on supported target frameworks |

The enumeration row is intentionally weaker than the other mappings: it relies on a stable build
convention, not a public enumeration contract. M13 records the convention in code and package docs.
If the fresh-template proof fails or cannot produce stable absolute pack URIs, WPF advertises both
`assets` and `open-asset` false. Public known-URI opening does not justify advertising an asset tool
whose only legal request URI is normally discovered through `assets`.

### 14.4 Observation and Driver

| Claim | Public/framework-independent path | Required M13 proof |
|---|---|---|
| Top-level journal candidates | `PresentationCore/System/Windows/PresentationSource.cs:112,369` — source-change handling/current sources; `Popup.cs:1006,1016` — `Opened`/`Closed`; `Window.cs:1633,1660,1683` — activation/location/closed plus inherited size/visibility events | Brief popup opened and closed inside one settle window still emits both journal entries; window show/hide/close ordering is deterministic |
| Structural/property fingerprints | Same bounded visual/logical traversal and normalized dependency-property values as §§14.1–14.2 | Add/remove/property changes have stable paths/counts and bounded truncation |
| Pixel hash | Same `RenderTargetBitmap` path as screenshots, evaluated per supported window | Render-only change identifies the changed window; software-render/airspace caveat remains explicit |
| Settle semantics | One serialized application dispatcher plus bounded `DispatcherTimer`/operation scheduling | Settle 0/default/max, continual animation, queued-before-start timeout, and begun-before-timeout attribution |
| Driver process/window boundary | `XamlMcp.Driver` enumerates Win32 top-level windows by attached pid/start time and uses UIA adapters; it does not reference Avalonia | WPF `window-list` → move → resize → activate sequence through MCP |
| Driver native-dialog boundary | `DialogMatcher`, `DialogAdapters`, `FlaUiSurface`, and the baseline recorded by every mutating `InteractionTools.Forward` call | WPF sample opens a native file dialog; `dialog-wait` describes it; allowed-path set/cancel or accept completes; stale/ownership/privacy assertions pass |

Observation support is scoped to the same single-dispatcher model as node identity. “Settled” means
the configured quiet-window heuristic completed; it does not mean the compositor, another UI
thread, a native child HWND, or an asynchronous external operation reached global quiescence.

## 15. WinUI and MAUI contradiction scan

This is a rejection test for M10's neutral corrections, not a support claim. `Plausible` means only
that a public concept exists for later investigation. M14 and M15 must replace every plausible path
with executable evidence and an exact capability decision.

| Contract concern | WinUI 3 shallow result | .NET MAUI shallow result | M10 disposition |
|---|---|---|---|
| Visual identity | `Microsoft.UI.Xaml.Media.VisualTreeHelper` and `XamlRoot` provide a plausible visual/window scope; no WPF-style global model is assumed | `IVisualTreeElement` provides the logical layer, while `IElementHandler.VirtualView`/`PlatformView` proves a distinct native object may exist | Keep snapshot-scoped ids for desktop agents; M15 may require a layer discriminator and v2 because logical/native identity cannot be safely inferred |
| Logical tree | WinUI content/visual relationships require M14 evidence and may not supply a separate complete logical tree | MAUI logical traversal is the baseline rather than the native platform tree | Keep `TreeRequest.Scope`; capability-gate or redefine only in a future exact-match version if a framework cannot preserve its meaning |
| Properties and values | Dependency properties make owner/name/value concepts plausible; complete source-priority diagnostics are unproved | `BindableObject`/`BindableProperty` make property identity and mutation plausible; handler/native properties are a separate layer | Keep DTO shapes and bounded `ValueDto`; allow degraded source detail; never merge native and logical properties silently |
| Resources | WinUI element/application resource dictionaries are plausible | MAUI element/page/window/application dictionaries are plausible | Use framework-neutral scope/precedence wording; exact precedence belongs to each framework ledger |
| Assets | WinUI packaged assets have `ms-appx`-style semantics, with packaged/unpackaged differences for M14 | MAUI app-package APIs commonly address assets by logical filename and platform build action, not necessarily an absolute URI | **Reject “absolute URI” as the common semantic.** Define `Uri` as an opaque identifier emitted by `assets` and round-tripped to `open-asset`; Avalonia/WPF keep URI values |
| Input keys | WinUI virtual-key names need a mapping table; similarity to WPF is insufficient | Native key vocabularies differ by platform and logical MAUI may expose no uniform raw-key surface | Preserve all 223 v1 names; per-agent unavailable names return `unsupported-capability`; M14/M15 may add vocabulary or require a later version, but may not reinterpret existing names |
| Framework extensions | Visual states exist but are not Avalonia pseudo-classes | MAUI visual states also are not Avalonia pseudo-classes | Keep class/pseudo-class capabilities false; any `visual-state` feature requires a separate design |
| Observation | `DispatcherQueue`, window/popup lifecycles, and render paths are plausible, but cancellation and quiescence require spikes | Logical changes, handler changes, native run loops, rendering, navigation, and device lifecycle do not form one proven settle domain | Keep the observe contract stable only for M13's desktop in-process scope; M14/M15 may require a different model and protocol version |
| Screenshot/actions | WinUI render and automation peers/providers are plausible | Logical semantics/commands are plausible; native rendering and accessibility are per-platform backends | Retain capability gating and mechanism attribution; paper mapping never enables a capability |
| Discovery/transport | Desktop named pipes remain plausible for WinUI | Physical devices and simulators require discovery/transport separate from UI RPC semantics | Keep `XamlMcp.Agent.Hosting` explicitly desktop-only; do not place transport assumptions in UI DTOs |

Evidence checked on 2026-07-19:

- official Windows App SDK/WinUI source and templates through Context7
  (`/microsoft/windowsappsdk`, `/microsoft/microsoft-ui-xaml`), including WinUI project/window
  topology and packaged application identity;
- official .NET MAUI 10.0.51 API surface through Context7 (`/dotnet/maui/10.0.51`), including
  `IElementHandler.PlatformView`, `VirtualView`, handler command/value mapping, and Windows lifecycle;
- the M14/M15 charters, which already require packaged/unpackaged WinUI proofs and logical/native
  MAUI identity, multi-run-loop observation, platform assets, and device transport investigation.

Result: after widening asset semantics from “absolute URI” to “agent-issued identifier,” the scan
finds no obvious contradiction that blocks M10. It does not strengthen the protocol stability
claim: M13 may stabilize version 1 only for desktop in-process agents, and M14/M15 retain explicit
authority to recommend a later exact-match version.
