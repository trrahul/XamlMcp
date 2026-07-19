# M10 — WPF contract validation and architecture design

- **Date:** 2026-07-19
- **Status:** completed evidence; closeout review pending
- **Execution:** inline, documentation only

## 1. Decision

M10 validates the complete XamlMcp UI contract against WPF and writes the design for the
production WPF agent. It also performs a shallow WinUI and MAUI sanity check to catch obvious
framework leaks before implementation. M10 changes documentation only. M13 implements the WPF
agent and decides whether the provisional protocol can become stable for desktop in-process
agents.

The milestone split keeps paper decisions separate from code:

- **M10:** WPF contract validation and architecture design.
- **M13:** WPF implementation and desktop in-process protocol stabilization.
- **M14:** WinUI investigation and design.
- **M15:** cross-platform MAUI investigation and design.
- **M16:** WPF control-interaction matrix.

M11 keeps its completed driver scope. M12 keeps its Avalonia control-interaction scope.

## 2. Context

The 2026-07-17 WPF contract spike mapped the contract that existed after M5.5. Later milestones
added assets, interaction-effect observation, MCP descriptions, and driver-aware workflows. The
spike therefore no longer covers the complete product despite its original completeness claim.

The current contract also contains framework-specific language:

- asset DTO comments and MCP descriptions require `avares://` URIs;
- `InputRequest.Key` describes an Avalonia `Key` enum member;
- some server descriptions assume Avalonia classes and pseudo-classes;
- the authoritative design names WinUI and MAUI as permanent non-goals.

M10 closes these documentation gaps before a second agent copies or depends on them.

## 3. Goals

M10 must:

1. classify every current RPC, DTO field, capability flag, typed error, and MCP description;
2. map every WPF-supported member to a concrete public implementation path;
3. identify WPF fidelity differences and encode them as capabilities or degraded results;
4. define the narrow shared desktop-hosting boundary;
5. define the WPF package, service, lifecycle, error, and test architecture for M13;
6. decide whether M13 must bump `ProtocolVersion` before WPF code starts;
7. scan WinUI and logical MAUI for obvious contradictions in any proposed contract correction;
8. amend project scope so WinUI and MAUI become planned investigation milestones.

## 4. Non-goals

M10 does not:

- create or modify production projects;
- extract hosting code;
- implement WPF, WinUI, or MAUI services;
- write an M13 implementation plan;
- run a WPF production package gate;
- freeze the protocol;
- design WinUI or MAUI in detail;
- design MAUI device discovery or transport.

Disposable research snippets may verify API claims, but no snippet becomes product code in M10.

## 5. Contract ledger

M10 creates a ledger with one row for every public contract member. The scope includes agent RPCs,
MCP-local discovery and attachment, opt-in Driver tools, Driver contract DTOs and errors, capability
flags, and MCP descriptions. Each row records:

| Field | Meaning |
|---|---|
| Contract member | RPC, DTO field, capability, error, or MCP description |
| Current semantics | Behavior implemented by Avalonia and Server |
| WPF path | Concrete WPF type/member or an explicit absence |
| Classification | common, capability-gated, or framework extension |
| Fidelity | full, degraded, or unsupported |
| Contract action | retain, clarify, add capability, add field, or break |
| Evidence | source path, API documentation, or executable research result |
| M13 verification | unit, STA integration, live pipe, MCP, or package gate |

The ledger may group mechanically identical DTO fields, but it may not omit a field because its
containing RPC has already been classified.

### 5.1 Classification rules

- **Common:** each framework can preserve the observable semantics.
- **Capability-gated:** the feature is useful but absent or lower-fidelity on a framework.
- **Framework extension:** the concept belongs to one framework and other agents reject it with
  `unsupported-capability`.

A similar name does not prove common semantics. WPF visual states, for example, do not implement
Avalonia pseudo-classes.

### 5.2 Known contract corrections

M10 starts with these decisions:

- Asset requests use an opaque, agent-issued asset identifier that must round-trip unchanged from
  `assets` to `open-asset`. Avalonia continues to return `avares://` URIs and WPF returns pack URIs;
  future agents need not invent a URI scheme when their native asset API uses logical names. MCP
  descriptions stop prescribing a scheme. The existing DTO field remains named `Uri` for v1 wire
  compatibility.
