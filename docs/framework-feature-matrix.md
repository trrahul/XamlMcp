# Framework feature and tool matrix

This living document tracks shipped, planned, and investigated XamlMcp support by framework. It is
the support source of truth for users and milestone reviewers. A paper mapping never counts as
shipped support.

## Status legend

| Code | Meaning |
|---|---|
| **S** | Shipped and verified through the framework's required live gate |
| **C** | Shipped, but capability-gated, degraded, platform-limited, or node-dependent |
| **P** | Planned by an approved roadmap milestone; implementation remains unverified |
| **I** | Investigation or design scheduled; implementation is not committed |
| **U** | Unsupported by design for this framework or platform |
| **—** | Not applicable at this layer |

Clients must still read the attached agent's capability map. This matrix summarizes product
support; runtime capabilities remain authoritative for one process.

## Framework lifecycle

| Framework | Product state | Milestone evidence | Supported execution model |
|---|---|---|---|
| Avalonia 11.3.x and 12.x | **S** | M1–M9; M12 control × interaction evidence in the [findings ledger](specs/2026-07-19-control-matrix-findings.md) | In-process desktop agent; cross-platform framework, with platform limits per tool |
| WPF on modern .NET | **S** | [M10 ledger](specs/2026-07-19-m10-contract-ledger.md), [v1 recommendation](specs/2026-07-19-m10-protocol-recommendation.md), [M13 implementation](specs/2026-07-19-m13-wpf-agent-design.md), [M16 control matrix](specs/2026-07-19-wpf-control-matrix-findings.md) | Windows desktop, one supported WPF UI dispatcher per process |
| WinUI 3 | **P** | [M14 ledger](specs/2026-07-19-m14-winui-contract-ledger.md), [architecture](specs/2026-07-19-m14-winui-agent-design.md), M17 | Self-contained unpackaged Windows desktop; explicit windows on one DispatcherQueue |
| .NET MAUI | **C** | [M15 architecture](specs/2026-07-19-m15-maui-agent-design.md), [platform matrix](specs/2026-07-19-m15-maui-platform-matrix.md) | Windows-only logical agent on MAUI 10.0.80; native and device backends deferred |

## MCP discovery and attachment

These tools run in `XamlMcp.Server`, not in a framework UI service.

| Tool or feature | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| `list-apps` | **S** | **S** | **P** | **C** | MAUI support is Windows desktop only |
| `attach` | **S** | **S** | **P** | **C** | Exact-match protocol version and per-agent capability result |
| token authentication | **S** | **S** | **P** | **C** | Shared desktop hosting on Windows; device credentials are deferred |
| desktop named-pipe transport | **S** | **S** | **P** | **C** | MAUI Windows only; Android/Apple transports are M19–M21 |

## Inspection and mutation tools

| Tool or capability | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| `tree` | **S** | **S** | **P** | **C** | MAUI accepts logical scope only and never returns native `PlatformView` nodes |
| `search` by type/name/text | **S** | **S** | **P** | **C** | MAUI search is logical-only |
| `search.styleClass` | **S** | **U** | **U** | **U** | Avalonia framework extension |
| `search.pseudoClass` | **S** | **U** | **U** | **U** | Avalonia framework extension |
| `ancestors` | **S** | **S** | **P** | **C** | MAUI ancestors use logical parents |
| `props` | **S** | **S** | **P** | **C** | MAUI inventory is limited to public static `BindableProperty` fields |
| `set-prop` | **S** | **S** | **P** | **C** | MAUI supports bounded scalar/geometry/color kinds and clear; complex writes are rejected |
| `styles` | **C** | **C** | **P** | **U** | MAUI visual states are not reinterpreted as styles |
| `resources` | **S** | **S** | **P** | **C** | MAUI reads nearest-first element and application dictionaries |
| `pseudo-class` | **S** | **U** | **U** | **U** | Visual states are not reinterpreted as pseudo-classes |
| `screenshot` | **S** | **C** | **P** | **U** | MAUI native rendering is outside the M15 logical slice |
| `input` routed/synthetic | **S** | **C** | **U** | **U** | MAUI input requires a future native backend |
| `input-raw` | **C** | **U** | **U** | **U** | No MAUI raw-input claim |
| `action` | **C** | **C** | **P** | **C** | MAUI enables only the `command` verb |
| `action.command` | **C** | **C** | **P** | **C** | Public command-slot discovery; node and `CanExecute` dependent |
| `assets` | **S** | **S** | **P** | **U** | No MAUI asset enumeration in M15 |
| `open-asset` | **S** | **S** | **P** | **U** | No MAUI asset identifiers in M15 |
| mutation digest (`observe`) | **S** | **S** | **P** | **U** | MAUI observation is deferred |
| scoped observed snapshot | **S** | **S** | **P** | **U** | MAUI mutators do not return observed snapshots |
| optional pixel hash | **S** | **C** | **P** | **U** | Depends on a future screenshot backend |

For planned WinUI support, `tree` is visual-only (`tree.logical=false`), property inventory is
explicitly incomplete (`props.complete=false`), styles and screenshots are degraded, assets come
from approved unpackaged roots, observation is a bounded sample, and actions are provider/verb
dependent. Global OS input and visual-state aliases are not substituted for disabled tools.

