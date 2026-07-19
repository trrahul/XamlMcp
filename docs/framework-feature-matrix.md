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
| WPF on modern .NET | **P** | [M10 ledger](specs/2026-07-19-m10-contract-ledger.md), [v1 recommendation](specs/2026-07-19-m10-protocol-recommendation.md), [M13 implementation](specs/2026-07-19-m13-wpf-agent-design.md), M16 control matrix | Windows desktop, one supported WPF UI dispatcher per process |
| WinUI 3 | **P** | [M14 ledger](specs/2026-07-19-m14-winui-contract-ledger.md), [architecture](specs/2026-07-19-m14-winui-agent-design.md), M17 | Self-contained unpackaged Windows desktop; explicit windows on one DispatcherQueue |
| .NET MAUI | **I** | [M15 investigation](specs/2026-07-19-m15-maui-investigation-design.md) | Logical-tree-first; platform backends and device transport selected by M15 |

## MCP discovery and attachment

These tools run in `XamlMcp.Server`, not in a framework UI service.

| Tool or feature | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| `list-apps` | **S** | **P** | **P** | **I** | Desktop discovery files ship today; MAUI device discovery belongs to M15 |
| `attach` | **S** | **P** | **P** | **I** | Exact-match protocol version and per-agent capability result |
| token authentication | **S** | **P** | **P** | **I** | M13 shares desktop hosting; M15 designs device credentials |
| desktop named-pipe transport | **S** | **P** | **P** | **I** | Applicable to desktop MAUI only; mobile transport remains under investigation |

## Inspection and mutation tools

| Tool or capability | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| `tree` | **C** | **P** | **P** | **I** | M12: a bare call on a visual tree nested past JSON `MaxDepth` 64 (reachable by ordinary TreeView expansion) fails as an untyped error, session intact — pinned live; bounded-depth fix tracked to M13. Scope with `depth`/`maxNodes`, or use `search`. MAUI must distinguish logical and native nodes |
| `search` by type/name/text | **S** | **P** | **P** | **I** | Framework-neutral candidate predicates |
| `search.styleClass` | **S** | **U** | **U** | **I** | Avalonia framework extension |
| `search.pseudoClass` | **S** | **U** | **U** | **I** | Avalonia framework extension |
| `ancestors` | **S** | **P** | **P** | **I** | Uses the node layer selected by the framework |
| `props` | **S** | **P** | **P** | **I** | Property source fidelity varies by property system |
| `set-prop` | **S** | **P** | **P** | **I** | Read-only and codec limits remain typed errors. M12: bare `Text` is permanently ambiguous once any TextSearch consumer (ComboBox, AutoCompleteBox) loads — always pass `owner` for `Text` |
| `styles` | **C** | **P** | **P** | **I** | Avalonia is shim-capability-gated; WPF plans a degraded cascade result |
| `resources` | **S** | **P** | **P** | **I** | Lookup scope and precedence are framework-specific implementations |
| `pseudo-class` | **S** | **U** | **U** | **I** | Visual states are not reinterpreted as pseudo-classes |
| `screenshot` | **S** | **P** | **P** | **I** | Renderer, DPI, airspace, and device limits vary |
| `input` routed/synthetic | **S** | **P** | **U** | **I** | Synthetic attribution does not claim physical-input equivalence. M12: pointer kinds flush the composited scene before hit-testing (500 ms best-effort bound), so a `settleMs:0` mutation → click sequence aims at the fresh scene; node identity on virtualized containers stays snapshot-scoped — re-`search` before clicking recycled list items |
| `input-raw` | **C** | **P** | **U** | **I** | WPF advertises true only after its raw-pipeline live proof; otherwise **U** |
| `action` | **C** | **P** | **P** | **I** | Availability is node/provider-dependent |
| `action.command` | **C** | **P** | **P** | **I** | Availability is node/command-slot-dependent |
| `assets` | **S** | **P** | **P** | **I** | M13 promotes WPF to **S** only if the `*.g.resources` proof passes; otherwise **U** |
| `open-asset` | **S** | **P** | **P** | **I** | Same WPF proof/failure state as `assets`; identifier must come from `assets`; arbitrary file/remote reads forbidden |
| mutation digest (`observe`) | **S** | **P** | **P** | **I** | MAUI may require a different multi-run-loop observation model |
| scoped observed snapshot | **S** | **P** | **P** | **I** | New snapshot invalidates earlier node refs in the current contract |
| optional pixel hash | **S** | **P** | **P** | **I** | Depends on the framework screenshot path |

