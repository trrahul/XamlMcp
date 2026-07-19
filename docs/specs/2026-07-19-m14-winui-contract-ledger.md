# M14 WinUI contract ledger

- **Date:** 2026-07-19
- **Status:** completed research classification; M17 implementation verified 2026-07-19
- **Source baseline:** current shipping source after M17, plus M14/M17 executable evidence
- **Target:** self-contained unpackaged WinUI 3 on Windows App SDK 2.3.1

## 1. Decision vocabulary

- **Common** means WinUI can preserve the existing observable wire meaning.
- **Capability-gated** means the member stays in protocol v1 but WinUI advertises the precise
  availability flag and rejects disabled use with `unsupported-capability`.
- **Framework extension** means an Avalonia concept has no honest WinUI equivalent.
- **Windows framework-independent** means the Driver behavior sits outside the XAML agent and is
  unchanged by the attached UI framework.

Fidelity is **full**, **degraded**, **conditional**, or **unsupported**. The M14 spikes established
feasibility; M17 subsequently supplied the named production proofs and shipped the WinUI agent.

## 2. Mechanical coverage index

The row groups below cover the same stable surface families as the M10 ledger, regenerated against
the current source rather than copied from the pre-M13 tree.

| Family | Current members |
|---|---|
| Version/JSON-RPC | `ProtocolInfo.ProtocolVersion`, `DiscoverySchemaVersion`, `DescribeMismatch`; `JsonRpcRequest.JsonRpc`, `Id`, `Method`, `Params`; `JsonRpcError.Code`, `Message`, `Data`; success/error envelope fields |
| Transport helpers | `InspectorJson.Options`; `FrameReader.MaxHeaderBytes`, constructor, `ReadFrameAsync`; `FrameWriter` constructor, `WriteFrameAsync`; framing exceptions and `FrameTooLargeException.DeclaredLength`, `MaxFrameBytes`; `JsonRpcConnection.PreAuthMaxFrameBytes`, `MaxFrameBytes`, `AuthenticateMethod`, constructor, `IsAuthenticated`, `PreAuthReadTimeout`, `RunAsync`; `InspectorRpcException.Code`; `InspectorErrorCodeNames.Name`; `ProtocolKeyVocabulary.Names`, `Contains`; all public constants/methods of `ProtocolText`, `ProtocolDigestRules`, and `ProtocolValueRules` |
| Authentication/discovery | `AuthenticateRequest.Token`; `AuthenticateResult.Capabilities`; all `DiscoveryInstanceDto` fields; `DiscoveryEntry.Path`, `Instance`; `DiscoveryPaths.ResolveDirectory`; `DiscoveryReader.TryRead`; `DiscoveryCatalog.Read`, `ReadEntries` |
| Capabilities | all `CapabilitiesDto` fields; `tree`, `tree.logical`, `search`, `ancestors`, `props`, `props.complete`, `set-prop`, `styles`, `resources`, `screenshot`, `pseudo-class`, `input`, `action`, `assets`, `open-asset`, `search.styleClass`, `search.pseudoClass`, `input-raw`, `action.command`, `observe` |
| Agent RPC methods | `authenticate`, `getCapabilities`, `getTree`, `search`, `getAncestors`, `getProps`, `setProp`, `getStyles`, `getResources`, `screenshot`, `pseudoClass`, `input`, `invokeAction`, `getAssets`, `openAsset` |
| Node/tree/search | `NodeRef.SnapshotId`, `NodeId`; every field of `TreeRequest`, `TreeNodeDto`, `TreeResult`, `SearchRequest`, `SearchResult`, `AncestorsResult` |
| Properties/values/styles/resources | every field of `PropsRequest`, `PropertyInfoDto`, `PropsResult`, `SetPropRequest`, `SetPropResult`, `ValueDto`, `StyleSetterDto`, `StyleFrameDto`, `StylesResult`, `ResourcesRequest`, `ResourceInfoDto`, `ResourcesResult`; every `ValueKind` value |
| Screenshot/pseudo-class | every field of `ScreenshotRequest`, `ScreenshotResult`, `PseudoClassRequest`, `PseudoClassResult` |
| Input/action/assets | every field of `InputRequest`, `InputResult`, `ActionRequest`, `ActionResult`, `CommandSlotDto`, `AssetsResult`, `OpenAssetRequest`, `OpenAssetResult` |
| Observation | every field of `ObserveOptionsDto`, `DigestNodeDto`, `DigestPropertyChangeDto`, `DigestTopLevelChangeDto`, `ChangeDigestDto`, `ObservedSnapshotDto` |
| Agent errors | all twelve `InspectorErrorCode` values, numbers 1001–1012, and canonical kebab-case names |
| MCP local tools | `list-apps` result fields; `attach.pid` and capability result |
| MCP agent tools | `tree`, `search`, `ancestors`, `props`, `styles`, `resources`, `assets`, `screenshot`, `open-asset`, `set-prop`, `pseudo-class`, `input`, `action`, including every schema parameter and description |
| Hosting seam | `IAgentEndpoint.BuildCapabilities`, `HandleAsync`; `DesktopAgentServerOptions.DiscoveryDirectory`, `Handler`; `DesktopAgentServer.Start`, `UpdateMainWindowTitle`, `DisposeAsync` |
| MCP Driver tools | `dialog-wait`, `dialog-act`, `window-list`, `window-act`, including every schema parameter and description |
| Driver seam/DTOs/errors | all `IDriverHost` members; every `DialogKind` value and Driver result field; `DriverException.Slug`; all twelve stable Driver slugs |

