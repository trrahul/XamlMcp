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
| WinUI 3 | **S** | [M14 ledger](specs/2026-07-19-m14-winui-contract-ledger.md), [architecture](specs/2026-07-19-m14-winui-agent-design.md), [M17 implementation](plans/M17-winui-agent.md) | Self-contained unpackaged Windows desktop; explicit windows on one DispatcherQueue |
| .NET MAUI | **C** | [M15 architecture](specs/2026-07-19-m15-maui-agent-design.md), [platform matrix](specs/2026-07-19-m15-maui-platform-matrix.md) | Windows-only logical agent on MAUI 10.0.80; native and device backends deferred |

## MCP discovery and attachment

These tools run in `XamlMcp.Server`, not in a framework UI service.

| Tool or feature | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| `list-apps` | **S** | **S** | **S** | **C** | MAUI support is Windows desktop only |
| `attach` | **S** | **S** | **S** | **C** | Exact-match protocol version and per-agent capability result |
| token authentication | **S** | **S** | **S** | **C** | Shared desktop hosting on Windows; device credentials are deferred |
| desktop named-pipe transport | **S** | **S** | **S** | **C** | MAUI Windows only; Android/Apple transports are M19–M21 |

## Inspection and mutation tools

| Tool or capability | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| `tree` | **S** | **S** | **S** | **C** | WinUI is visual-only; MAUI accepts logical scope only |
| `search` by type/name/text | **S** | **S** | **S** | **C** | MAUI search is logical-only |
| `search.styleClass` | **S** | **U** | **U** | **U** | Avalonia framework extension |
| `search.pseudoClass` | **S** | **U** | **U** | **U** | Avalonia framework extension |
| `ancestors` | **S** | **S** | **S** | **C** | MAUI ancestors use logical parents |
| `props` | **S** | **S** | **C** | **C** | WinUI and MAUI inventories are explicitly incomplete |
| `set-prop` | **S** | **S** | **C** | **C** | Catalog/type-bounded writes; unsupported shapes return typed errors |
| `styles` | **C** | **C** | **C** | **U** | WinUI/WPF styles are deliberately degraded |
| `resources` | **S** | **S** | **S** | **C** | MAUI reads nearest-first element and application dictionaries |
| `pseudo-class` | **S** | **U** | **U** | **U** | Visual states are not reinterpreted as pseudo-classes |
| `screenshot` | **S** | **C** | **C** | **U** | WinUI/WPF rendering has documented native/airspace limits |
| `input` | **S** | **C** | **C** | **U** | WinUI accepts only `mechanism=raw`; routed injection remains unsupported |
| `input-raw` | **C** | **U** | **C** | **U** | WinUI is foreground- and exact-window-dependent; no MAUI raw-input claim |
| `action` | **C** | **C** | **C** | **C** | Provider/verb dependent; MAUI enables only `command` |
| `action.command` | **C** | **C** | **C** | **C** | Public command-slot discovery; node and `CanExecute` dependent |
| `assets` | **S** | **S** | **S** | **U** | WinUI uses contained unpackaged roots; MAUI has no inventory |
| `open-asset` | **S** | **S** | **S** | **U** | Identifiers are framework-specific and opaque |
| mutation digest (`observe`) | **S** | **S** | **C** | **U** | WinUI observation is bounded and sampled; MAUI is deferred |
| scoped observed snapshot | **S** | **S** | **C** | **U** | A returned snapshot invalidates earlier refs |
| optional pixel hash | **S** | **C** | **C** | **U** | Follows each framework's screenshot fidelity |

For shipped WinUI support, `tree` is visual-only (`tree.logical=false`), property inventory is
explicitly incomplete (`props.complete=false`), styles and screenshots are degraded, assets come
from approved unpackaged roots, observation is a bounded sample, and actions select public control
APIs or automation providers per verb and target. Protocol v1 does not report that mechanism in
`ActionResult`. WinUI raw input uses guarded global `SendInput`: the foreground root and pointer
destination root must equal the registered owning HWND, and explicit keyboard targets must accept
focus. The foreground/z-order checks and injection are not one atomic OS operation, so a residual
race remains appropriate only for this authenticated development surface. Visual-state aliases are
not substituted for disabled tools.