- `InputRequest.Key` uses a protocol vocabulary. Each agent maps that vocabulary to framework key
  values and rejects unknown or unavailable keys explicitly.
- Style results preserve `Degraded`. WPF may support the `styles` method while returning degraded
  cascade information.
- Resource results describe lookup scope and precedence without naming Avalonia types.
- WPF reports `search.styleClass`, `search.pseudoClass`, and `pseudo-class` as false.
- M10 adds no `visual-state` tool. A later cross-framework feature design may add one.
- Capability advertisement and request routing remain single-sourced.
- Disabled capabilities fail before framework service code runs.

### 5.3 Protocol version decision

M10 must make one definite recommendation:

- retain version 1 when neutral wording, additive fields, and capability behavior preserve every
  existing request and response; or
- require version 2 when a field shape or observable meaning must change incompatibly.

M13 applies the recommendation to Protocol, Server, and Avalonia in one lockstep change. If live
WPF implementation disproves the recommendation, M13 amends this design before changing code.

The normalized `InputRequest.Key` vocabulary is the item most likely to require version 2. M10
may retain version 1 only if the new vocabulary includes every Avalonia key name accepted today
and preserves each name's meaning. Any removed, renamed, or reinterpreted accepted key requires a
version bump. The ledger therefore resolves key vocabulary before other wording-only corrections.

### 5.4 MCP-local and Driver surface

`list-apps` and `attach` do not map to framework UI services, but they are part of the shipping MCP
contract. The ledger classifies their discovery fields, capability output, errors, and descriptions
and assigns WPF live checks in M13.

The M11 Driver tools also sit outside the in-process agent RPC surface:

- `dialog-wait`;
- `dialog-act`;
- `window-list`;
- `window-act`.

The Driver uses Win32 and UI Automation against the attached process, so its intended
classification is framework-agnostic Windows desktop infrastructure. M10 must verify this boundary
instead of inferring WPF compatibility from the Avalonia implementation. The ledger covers Driver
registration through `--enable-driver`, every public Driver request/result field, typed Driver
error slug, and MCP description. M13 proves the classification with one WPF window-management
sequence and one native-dialog choreography against `WpfSampleApp`.

## 6. Expected WPF capability map

M10 verifies, refines, and records this starting map:

| Capability | Expected WPF behavior |
|---|---|
| `tree`, `search`, `ancestors` | supported |
| `search.styleClass`, `search.pseudoClass` | unsupported |
| `props`, `set-prop` | supported through dependency properties |
| `styles` | supported with degraded cascade detail |
| `resources` | supported |
| `pseudo-class` | unsupported |
| `screenshot` | supported through WPF rendering |
| `input` | supported after routed-input live proof |
| `input-raw` | advertised only after raw-input live proof |
| `action`, `action.command` | supported through automation providers and commands |
| `assets`, `open-asset` | provisionally supported through convention-based pack-resource enumeration |
| `observe` | supported through WPF fingerprints and top-level journaling |

An unproven mechanism defaults to false. M13 may enable it only with a live test.

WPF exposes public APIs to open known pack URIs but no public API to enumerate all pack resources.
The expected `assets` implementation reads the compiler-generated `*.g.resources` manifest through
`ResourceManager`. The ledger marks this path as convention-based and requires executable proof
against a fresh SDK-style WPF package. If that proof fails, WPF advertises both asset tools false.

Driver availability does not belong in `CapabilitiesDto`; the server controls it through
`--enable-driver`. M10 records Driver tools in a separate server/driver section of the ledger.

## 7. Shallow WinUI and MAUI sanity check

M10 does not duplicate M14 or M15. It checks only whether an M10 correction creates an obvious
future contradiction.

The check covers:

- visual-tree and logical-tree identity;
- property naming and value representation;
- asset identifier and URI schemes;
- resource lookup terminology;
- input key names;
- capability-gated framework extensions;
- separation of UI RPC semantics from desktop discovery and named pipes.