The coverage scan is deliberately source-shaped: DTO fields are grouped only when every member in
the group has the same WinUI verdict. A new member in any listed source family must be added to this
index and one classification row before M17 review can pass.

<!-- contract-inventory-sha256: 217a9a9a2b406325b245a38ef70fc5bf2dfb1c3274af20dcf987eb2c6fb5d18b -->

Run `pwsh -File research/M14.WinUI.Spikes/verify-contract-ledger.ps1`. It reflects the shipping
Protocol and Hosting assemblies, extracts capability/RPC/MCP members, fingerprints the endpoint,
net10 Driver, and tool-description sources, and exits nonzero when the generated inventory differs
from this reviewed ledger baseline.

## 3. Transport, discovery, hosting, and capabilities

| Contract member | Stable semantics | WinUI path | Classification | Fidelity | Protocol action | Production proof | Evidence |
|---|---|---|---|---|---|---|---|
| Version, JSON-RPC envelopes, serialization, framing, limits, and typed handler errors | Exact protocol match; bounded LSP-style frames; camelCase/string enums/null omission | Reuse Protocol and Hosting assemblies without UI references | Common | Full | Retain v1 unchanged | Existing transport malformed-frame/mismatch suite plus WinUI live wrong-token and reconnect tests | M14 H1; current Protocol/Hosting source; M17 live gate |
| `ProtocolText`, `ProtocolDigestRules`, `ProtocolValueRules` public constants/methods | Framework-neutral UTF-16-safe display/value bounds, invariant safe formatting, numeric classification, divergent digest projection, category cap, and attribution text | Reuse Protocol directly from every WinUI tree/value/observation service | Common | Full | Retain the M13 semantics unchanged | Existing Protocol rules suite plus WinUI value/digest integration cases | `ProtocolRules.cs`; M14 P1–P3 and O1–O2 |
| Authentication request/result | Per-launch token must be the first call | `DesktopAgentServer` authenticates before endpoint dispatch | Common | Full | Retain | Wrong token closes; correct token returns WinUI capabilities | M14 `hosting-boundary` case |
| All discovery fields/helpers, including `DiscoveryEntry`/`ReadEntries` | Private current-user rendezvous, exact source-path cleanup, stale-process defense, sanitized app display | Hosting writes `frameworkId=winui`; catalog keeps the local path paired with its parsed instance but never sends it over MCP; WinUI lifecycle updates title | Common | Full | Additive local helper; retain wire privacy | Existing stale-process/racing-file suite plus WinUI fresh discovery and registered-window title proofs | M14 H1; M13 Hosting implementation; M17 attach/live gates; M19 catalog refactor |
| `IAgentEndpoint`, `DesktopAgentServerOptions`, `DesktopAgentServer` public seam | Framework endpoint is isolated from transport ownership | `XamlMcp.WinUI` implements the existing interface; app owns start/dispose | Common | Full | Retain unchanged | Compile reference and real named-pipe lifecycle | M14 `hosting-boundary` case |
| `CapabilitiesDto` identity fields and `Tools` | One capability object drives auth, attach, and routing | WinUI composition builds one immutable map | Common | Full | Retain; no new DTO | Table-driven false-flag pre-dispatch rejection | M14 findings; M13 endpoint seam |
| `tree`, `search`, `ancestors` | Snapshot-scoped bounded inspection | Explicit registered windows and `XamlRoot`; visual traversal only | Capability-gated | Conditional | Advertise true; add detail key `tree.logical=false` | Multi-window, nested-popup, bounds, stale-id, and logical-scope rejection tests | M14 T1–T3; `tree-popup` case |
| `props`, `set-prop` | Enumerate/read and safely mutate dependency properties | Public dependency-property metadata plus `GetValue`/`SetValue`/`ClearValue` | Capability-gated | Degraded enumeration, full known-property mutation | Advertise true; add detail key `props.complete=false` | Catalog, attached/local values, owner ambiguity, codecs, clear, read-only tests | M14 P1–P3 |
| `styles` | Return style frames with explicit degradation | Public `Style`, setters, and value-source summaries | Capability-gated | Degraded | True only with `StylesResult.Degraded=true` and reason | Theme/style/trigger sample with non-empty reason | M14 S1; `styles-resources-states` case |
| `resources` | Bounded nearest-scope-first resources | Element ancestry and application dictionaries | Common | Full within public dictionaries | Advertise true | Local/ancestor/app/merged precedence and cap | M14 P4 |
| `screenshot` | Local software render to bounded PNG | `RenderTargetBitmap` for registered roots, elements, and open popups | Capability-gated | Degraded | Advertise true; preserve per-target typed failure | DPI/alpha/background/cap/popup/detached/collapsed/native-airspace matrix | M14 G1; `rendering` case |
| `pseudo-class`, `search.pseudoClass` | Avalonia class-state inspection/mutation | Visual states are a distinct WinUI concept | Framework extension | Unsupported | Advertise false; typed rejection | False-flag routing tests | M14 P5–P6 |
| `search.styleClass` | Avalonia style-class predicate | WinUI has no equivalent public element class list | Framework extension | Unsupported | Advertise false; typed rejection | False-predicate rejection | M14 P5 |
| `input`, `input-raw` | Deliver attributed pointer/key/text input through the app pipeline | No supported public targeted synthesis API met the contract | Capability-gated | Unsupported | Advertise both false; do not use global `SendInput` | Every input request rejected before service invocation | M14 I1; `input` case |
| `action`, `action.command` | Semantic control operations and command slots | Per-verb public control API or automation provider; provider selection semantics; reflected `ICommand` slots | Capability-gated | Conditional per verb; protocol v1 has no mechanism-attribution field | Advertise both true; retain DTOs; fail unsupported target/verb combinations honestly | Representative invoke/toggle/value/range/expand/select/scroll/command controls with state read-back and guards | M14 A1–A2; M17 review reconciliation |
| `assets`, `open-asset` | Enumerate opaque IDs and round-trip bounded bytes | Controlled published `Assets` roots; `xamlmcp-asset:///` IDs | Capability-gated | Full for approved unpackaged assets | Advertise true; retain `Uri` as opaque field | Fresh self-contained publish, exact byte/MIME/cap/traversal tests | M14 U1–U2 |
| `observe` | Bounded before/wait/flush/after sample, not global quiescence | DispatcherQueue cycle plus structural/render/provider-state fingerprints and top-level journal | Capability-gated | Conditional; pure position moves and undiscovered open-close popups may be absent | Advertise true; retain v1 meaning | Settle 0/default/max/cancel, animation, watched popup/window lifecycle, provider-state, truncation tests | M14 O1–O2; M17 review reconciliation |

