# Framework feature and tool matrix

This living document tracks shipped, planned, and investigated XamlMcp support by framework. It is
the support source of truth for users and milestone reviewers. A paper mapping never counts as
shipped support.

## Status legend

| Code | Meaning |
|---|---|
| **S** | Shipped and verified through the framework's required live gate |
| **C** | Shipped, but capability-gated, degraded, platform-limited, or node-dependent |
| **R** | Implemented release candidate; a required live or physical-device gate remains open |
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
| .NET MAUI | **C** | [M15 architecture](specs/2026-07-19-m15-maui-agent-design.md), [M19 design](specs/2026-07-19-m19-maui-multiplatform-backbone-design.md), [emulator evidence](evidence/m19/android-emulator.md), [package evidence](evidence/m19/fresh-consumers.md) | Shipped Windows logical agent plus an Android API 26+ **R** candidate; Android physical-device release gate pending |

## MCP discovery and attachment

These tools run in `XamlMcp.Server`, not in a framework UI service.

| Tool or feature | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| `list-apps` | **S** | **S** | **S** | **C** | Windows discovery plus explicitly configured Android packages/devices |
| `attach` | **S** | **S** | **S** | **C** | Opaque instance id on both platforms; PID remains Windows-only compatibility |
| token authentication | **S** | **S** | **S** | **C** | Per-launch token on Windows named pipes and Android loopback streams |
| desktop named-pipe transport | **S** | **S** | **S** | **C** | MAUI Windows only |
| Android ADB-forwarded loopback transport | **—** | **—** | **—** | **R** | Debuggable package, private descriptor, lazy owned forward; API 26+; physical gate pending |

## Inspection and mutation tools

| Tool or capability | Avalonia | WPF | WinUI | MAUI | Notes |
|---|---:|---:|---:|---:|---|
| `tree` | **S** | **S** | **S** | **C** | WinUI is visual-only; MAUI accepts logical scope only |
| `search` by type/name/text | **S** | **S** | **S** | **C** | MAUI search is logical-only |
| `search.styleClass` | **S** | **U** | **U** | **C** | MAUI reads public `StyleClass` values |
| `search.pseudoClass` | **S** | **U** | **U** | **U** | Avalonia framework extension |
| `ancestors` | **S** | **S** | **S** | **C** | MAUI ancestors use logical parents |
| `props` | **S** | **S** | **C** | **C** | WinUI and MAUI inventories are explicitly incomplete |
| `set-prop` | **S** | **S** | **C** | **C** | Catalog/type-bounded writes; unsupported shapes return typed errors |
| `styles` | **C** | **C** | **C** | **C** | WinUI/WPF/MAUI styles are deliberately degraded |
| `resources` | **S** | **S** | **S** | **C** | MAUI reads nearest-first element and application dictionaries |
| `pseudo-class` | **S** | **U** | **U** | **U** | Visual states are not reinterpreted as pseudo-classes |
| `screenshot` | **S** | **C** | **C** | **C** | WinUI/WPF have native/airspace limits; MAUI uses WinUI rendering or Android PixelCopy/Canvas fallback |
| `input` | **S** | **C** | **C** | **C** | WinUI accepts raw input only; MAUI uses Windows raw input or Android routed input |
| `input-routed` | **S** | **C** | **U** | **R** | Android-only MAUI mechanism; emulator-verified, physical gate pending |
| `input-raw` | **C** | **U** | **C** | **C** | WinUI and MAUI Windows require the exact foreground destination; Android rejects raw input |
| `action` | **C** | **C** | **C** | **C** | Provider/verb/platform dependent |
| `action.command` | **C** | **C** | **C** | **C** | Public command-slot discovery; node and `CanExecute` dependent |
| `assets` | **S** | **S** | **S** | **C** | MAUI inventory comes from the generated `MauiAsset` manifest |
| `open-asset` | **S** | **S** | **S** | **C** | Identifiers are framework-specific and opaque |
| mutation digest (`observe`) | **S** | **S** | **C** | **C** | MAUI combines bounded logical fingerprints and platform journals |
| scoped observed snapshot | **S** | **S** | **C** | **C** | A returned snapshot invalidates earlier refs |
| optional pixel hash | **S** | **C** | **C** | **C** | Follows each framework's screenshot fidelity |

For shipped WinUI support, `tree` is visual-only (`tree.logical=false`), property inventory is
explicitly incomplete (`props.complete=false`), styles and screenshots are degraded, assets come
from approved unpackaged roots, observation is a bounded sample, and actions select public control
APIs or automation providers per verb and target. Protocol v1 does not report that mechanism in
`ActionResult`. WinUI raw input uses guarded global `SendInput`: the foreground root and pointer
destination root must equal the registered owning HWND, and explicit keyboard targets must accept
focus. The foreground/z-order checks and injection are not one atomic OS operation, so a residual
race remains appropriate only for this authenticated development surface. Visual-state aliases are
not substituted for disabled tools.

For MAUI, **C** records the shipped Windows logical/platform backend. Android-specific support is
an **R** release candidate: it is emulator-verified but still awaits M19's physical-device gate.
Rows shared by both backends retain **C** because Windows supplies the shipped path; their notes do
not promote Android independently. iOS and Mac Catalyst remain planned in M20–M21 and advertise
nothing.