For WinUI, each check cites a plausible public Windows App SDK path or marks the item for M14.
For MAUI, each check starts at `IVisualTreeElement`, bindable properties, resources, commands,
handlers, and `PlatformView`. Platform-native parity and device transport belong to M15.

This check can reject an M10 contract correction. It cannot approve a WinUI or MAUI agent design.

## 8. Shared desktop-hosting boundary

M10 specifies `XamlMcp.Agent.Hosting` as a `net8.0` package referenced by Avalonia and WPF.
It owns only:

- named-pipe creation and connection lifecycle;
- framing and request limits;
- token generation and authentication;
- discovery-file write, refresh, and cleanup;
- process metadata;
- framework-neutral post-authentication dispatch.

The host consumes an endpoint with two operations:

- build current capabilities;
- handle an authenticated JSON-RPC request.

Hosting references Protocol and no UI framework. Framework packages retain dispatchers, node
registries, roots, UI services, observation, and capability composition. M10 rejects a generic
`IXamlElement`, property adapter, renderer adapter, or universal agent core.

The package is a desktop implementation, not a promise that MAUI devices will use named pipes.

## 9. M13 architecture output

M10 approves a complete M13 design covering:

- `Application.AttachXamlMcp()` as a debug-only WPF extension;
- idempotent startup and best-effort shutdown;
- serialized WPF dispatcher execution with abort and outcome semantics;
- weak, snapshot-scoped node identity;
- windows and popup presentation roots;
- visual and logical traversal;
- dependency properties, styles, resources, screenshots, input, actions, assets, and observation;
- WPF-specific typed-error mapping;
- hidden-HWND STA tests, live host tests, MCP tests, and package installation.

The companion M13 design document holds these details.

## 10. Evidence rules

Every API claim cites one of these sources, in priority order:

1. current official API documentation;
2. the pinned open-source WPF source checkout;
3. a minimal executable research test;
4. framework source for WinUI or MAUI sanity checks.

Paper similarity is insufficient for dispatcher cancellation, popup enumeration, raw input,
automation-provider actions, rendering, or pack-resource enumeration. M10 assigns each of these
claims a live M13 verification gate.

## 11. Error policy

M10 preserves the existing typed-error model:

- invalid syntax or values return `invalid-query`;
- stale node references return `stale-snapshot`;
- unavailable advertised concepts return `unsupported-capability`;
- queued work aborted before execution returns `app-unresponsive`;
- timed-out work that may have started returns `outcome-indeterminate`;
- bounded outputs return `too-large` before unbounded allocation.

The ledger must name any WPF exception translated into one of these errors. Unmapped framework
exceptions never become part of the wire contract.

## 12. Deliverables

M10 produced:

1. this approved milestone design;
2. the completed [contract ledger](2026-07-19-m10-contract-ledger.md);
3. Amendment A3 in the authoritative design;
4. the detailed [M13 WPF design](2026-07-19-m13-wpf-agent-design.md);
5. the [M14 WinUI investigation charter](2026-07-19-m14-winui-investigation-design.md);
6. the [M15 MAUI investigation charter](2026-07-19-m15-maui-investigation-design.md);
7. roadmap scope changes;
8. the initial [framework feature matrix](../framework-feature-matrix.md);
9. the [version-1 protocol recommendation](2026-07-19-m10-protocol-recommendation.md).

## 13. Exit criteria

M10 closes when:

- the ledger covers every current contract member;
- every WPF row has a concrete path, degradation rule, or unsupported classification;
- assets and observation receive full WPF mappings;
- MCP-local discovery/attach and all four Driver tools have classifications and M13 live checks;
- the shallow WinUI and MAUI checks find no obvious contradiction;
- the hosting boundary contains no UI abstraction;
- the protocol-version recommendation is explicit;
- the M13 design is implementation-ready, and the M14/M15 charters bound their research questions,
  evidence rules, deliverables, and exit gates;
- the documentation contains no placeholders or contradictory milestone ownership;
- reviewers approve the document set.

Protocol stability remains provisional at M10 close. M13 may stabilize the contract for the
desktop in-process agent model. M14 or M15 may still require a new version for WinUI or MAUI.