For MAUI, every **C** entry above means the Windows logical layer only. Android, iOS, and Mac
Catalyst remain planned in M19–M21 and advertise nothing today.

## Action pattern matrix

`props.patterns` must contain exactly the verbs accepted by `action`. A framework-level **S** or
**C** still depends on the target node exposing the required provider.

| Action verb | Avalonia | WPF | WinUI | MAUI | Notes (Avalonia column carries M12 ledger evidence) |
|---|---:|---:|---:|---:|---|
| `invoke` | **C** | **C** | **P** | **U** | Provider-dependent; M13 verifies a WPF Button provider |
| `toggle` | **C** | **C** | **P** | **U** | Provider-dependent; M13 verifies a WPF CheckBox provider |
| `value` | **C** | **C** | **P** | **U** | Read-only or absent providers return typed errors |
| `rangeValue` | **C** | **C** | **P** | **U** | Numeric conversion uses protocol rules and provider bounds |
| `expand` / `collapse` | **C** | **C** | **P** | **U** | Provider-dependent; representative WPF Expander coverage ships |
| `select` | **C** | **C** | **P** | **U** | Provider-dependent; item peers determine availability |
| `addToSelection` / `removeFromSelection` | **C** | **C** | **P** | **U** | Selection-container rules determine availability |
| `scroll` | **C** | **C** | **P** | **U** | Percent/no-scroll semantics map through each framework's provider |
| `command` | **C** | **C** | **P** | **C** | MAUI supports public `ICommand` slots only |

Avalonia's representative tool coverage shipped before M12. M12 provided the exhaustive
control × interaction evidence ([findings ledger](specs/2026-07-19-control-matrix-findings.md)):
every applicable cell passes or is a documented typed gap, and two silent no-op bugs were fixed
(stale-scene pointer hit-testing; `scroll` on `ItemsControlAutomationPeer`-backed nodes).
M13 provides representative WPF coverage. M16 provides the exhaustive WPF control × interaction
evidence ([findings ledger](specs/2026-07-19-wpf-control-matrix-findings.md)): provider/state
variants either produce a durable effect or an asserted typed gap, including content elements,
popup roots, routed input, recycling identity, DataGrid wrappers, and rich-document boundaries.

## Observation detail

| Observation feature | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| structural add/remove diff | **S** | **S** | **P** | **U** | Paths, not snapshot ids, identify digest nodes |
| property-change diff | **S** | **S** | **P** | **U** | Watched property set is framework-specific |
| transient window/popup journal | **S** | **S** | **P** | **U** | WPF journals Window and Popup lifecycle changes during observation |
| settle-window attribution | **S** | **S** | **P** | **U** | Deferred for MAUI's platform run loops |
| render-change hash | **S** | **C** | **P** | **U** | Capability follows screenshot fidelity |

## Windows Driver tools

The Driver is an opt-in Windows server component enabled with `--enable-driver`. It is not an
in-process agent capability and does not appear in `CapabilitiesDto`.

| Tool | Avalonia on Windows | WPF | WinUI | MAUI on Windows | Non-Windows |
|---|---:|---:|---:|---:|---:|
| `dialog-wait` | **S** | **S** | **P** | **U** | **U** |
| `dialog-act` | **S** | **S** | **P** | **U** | **U** |
| `window-list` | **S** | **S** | **P** | **U** | **U** |
| `window-act` | **S** | **S** | **P** | **U** | **U** |

M13 re-verified all four tools against a live WPF process, including baseline/delta matching,
window activation/move/resize, native-dialog cancellation, and stale refs after close.

## Known framework constraints

| Framework | Constraint recorded by current design |
|---|---|
| Avalonia | 11.3.x/12.x compatibility shim; some styles/raw-input behavior capability-gated. Tree responses are wire-depth-bounded; bare-name `Text` writes need `owner` once TextSearch loads; virtualized-container node identity is snapshot-scoped, not item-scoped; password-box `Text` reads back clear (by design — the pipe is a privileged dev surface) |
| WPF | Modern .NET only; one supported UI dispatcher; no pseudo/style classes; styles degraded; asset enumeration convention-based. Routed input does not claim physical/global gesture state; rich text automation has no protocol value verb; virtualized node identity is snapshot-scoped; DataGrid action support follows resolvable row/cell item peers |
| WinUI | M17 planned, not shipped; self-contained unpackaged x64; one DispatcherQueue; explicit windows; visual tree only; property/styles/screenshot degraded; input and pseudo/style classes unsupported; XAML Islands excluded |
| MAUI | Windows only; MAUI 10.0.80; logical nodes only; public bindable-property inventory incomplete; command actions only; native nodes, styles, screenshots, input, assets, observation, and device transports unsupported |

## Update rules

1. Add a row whenever a public MCP tool, agent RPC, capability flag, action verb, or Driver tool
   ships or enters an approved roadmap milestone.
2. Mark a feature **S** only after its required live gate passes. Unit tests and paper mappings do
   not promote support.
3. Use **C** when support depends on runtime capability, platform, node provider, or documented
   degraded fidelity.
4. Keep planned and investigative entries as **P** or **I** until their implementation milestone
   closes.
5. Update this matrix in the same closeout change that updates the roadmap and user documentation.
6. When the matrix and an attached agent differ, the agent's capability response governs that
   process; file a documentation correction for the matrix.
