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
| WPF on modern .NET | **S** | [M10 ledger](specs/2026-07-19-m10-contract-ledger.md), [v1 recommendation](specs/2026-07-19-m10-protocol-recommendation.md), [M13 implementation](specs/2026-07-19-m13-wpf-agent-design.md), M16 control matrix | Windows desktop, one supported WPF UI dispatcher per process |
| WinUI 3 | **P** | [M14 ledger](specs/2026-07-19-m14-winui-contract-ledger.md), [architecture](specs/2026-07-19-m14-winui-agent-design.md), M17 | Self-contained unpackaged Windows desktop; explicit windows on one DispatcherQueue |
| .NET MAUI | **I** | [M15 investigation](specs/2026-07-19-m15-maui-investigation-design.md) | Logical-tree-first; platform backends and device transport selected by M15 |

## MCP discovery and attachment

These tools run in `XamlMcp.Server`, not in a framework UI service.

| Tool or feature | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| `list-apps` | **S** | **S** | **P** | **I** | Desktop discovery files ship today; MAUI device discovery belongs to M15 |
| `attach` | **S** | **S** | **P** | **I** | Exact-match protocol version and per-agent capability result |
| token authentication | **S** | **S** | **P** | **I** | Shared desktop hosting; M15 designs device credentials |
| desktop named-pipe transport | **S** | **S** | **P** | **I** | Applicable to desktop MAUI only; mobile transport remains under investigation |

## Inspection and mutation tools

| Tool or capability | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| `tree` | **S** | **S** | **P** | **I** | M13 sets a wire-safe default/maximum depth of 24; larger requests return typed `invalid-query`. Scope further with `depth`/`maxNodes`, or use `search`. MAUI must distinguish logical and native nodes |
| `search` by type/name/text | **S** | **S** | **P** | **I** | Framework-neutral candidate predicates |
| `search.styleClass` | **S** | **U** | **U** | **I** | Avalonia framework extension |
| `search.pseudoClass` | **S** | **U** | **U** | **I** | Avalonia framework extension |
| `ancestors` | **S** | **S** | **P** | **I** | Uses the node layer selected by the framework |
| `props` | **S** | **S** | **P** | **I** | Property source fidelity varies by property system |
| `set-prop` | **S** | **S** | **P** | **I** | Read-only and codec limits remain typed errors. Avalonia: pass `owner` for `Text` after a TextSearch consumer loads |
| `styles` | **C** | **C** | **P** | **I** | Avalonia is shim-capability-gated; WPF always reports a degraded declared-style/value-source view |
| `resources` | **S** | **S** | **P** | **I** | Lookup scope and precedence are framework-specific implementations |
| `pseudo-class` | **S** | **U** | **U** | **I** | Visual states are not reinterpreted as pseudo-classes |
| `screenshot` | **S** | **C** | **P** | **I** | WPF software rendering excludes separate popups, native child HWNDs, and GPU/airspace content |
| `input` routed/synthetic | **S** | **C** | **U** | **I** | Synthetic attribution does not claim physical-input equivalence; WPF rejects non-empty modifiers and cannot reproduce global focus/capture state |
| `input-raw` | **C** | **U** | **U** | **I** | WPF's public `InputManager.ProcessInput` proof failed the required target/state/order matrix |
| `action` | **C** | **C** | **P** | **I** | Availability is node/provider-dependent |
| `action.command` | **C** | **C** | **P** | **I** | Availability is node/command-slot-dependent |
| `assets` | **S** | **S** | **P** | **I** | WPF `*.g.resources` enumeration and package round-trip passed; copied `Content` is not enumerated |
| `open-asset` | **S** | **S** | **P** | **I** | Identifier must come from `assets`; arbitrary file and remote reads are forbidden |
| mutation digest (`observe`) | **S** | **S** | **P** | **I** | MAUI may require a different multi-run-loop observation model |
| scoped observed snapshot | **S** | **S** | **P** | **I** | New snapshot invalidates earlier node refs in the current contract |
| optional pixel hash | **S** | **C** | **P** | **I** | Depends on the framework screenshot path and its rendering limits |