Additive detail keys such as `tree.logical` and `props.complete` live in the existing extensible
Boolean `Tools` dictionary. They clarify fidelity without changing the meaning of an existing key;
old servers and clients already ignore unrecognized dictionary entries.

## 4. Tree, values, rendering, interaction, and observation fields

| Contract member | Stable semantics | WinUI path | Classification | Fidelity | Protocol action | Production proof | Evidence |
|---|---|---|---|---|---|---|---|
| `NodeRef.SnapshotId`, `NodeId`; `TreeResult.SnapshotId` | Opaque identity valid only for one current snapshot | Weak registry minted on the owning DispatcherQueue | Common | Full | Retain | Replacement, collection, detach, wrong-root tests | M14 T1–T3; `tree-popup` case |
| `TreeRequest.Scope`, `Root`, `Depth`, `MaxNodes` | Select bounded visual/logical traversal and optional subtree | Visual is supported; logical is rejected as disabled detail capability | Capability-gated | Full visual; unsupported logical | Retain request shape | Visual bounds and `tree.logical=false` rejection | M14 T1–T3; `tree-popup` case |
| All `TreeNodeDto` and remaining `TreeResult` fields | Bounded forest rows and truncation metadata | Registered Window content plus open popups per XamlRoot | Common | Full for visual scope | Retain | Multiple roots, nested popup, depth/node caps | M14 T1–T3; `tree-popup` case |
| All `SearchRequest`, `SearchResult`, `AncestorsResult` fields | AND predicates, paging, minted snapshot, nearest-first visual ancestors | Visual snapshot/query; class predicates gated false | Capability-gated | Full for enabled predicates | Retain | Predicate/paging/ancestor ordering and disabled predicates | M14 tree findings plus M17 implementation gate |
| All `PropsRequest`, `PropertyInfoDto`, `PropsResult` fields | Filtered property rows plus patterns/commands | Known public DP catalog; source reduced to local/non-local; no complete attached/local enumeration | Capability-gated | Degraded | Retain fields; report bounded truthful inventory | Known/attached/local/style/default/read-only cases | M14 P1–P3 |
| `SetPropRequest.Ref`, `Owner`, `Name`, `Value`, `Observe`; all `SetPropResult` fields | Resolve, write/clear, return immediate state and optional observation | Known DP lookup and framework converters | Common for supported codecs | Full per supported kind | Retain | Round-trip, ambiguity, clear, failure translation | M14 P1–P3 |
| Every `ValueKind`; all `ValueDto` fields | Stable bounded scalar/summary vocabulary; `Unset` clears local value | WinUI types encoded into the existing neutral kinds | Common | Full for scalar kinds; degraded summaries by design | Retain | Every kind decode/read summary and size bound | M14 property spike plus M17 codec suite |
| All style/resource DTO fields | Ordered bounded diagnostic rows; styles can declare degradation | Public WinUI dictionaries/styles and existing degradation fields | Capability-gated | Resources full; styles degraded | Retain | Precedence/cap and honest style reason | M14 S1/R1/V1; `styles-resources-states` case |
| All screenshot DTO fields | Optional node/root, color background, byte cap; PNG geometry/scaling | WinUI `RenderTargetBitmap` and PNG encoder | Capability-gated | Degraded | Retain | Root/element/popup, DPI, alpha, cap and unsupported target cases | M14 G1; `rendering` case |
| All pseudo-class DTO fields | Avalonia class-state mutation and optional observation | No alias to VisualStateManager | Framework extension | Unsupported | Retain and gate false | Typed rejection | M14 P5–P6 |
| All input DTO fields | Targeted attributed pointer/key/text request and result | No production service while capability is false | Capability-gated | Unsupported | Retain and gate false | Schema retained; typed rejection for every kind/mechanism | M14 I1; `input` case |
| All action DTO fields | Eleven semantic patterns, arguments, resulting state, observation | Provider/control API per verb with state read-back where represented | Capability-gated | Conditional; no per-call mechanism attribution exists in v1 | Retain unchanged | Each enabled verb on real controls, plus unavailable/provider-failure paths and selection/disabled guards | M14 A1; M17 review reconciliation |
| All command-slot fields | Stable property identity, optional parameter property, executable state | Reflect public `ICommand`-typed properties | Common | Full | Retain | Zero/one/multiple slot and CanExecute matrix | M14 A2 |
| All asset DTO fields | Sorted opaque IDs, unchanged open request, MIME/length/bytes | Approved unpackaged publish roots | Capability-gated | Full | Retain | Fresh publish and hostile identifier matrix | M14 U1–U2 |
| All observation DTO fields | Bounded structural/property/top-level/render digest and optional new snapshot | Explicit monotonic top-level journal plus two fingerprints | Capability-gated | Conditional | Retain | Counts/caps/attribution, animation and transient lifecycle | M14 O1–O2 |