For planned WinUI support, `tree` is visual-only (`tree.logical=false`), property inventory is
explicitly incomplete (`props.complete=false`), styles and screenshots are degraded, assets come
from approved unpackaged roots, observation is a bounded sample, and actions are provider/verb
dependent. Global OS input and visual-state aliases are not substituted for disabled tools.

## Action pattern matrix

`props.patterns` must contain exactly the verbs accepted by `action`. A framework-level **S** or
**P** still depends on the target node exposing the required provider.

| Action verb | Avalonia | WPF | WinUI | MAUI | Notes (Avalonia column carries M12 ledger evidence) |
|---|---:|---:|---:|---:|---|
| `invoke` | **C** | **P** | **P** | **I** | Provider-dependent. MenuItem is provider-less on both lines (menus are driven by routed clicks; a top-level press toggles its submenu) |
| `toggle` | **C** | **P** | **P** | **I** | Provider-dependent. Verified incl. ToggleSwitch and the three-state CheckBox cycle (`False→True→indeterminate→False`) |
| `value` | **C** | **P** | **P** | **I** | Read-only providers return typed errors. DatePicker/TimePicker peers are value-only (their popups open via routed clicks, not `expand`) |
| `rangeValue` | **C** | **P** | **P** | **I** | Numeric conversion uses protocol rules. NumericUpDown gains its peer only on 12.x (11.3.x: typed gap; `set-prop Value` is the path) |
| `expand` / `collapse` | **C** | **P** | **P** | **I** | Provider-dependent. Expander and ComboBox verified; TreeViewItem lacks the provider on both lines (`set-prop IsExpanded` is the path); AutoCompleteBox gains its peer only on 12.x |
| `select` | **C** | **P** | **P** | **I** | Provider-dependent. Item peers (ListBoxItem, ComboBoxItem, TabItem) verified; TreeViewItem gains selection providers only on 12.x (`set-prop IsSelected` on 11.3.x) |
| `addToSelection` / `removeFromSelection` | **C** | **P** | **P** | **I** | Multi-select verified live on a `SelectionMode=Multiple` ListBox |
| `scroll` | **C** | **P** | **P** | **I** | Percent/no-scroll semantics must map honestly. ScrollViewer verified; ItemsControl-backed peers carry a dead upstream provider, so `props` omits `scroll` there and dispatch stays a typed error — `input` wheel is the working alternative |
| `command` | **C** | **P** | **P** | **I** | Public command-slot discovery only |

Avalonia's representative tool coverage shipped before M12. M12 provided the exhaustive
control × interaction evidence ([findings ledger](specs/2026-07-19-control-matrix-findings.md)):
every applicable cell passes or is a documented typed gap, and two silent no-op bugs were fixed
(stale-scene pointer hit-testing; `scroll` on `ItemsControlAutomationPeer`-backed nodes).
M13 will provide representative WPF coverage; M16 will provide the WPF control × interaction
matrix.

## Observation detail

| Observation feature | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| structural add/remove diff | **S** | **P** | **P** | **I** | Paths, not snapshot ids, identify digest nodes |
| property-change diff | **S** | **P** | **P** | **I** | Watched property set is framework-specific |
| transient window/popup journal | **S** | **P** | **P** | **I** | Must catch open-and-close within one settle window |
| settle-window attribution | **S** | **P** | **P** | **I** | M15 must test whether one settle model fits multiple run loops |
| render-change hash | **S** | **P** | **P** | **I** | Capability follows screenshot fidelity |

## Windows Driver tools

The Driver is an opt-in Windows server component enabled with `--enable-driver`. It is not an
in-process agent capability and does not appear in `CapabilitiesDto`.

| Tool | Avalonia on Windows | WPF | WinUI | MAUI on Windows | Non-Windows |
|---|---:|---:|---:|---:|---:|
| `dialog-wait` | **S** | **P** | **P** | **I** | **U** |
| `dialog-act` | **S** | **P** | **P** | **I** | **U** |
| `window-list` | **S** | **P** | **P** | **I** | **U** |
| `window-act` | **S** | **P** | **P** | **I** | **U** |

M13 must re-verify all four tools against `WpfSampleApp`; similar Win32/UIA mechanisms do not count
as compatibility evidence.

## Known framework constraints

| Framework | Constraint recorded by current design |
|---|---|
| Avalonia | 11.3.x/12.x compatibility shim; some styles/raw-input behavior capability-gated. M12 additions: bare `tree` degrades untyped past visual-tree depth 64 (M13 fix tracked); bare-name `Text` writes need `owner` once TextSearch loads; virtualized-container node identity is snapshot-scoped, not item-scoped; password-box `Text` reads back clear (by design — the pipe is a privileged dev surface) |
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
