# M10 protocol-version recommendation

- **Date:** 2026-07-19
- **Recommendation:** retain `ProtocolVersion` 1 at M13 start
- **Stability scope:** provisional through M13; then desktop in-process agents only if every M13
  live/package gate passes
- **Evidence:** [M10 contract ledger](2026-07-19-m10-contract-ledger.md)

## 1. Decision

M13 should implement the WPF agent without bumping `ProtocolVersion`. The M10 corrections preserve
every request accepted by the Avalonia agent and every response shape consumed by the MCP server.
They are wording clarifications, framework capability choices, or semantic widening that retains
the current Avalonia behavior.

This is not an unconditional protocol freeze. Version 1 may become stable at M13 exit only for the
desktop in-process agent model proved by Avalonia and WPF. M14 or M15 may recommend version 2 when
WinUI or MAUI cannot preserve a version-1 semantic—especially logical/native node identity,
multiple dispatcher/run-loop observation, or device transport boundaries.

## 2. Compatibility test

Version 1 is retained because all approved changes pass the repository's compatibility rule:

| Change | Category | Why version 1 remains compatible |
|---|---|---|
| Remove Avalonia names from DTO comments and MCP descriptions | Wording-only | Serialized names, shapes, defaults, and accepted inputs do not change |
| WPF `FrameworkId`, version, and capability values | Existing extension points | These fields and the Boolean `Tools` map already describe per-agent behavior |
| WPF class/pseudo-class flags false | Existing capability behavior | The fields/tools already require capability checks and `unsupported-capability` |
| WPF styles degraded | Existing result behavior | `StylesResult.Degraded` and `DegradationReason` already carry this distinction |
| WPF property-source normalization | Framework implementation detail | `Priority` is already a string; M13 documents a stable normalized category mapping without removing an Avalonia value |
| Asset identifier wording | Semantic widening | Current `avares://` values remain valid; WPF uses pack URIs; later agents may return another opaque identifier. The v1 `Uri` field name and round-trip behavior remain unchanged |
| WPF assets conditional | Existing capability behavior | Both tools are false if convention-based enumeration fails its package proof |
| WPF routed/raw input split | Existing capability behavior | `Mechanism` and `input-raw` already distinguish paths; unproved raw input stays false |
| Driver on WPF | Server-local compatibility proof | Driver tools and DTOs sit outside the agent protocol and `CapabilitiesDto` |
| Desktop hosting extraction | Internal architecture | Pipe framing, authentication, discovery schema, and JSON-RPC envelopes remain byte-compatible |

No approved M10 change adds a required request field, removes a response field, renumbers an error,
changes a JSON property name, or changes the exact-match version handshake.

## 3. `InputRequest.Key` result

This was the highest-risk decision because the shipping parser accepts a framework enum vocabulary,
not a small documented subset.

The source inventory found:

- Avalonia 11.3.x accepts 223 named `Key` members;
- Avalonia 12.x accepts the same 223 names;
- WPF defines 202 names, all of which are present in Avalonia;
- WPF adds no name absent from Avalonia;
- 21 Avalonia names have no WPF `Key` member.

Therefore the version-1 protocol vocabulary is all 223 names already accepted by Avalonia,
case-insensitively and with their current meanings. M13 must not replace it with the 202-name
intersection.

WPF behavior is:

1. map each of the 202 common names to the same-named `System.Windows.Input.Key`;
2. return `unsupported-capability` for one of the 21 defined vocabulary names unavailable on WPF;
3. return `invalid-query` for a name outside the 223-name vocabulary;
4. continue rejecting numeric strings and undefined values;
5. preserve `control`/`ctrl`, `shift`, `alt`, and `meta` modifier tokens independently of key names.

This preserves all existing Avalonia calls. Removing, renaming, or reinterpreting any of the 223
names would instead require version 2.

## 4. Asset result

The common semantic is not “absolute framework-native URI.” The WinUI/MAUI sanity check showed that
future frameworks may expose logical package identifiers rather than a natural absolute URI.

Version 1 keeps these fields:

- `AssetsResult.Assets: IReadOnlyList<string>`;
- `OpenAssetRequest.Uri: string`;
- `OpenAssetResult.Uri: string`.

Their clarified rule is: `assets` emits opaque agent-issued identifiers; `open-asset` accepts an
identifier from that list; the result echoes it unchanged. Avalonia continues to use `avares://`.
WPF uses absolute pack URIs only if its `*.g.resources` enumeration proof passes. Arbitrary local
files and remote URLs remain forbidden.

The property name `Uri` is historical but harmless. Renaming it would break v1 for no behavioral
benefit, so M13 changes comments and MCP descriptions only.

## 5. Property and value result

The DTO shapes remain general enough for WPF:

- owner type + property name identifies dependency properties;
- `ValueDto` already separates kind, text, framework type name, summary, and truncation;
- WPF `Thickness`, `Rect`, and `Point` fit the existing value kinds;
- bindings, templates, control references, collections, and complex objects remain bounded
  read-only summaries;
- `ValueKind.Unset` maps to WPF `ClearValue` without changing wire meaning;
- `PropertyInfoDto.Priority` remains a normalized string category.

M13 removes Avalonia-specific XML comments and defines the WPF mapping for Default, Inherited,
Style, StyleTrigger, Local, and modifier categories. It does not claim that Avalonia and WPF expose
identical internal precedence detail.

## 6. Stability boundary

At M13 exit, “stable” means:

- Avalonia 11.3.x, Avalonia 12.x, and WPF use exact-match version 1;
- the MCP server remains the only protocol client shipped by this repository;
- the agent runs in the inspected desktop process;
- one supported UI dispatcher defines node identity and observation ordering per process;
- discovery and transport use the shared desktop named-pipe host;
- capability flags and typed errors express framework fidelity differences.

It does not mean that version 1 is proven for WinUI, MAUI logical/native dual layers, multiple UI
threads/run loops, physical devices, or a non-pipe transport. A later exact-match bump remains cheap
while both wire ends and the sole client ship together from this repository.

## 7. Atomic M13 actions

M13 applies the decision in one lockstep change across these file families:

1. `XamlMcp.Protocol`: neutral comments for values, properties, resources, keys, and assets; no DTO
   or numeric-version change.
2. `XamlMcp.Server`: neutral MCP descriptions; capability-aware wording; no request/response shape
   change.
3. `XamlMcp.Avalonia`: preserve all current v1 behavior and both Avalonia-line gates after hosting
   migration.
4. `XamlMcp.Agent.Hosting`: extract transport/auth/discovery/dispatch without changing framing,
   discovery schema, or authentication behavior.
5. `XamlMcp.Wpf`: implement the ledger mappings, use the 223-name key vocabulary, and single-source
   capability advertisement with request routing.
6. Tests and samples: assert protocol version 1 on Avalonia and WPF, schema snapshots, wrong-version
   rejection, both Avalonia lines, WPF live/MCP/package gates, and Driver choreography.

If implementation needs a required field, changes node-reference meaning outside the approved
single-dispatcher scope, narrows accepted Avalonia keys, or cannot express a common behavior through
existing capabilities/degradation fields, M13 must amend the design and bump Protocol, Server, and
both agents atomically before shipping WPF.

## 8. Conditions for a later version

M14 or M15 should recommend a later version only for a concrete incompatibility, such as:

- node ids need a required logical/native layer discriminator;
- the existing visual/logical scope values cannot identify the inspected tree honestly;
- one settle-window digest cannot preserve observation meaning across required run loops;
- an existing field must be reinterpreted rather than capability-gated;
- a currently accepted input key must change meaning;
- a required device identity/transport concept leaks into an existing UI request/response shape.

New optional capabilities, additive result fields that old readers safely ignore, new asset
identifier values, or framework-specific unsupported behavior do not by themselves force a bump.

## 9. Recommendation summary

Retain version 1 at M13 start. Treat the contract as WPF-validated on paper, not stable, until M13
passes its live and package gates. At M13 close, stabilize version 1 only for desktop in-process
agents. Keep the exact-match mechanism and explicitly allow M14/M15 to choose version 2 when their
evidence exposes a real incompatible assumption.