For planned WinUI support, `tree` is visual-only (`tree.logical=false`), property inventory is
explicitly incomplete (`props.complete=false`), styles and screenshots are degraded, assets come
from approved unpackaged roots, observation is a bounded sample, and actions are provider/verb
dependent. Global OS input and visual-state aliases are not substituted for disabled tools.

## Action pattern matrix

`props.patterns` must contain exactly the verbs accepted by `action`. A framework-level **S** or
**C** still depends on the target node exposing the required provider.

| Action verb | Avalonia | WPF | WinUI | MAUI | Notes (Avalonia column carries M12 ledger evidence) |
|---|---:|---:|---:|---:|---|
| `invoke` | **C** | **C** | **P** | **I** | Provider-dependent; M13 verifies a WPF Button provider |
| `toggle` | **C** | **C** | **P** | **I** | Provider-dependent; M13 verifies a WPF CheckBox provider |
| `value` | **C** | **C** | **P** | **I** | Read-only or absent providers return typed errors |
| `rangeValue` | **C** | **C** | **P** | **I** | Numeric conversion uses protocol rules and provider bounds |
| `expand` / `collapse` | **C** | **C** | **P** | **I** | Provider-dependent; representative WPF Expander coverage ships |
| `select` | **C** | **C** | **P** | **I** | Provider-dependent; item peers determine availability |
| `addToSelection` / `removeFromSelection` | **C** | **C** | **P** | **I** | Selection-container rules determine availability |
| `scroll` | **C** | **C** | **P** | **I** | Percent/no-scroll semantics map through each framework's provider |
| `command` | **C** | **C** | **P** | **I** | Public command-slot discovery only |

Avalonia's representative tool coverage shipped before M12. M12 provided the exhaustive
control × interaction evidence ([findings ledger](specs/2026-07-19-control-matrix-findings.md)):
every applicable cell passes or is a documented typed gap, and two silent no-op bugs were fixed
(stale-scene pointer hit-testing; `scroll` on `ItemsControlAutomationPeer`-backed nodes).
M13 provides representative WPF coverage; M16 will provide the WPF control × interaction
matrix.

## Observation detail

| Observation feature | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| structural add/remove diff | **S** | **S** | **P** | **I** | Paths, not snapshot ids, identify digest nodes |
| property-change diff | **S** | **S** | **P** | **I** | Watched property set is framework-specific |
| transient window/popup journal | **S** | **S** | **P** | **I** | WPF journals Window and Popup lifecycle changes during observation |
| settle-window attribution | **S** | **S** | **P** | **I** | M15 must test whether one settle model fits multiple run loops |
| render-change hash | **S** | **C** | **P** | **I** | Capability follows screenshot fidelity |

## Windows Driver tools

The Driver is an opt-in Windows server component enabled with `--enable-driver`. It is not an
in-process agent capability and does not appear in `CapabilitiesDto`.

| Tool | Avalonia on Windows | WPF | WinUI | MAUI on Windows | Non-Windows |
|---|---:|---:|---:|---:|---:|
| `dialog-wait` | **S** | **S** | **P** | **I** | **U** |
| `dialog-act` | **S** | **S** | **P** | **I** | **U** |
| `window-list` | **S** | **S** | **P** | **I** | **U** |
| `window-act` | **S** | **S** | **P** | **I** | **U** |

M13 re-verified all four tools against a live WPF process, including baseline/delta matching,
window activation/move/resize, native-dialog cancellation, and stale refs after close.

## Known framework constraints

| Framework | Constraint recorded by current design |
|---|---|
| Avalonia | 11.3.x/12.x compatibility shim; some styles/raw-input behavior capability-gated. Tree responses are wire-depth-bounded; bare-name `Text` writes need `owner` once TextSearch loads; virtualized-container node identity is snapshot-scoped, not item-scoped; password-box `Text` reads back clear (by design — the pipe is a privileged dev surface) |
| WPF | Modern .NET only; one supported UI dispatcher; no pseudo/style classes; styles degraded; asset enumeration convention-based |
| WinUI | M17 planned, not shipped; self-contained unpackaged x64; one DispatcherQueue; explicit windows; visual tree only; property/styles/screenshot degraded; input and pseudo/style classes unsupported; XAML Islands excluded |
| MAUI | No support commitment until M15 closes; logical/native identity and device transport unresolved by design |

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