## Action pattern matrix

`props.patterns` must contain exactly the verbs accepted by `action`. A framework-level **S** or
**C** still depends on the target node exposing the required provider.

| Action verb | Avalonia | WPF | WinUI | MAUI | Notes (Avalonia column carries M12 ledger evidence) |
|---|---:|---:|---:|---:|---|
| `invoke` | **C** | **C** | **C** | **C** | MAUI Windows provider-dependent; Android does not map generic click because it has no verifiable node-local postcondition |
| `toggle` | **C** | **C** | **C** | **C** | MAUI Windows provider-dependent; Android does not reinterpret click-only nodes as toggle/invoke |
| `value` | **C** | **C** | **C** | **C** | Read-only or absent providers return typed errors |
| `rangeValue` | **C** | **C** | **C** | **C** | Numeric conversion uses protocol rules and provider bounds |
| `expand` / `collapse` | **C** | **C** | **C** | **C** | Provider-dependent |
| `select` | **C** | **C** | **C** | **C** | Provider-dependent; item peers determine availability |
| `addToSelection` / `removeFromSelection` | **C** | **C** | **C** | **C** | Selection-container rules determine availability |
| `scroll` | **C** | **C** | **C** | **C** | MAUI Windows maps absolute percentages; Android directional accessibility scrolling cannot satisfy that contract and is unsupported |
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
| structural add/remove diff | **S** | **S** | **C** | **C** | Paths, not snapshot ids, identify digest nodes |
| property-change diff | **S** | **S** | **C** | **C** | Watched property set is framework-specific |
| transient window/popup journal | **S** | **S** | **C** | **C** | Framework window/popup lifecycle changes are journaled |
| settle-window attribution | **S** | **S** | **C** | **C** | WinUI and MAUI use bounded sampled settle cycles |
| render-change hash | **S** | **C** | **C** | **C** | Capability follows screenshot fidelity |

WPF and WinUI observation share two sampling limits: a popup that opens and closes entirely between
watch-discovery points can be absent from the transient journal, and a pure position change can
produce an empty digest because fingerprints record size but not absolute screen position.

## Windows Driver tools

The Driver is an opt-in Windows server component enabled with `--enable-driver`. It is not an
in-process agent capability and does not appear in `CapabilitiesDto`.

| Tool | Avalonia on Windows | WPF | WinUI | MAUI on Windows | Non-Windows |
|---|---:|---:|---:|---:|---:|
| `dialog-wait` | **S** | **S** | **S** | **S** | **U** |
| `dialog-act` | **S** | **S** | **S** | **S** | **U** |
| `window-list` | **S** | **S** | **S** | **S** | **U** |
| `window-act` | **S** | **S** | **S** | **S** | **U** |

M13 re-verified all four tools against WPF. M17 re-verifies the WinUI window and native-dialog
choreography, including baseline/delta matching, cancellation, and stale refs after close. M19
verifies the same local-process Driver boundary for MAUI Windows; Android instances never enable
Driver tools.

## Known framework constraints

| Framework | Constraint recorded by current design |
|---|---|
| Avalonia | 11.3.x/12.x compatibility shim; some styles/raw-input behavior capability-gated. Tree responses are wire-depth-bounded; bare-name `Text` writes need `owner` once TextSearch loads; virtualized-container node identity is snapshot-scoped, not item-scoped; password-box `Text` reads back clear (by design — the pipe is a privileged dev surface) |
| WPF | Modern .NET only; one supported UI dispatcher; no pseudo/style classes; styles degraded; asset enumeration convention-based. Routed input does not claim physical/global gesture state; rich text automation has no protocol value verb; virtualized node identity is snapshot-scoped; DataGrid action support follows resolvable row/cell item peers |
| WinUI | Windows App SDK 2.3.1; self-contained unpackaged x64; Windows 10 1809 floor; one DispatcherQueue; explicit windows; visual tree only; property/styles/screenshot degraded; raw input is exact-window foreground-dependent while routed input remains unsupported; pseudo/style classes unsupported; XAML Islands excluded |
| MAUI | MAUI 10.0.80; logical nodes only; public bindable-property inventory incomplete; styles degraded; Windows raw input vs Android routed input; actions depend on platform providers; native nodes and pseudo-classes unsupported; Android API 26+ with debuggable ADB attach; physical-device gate pending; Apple targets unsupported |

## Update rules

1. Add a row whenever a public MCP tool, agent RPC, capability flag, action verb, or Driver tool
   ships or enters an approved roadmap milestone.
2. Mark a feature **S** only after its required live gate passes. Unit tests and paper mappings do
   not promote support.
3. Use **C** when shipped support depends on runtime capability, platform, node provider, or documented
   degraded fidelity.
4. Use **R** only for implemented behavior whose required release gate is still open.
5. Keep planned and investigative entries as **P** or **I** until their implementation milestone
   closes.
6. Update this matrix in the same closeout change that updates the roadmap and user documentation.
7. When the matrix and an attached agent differ, the agent's capability response governs that
   process; file a documentation correction for the matrix.