## 5. Errors and MCP descriptions

| Contract member | Stable semantics | WinUI path | Classification | Fidelity | Protocol action | Production proof | Evidence |
|---|---|---|---|---|---|---|---|
| `StaleSnapshot` 1001 / `stale-snapshot`; `StaleNode` 1002 / `stale-node` | Caller must re-query | Registry validation | Common | Full | Retain numbers/names | Complete stale matrix | Current Protocol; M14 registry proof |
| `AppUnresponsive` 1003 / `app-unresponsive`; `OutcomeIndeterminate` 1004 / `outcome-indeterminate` | Timeout before entry means no mutation; after entry may mutate | Cancel-before-entry guard around `DispatcherQueue.TryEnqueue`; no dispatcher shutdown | Common | Full at defined boundary | Retain | Deterministic queued-before/after-entry timeout tests | M14 D1–D3 |
| `TooLarge` 1005 / `too-large`; `NotSettable` 1006 / `not-settable` | Bound exceeded; property/value cannot be safely written | Service-boundary validation/translation | Common | Full | Retain | Transport/render/asset caps and mutation failures | M14 property/render/asset cases |
| `CannotExecute` 1007 / `cannot-execute`; `AmbiguousCommand` 1008 / `ambiguous-command` | Command refused or requires explicit slot | Public `ICommand` evaluation and stable slot names | Common | Full | Retain | CanExecute false and multiple slot tests | M14 A2 |
| `Unauthenticated` 1009 / `unauthenticated`; `InvalidQuery` 1010 / `invalid-query`; `MethodNotFound` 1011 / `method-not-found`; `UnsupportedCapability` 1012 / `unsupported-capability` | Stable auth/query/routing failures | Shared Hosting/Protocol and WinUI endpoint validation | Common | Full | Retain | Table-driven wire errors, including every false flag | M14 H1; M17 gate |
| MCP `list-apps`/`attach` fields and descriptions | Sanitized catalog results and exact attach; opaque `instanceId` preferred while desktop `pid` remains compatible | M19 catalog/session routing over the existing Server/Hosting boundary | Common | Full for desktop; additive platform metadata is nullable | Add `instanceId`, `platform`, `device`, and `package`; retain legacy `pid`; never expose pipe, token, or discovery path | WinUI app listed/attached through MCP plus catalog selector/schema tests | M14 H1; M17 live workflow; M19 catalog slice |
| MCP `tree`, `search`, `ancestors`, `props`, `styles`, `resources`, `assets`, `screenshot`, `open-asset` parameters/descriptions | Existing schema mirrors agent DTOs and capabilities | Same server tools forward to WinUI | Common or capability-gated as corresponding RPC | Same as RPC | No schema change; make opaque/unpackaged wording framework-neutral | Generated schema snapshot plus live call per enabled tool | Current Server tools; M14 findings |
| MCP `set-prop`, `pseudo-class`, `input`, `action` parameters/descriptions | Existing mutation schema, observation options, and timeout caveat | Same forwarder; endpoint gates unsupported features | Common or capability-gated as corresponding RPC | Same as RPC | No schema change | Generated schema and typed rejection/success paths | Current Server tools; M14 findings |