For MAUI, every **C** entry above means the Windows logical layer only. Android, iOS, and Mac
Catalyst remain planned in M19–M21 and advertise nothing today.

## Action pattern matrix

`props.patterns` must contain exactly the verbs accepted by `action`. A framework-level **S** or
**C** still depends on the target node exposing the required provider.

| Action verb | Avalonia | WPF | WinUI | MAUI | Notes (Avalonia column carries M12 ledger evidence) |
|---|---:|---:|---:|---:|---|
| `invoke` | **C** | **C** | **C** | **U** | Provider-dependent |
| `toggle` | **C** | **C** | **C** | **U** | Provider-dependent |
| `value` | **C** | **C** | **C** | **U** | Read-only or absent providers return typed errors |
| `rangeValue` | **C** | **C** | **C** | **U** | Numeric conversion uses protocol rules and provider bounds |
| `expand` / `collapse` | **C** | **C** | **C** | **U** | Provider-dependent |
| `select` | **C** | **C** | **C** | **U** | Provider-dependent; item peers determine availability |
| `addToSelection` / `removeFromSelection` | **C** | **C** | **C** | **U** | Selection-container rules determine availability |
| `scroll` | **C** | **C** | **C** | **U** | Percent/no-scroll semantics map through each provider |
| `command` | **C** | **C** | **C** | **C** | Public `ICommand` slots only |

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
| structural add/remove diff | **S** | **S** | **C** | **U** | Paths, not snapshot ids, identify digest nodes |
| property-change diff | **S** | **S** | **C** | **U** | Watched property set is framework-specific |
| transient window/popup journal | **S** | **S** | **C** | **U** | Framework window/popup lifecycle changes are journaled |
| settle-window attribution | **S** | **S** | **C** | **U** | WinUI is a bounded sampled settle cycle |
| render-change hash | **S** | **C** | **C** | **U** | Capability follows screenshot fidelity |

WPF and WinUI observation share two sampling limits: a popup that opens and closes entirely between
watch-discovery points can be absent from the transient journal, and a pure position change can
produce an empty digest because fingerprints record size but not absolute screen position.

## Windows Driver tools

The Driver is an opt-in Windows server component enabled with `--enable-driver`. It is not an
in-process agent capability and does not appear in `CapabilitiesDto`.

| Tool | Avalonia on Windows | WPF | WinUI | MAUI on Windows | Non-Windows |
|---|---:|---:|---:|---:|---:|
| `dialog-wait` | **S** | **S** | **S** | **U** | **U** |
| `dialog-act` | **S** | **S** | **S** | **U** | **U** |
| `window-list` | **S** | **S** | **S** | **U** | **U** |
| `window-act` | **S** | **S** | **S** | **U** | **U** |

M13 re-verified all four tools against WPF. M17 re-verifies the WinUI window and native-dialog
choreography, including baseline/delta matching, cancellation, and stale refs after close.

## Known framework constraints

| Framework | Constraint recorded by current design |
|---|---|
| Avalonia | 11.3.x/12.x compatibility shim; some styles/raw-input behavior capability-gated. Tree responses are wire-depth-bounded; bare-name `Text` writes need `owner` once TextSearch loads; virtualized-container node identity is snapshot-scoped, not item-scoped; password-box `Text` reads back clear (by design — the pipe is a privileged dev surface) |
| WPF | Modern .NET only; one supported UI dispatcher; no pseudo/style classes; styles degraded; asset enumeration convention-based. Routed input does not claim physical/global gesture state; rich text automation has no protocol value verb; virtualized node identity is snapshot-scoped; DataGrid action support follows resolvable row/cell item peers |
| WinUI | Windows App SDK 2.3.1; self-contained unpackaged x64; Windows 10 1809 floor; one DispatcherQueue; explicit windows; visual tree only; property/styles/screenshot degraded; raw input is exact-window foreground-dependent while routed input remains unsupported; pseudo/style classes unsupported; XAML Islands excluded |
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