All M14 agent-tool parameters remain exactly those enumerated in M10 §10.1. The later catalog-level
`list-apps`/`attach` additions are the explicit exception recorded above. `CancellationToken`
remains host plumbing, not a public tool parameter. No WinUI-only MCP tool is introduced in M14.

## 6. Driver boundary

| Contract member | Stable semantics | WinUI path | Classification | Fidelity | Protocol action | Production proof | Evidence |
|---|---|---|---|---|---|---|---|
| All `IDriverHost` members and server enablement | Optional out-of-process Win32/UIA driver tied to attached process generation | No WinUI reference; target process identity is sufficient | Windows framework-independent | Full | Retain unchanged | Existing Driver suite plus one WinUI window/dialog live path | M10/M13 Driver design; current contracts |
| `dialog-wait`/`dialog-act` parameters; every `DialogKind`, dialog DTO field, and description | Bounded structure-only native-dialog discovery and semantic action | Existing Win32/UIA adapters | Windows framework-independent | Full | Retain unchanged | WinUI sample file dialog accept/cancel and stale/negative cases | Current Driver code; M17 live gate |
| `window-list`/`window-act` parameters; every window DTO field and description | Owned top-level HWND enumeration and semantic window actions | Existing Win32 boundary | Windows framework-independent | Full | Retain unchanged | WinUI activate/move/resize/confirmed-close path | Current Driver code; M17 live gate |
| `DriverException.Slug` and all twelve Driver errors | Stable preflight/reference/policy/concurrency/action failures | Existing Driver translation | Windows framework-independent | Full | Retain unchanged | Existing slug suite; WinUI preflight smoke | Current Driver tests |

## 7. Protocol and support recommendation

Protocol **v1 remains correct**. No proved WinUI difference requires changing a stable field,
enumeration value, error number, method, or tool parameter. Unsupported concepts already have
capability flags and error 1012; partial fidelity already has degradation/result fields or can be
described with additive Boolean detail keys in `Tools`. Visual states must not be renamed to
pseudo-classes. Global OS input must not be presented as targeted `input`.

The production floor proposed for M17 is:

```text
Microsoft.WindowsAppSDK: 2.3.1 (Current channel)
TargetFramework: net8.0-windows10.0.26100.0
SupportedOSPlatformVersion: 10.0.17763.0
Deployment: self-contained, unpackaged, WindowsPackageType=None
Architecture gate: win-x64 initially
```

The compile SDK does not raise the runtime floor. APIs introduced above Windows 10 1809 require an
availability guard and a lower-platform test. Packaged/MSIX distribution is outside M14 and the
initial M17 implementation; adding it later is a distribution project, not a prerequisite for
unpackaged agent development.
