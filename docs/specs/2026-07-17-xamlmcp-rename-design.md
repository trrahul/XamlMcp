# XamlMcp rename & multi-framework direction — design

> **Historical scope notice (draft 2026-07-19):** Amendment A3 in the main design supersedes this
> document's WPF milestone number and permanent WinUI/MAUI non-goal. M10 now owns WPF contract and
> architecture design, M13 owns WPF implementation, and M14/M15 investigate WinUI/MAUI.

Status: approved in brainstorming 2026-07-17; reviewed by Codex (findings folded in below).
This spec is the change-control vehicle for the rename: M5.5's first commit amends the
[main design doc](2026-07-11-avalonia-ai-inspector-design.md) per the governance rule
(design doc first, then plan, then code); until then the main design doc's names remain
authoritative for in-flight M5 work.

## Decision

The project becomes **XamlMcp** — an MCP-based AI inspection toolkit for XAML UI
frameworks. Avalonia is the reference implementation and ships first (M5–M9 unchanged in
content and order); a WPF agent follows as M10. WinUI and MAUI are explicitly out of
scope; the only obligation toward them is that Protocol and Server assume no specific
framework.

| Now | Becomes | Notes |
|---|---|---|
| repo `AvaloniaAiInspector` | `XamlMcp` | local dir rename is a manual post-M5.5 step |
| `AvaloniaAiInspector.Protocol` | `XamlMcp.Protocol` | net8.0, zero deps — unchanged TFM |
| `AvaloniaAiInspector.Agent` | `XamlMcp.Avalonia` | net8.0 |
| `AvaloniaAiInspector.Mcp` | `XamlMcp.Server` | net10.0, packaged as a .NET global tool |
| — (M10) | `XamlMcp.Wpf` | net8.0-windows |

Package descriptions and the README state the supported matrix plainly: **Avalonia
today, WPF planned, WinUI/MAUI not planned** — no generic "all XAML frameworks" claims
(Codex #10). The package descriptions land in M5.5 commit 3 (they are semantic copy, not
mechanical rename); the README is an M9 deliverable and carries the same wording.

## Scope decisions

- **WPF runtimes: modern .NET only.** `XamlMcp.Wpf` targets `net8.0-windows` or later.
  .NET Framework 4.8 WPF is an explicit non-goal, recorded here so Protocol never needs
  a netstandard2.0 retarget (Codex #4).
- **Server distribution: .NET global tool.** `XamlMcp.Server` sets `PackAsTool` with
  tool command `xamlmcp`. Install `dotnet tool install -g XamlMcp.Server`; MCP client
  config is `"command": "xamlmcp"`. Requires the .NET 10 runtime — acceptable, since
  the audience builds .NET apps. Self-contained binaries may be added later without
  changing this channel. M9's clean-install gate extends to installing the tool and
  wiring it into a real MCP client, not just adding the agent package to an app
  (Codex #5).
- **Name control is a go/no-go gate.** All four IDs are unclaimed on nuget.org as of
  2026-07-17 (404 from the official index). Claiming them by empty placeholder packages
  is prohibited by nuget.org policy, and prefix reservation cannot realistically be
  granted to an account with no published packages — so the mitigation is to **publish
  substantive `0.x-preview` versions of `XamlMcp.Protocol` and `XamlMcp.Avalonia` at
  M5.5 close** (they are functional by then), which claims the IDs, and request
  **prefix reservation for `XamlMcp.*`** immediately after. If any ID is lost before
  then, the fallback root **`XamlMcpKit`** substitutes for `XamlMcp` across the entire
  identifier manifest below (repo, packages, namespaces, env vars, discovery dir, pipe
  prefix, tool command) — same table, one token swapped (Codex #6, re-review HIGH/NIT).

## Protocol-neutrality audit (M5.5, Codex #1)

The claim that the protocol is already framework-neutral was **false**. Verified
Avalonia leakage in `src/AvaloniaAiInspector.Protocol`:

- `CapabilitiesDto.AvaloniaVersion` and `DiscoveryInstanceDto.AvaloniaVersion`
  (`CapabilitiesDto.cs:7,30`) → replaced by `FrameworkId` (`"avalonia"`, later `"wpf"`)
  plus `FrameworkVersion`.
- `SearchRequest.StyleClass` / `.PseudoClass` (the search predicates in `TreeDtos.cs`)
  and the `KeyProps["classes"]` entry in tree output (`TreeService.cs` — the actual wire
  leak of Avalonia's class list; there is no `TreeNodeDto.StyleClass` property) → remain,
  reclassified as **framework extensions**: predicates/keys a framework may not support,
  mirrored by capability flags `search.styleClass` and `search.pseudoClass` in the
  `Tools` dictionary (a framework without the concept omits the `classes` key entirely)
  (alongside the existing `pseudo-class` tool flag). A search request using a predicate
  whose flag is false fails with a typed `unsupported-capability` error (new
  `InspectorErrorCode` member). WPF has neither style classes nor pseudo-classes
  (VisualStateManager is the closest analogue; mapping deferred to the M10 spec).
  *Considered and rejected* (re-review HIGH): moving these into a namespaced extension
  envelope — the MCP server is a pass-through that never interprets these fields, the
  optional-field-plus-capability pattern is LSP precedent, and an envelope adds contract
  complexity for a two-framework product.
- Discovery directory `%LOCALAPPDATA%/AvaloniaAiInspector/instances/` and env vars
  `AVALONIA_AI_INSPECTOR` / `AVALONIA_AI_INSPECTOR_DIR` (`AttachExtensions.cs`,
  `DiscoveryFile.cs`) → `%LOCALAPPDATA%/XamlMcp/instances/`, `XAML_MCP=1`,
  `XAML_MCP_DIR`. The discovery schema is shared across frameworks; each agent reports
  its own `FrameworkId`.

M5.5 includes a full audit classifying **every RPC and DTO field** as *common* /
*capability-gated* / *framework extension*, recorded in the WPF contract-spike findings
doc and incorporated by reference as a normative appendix of the main design doc's
amendment. The audit's correctness check is the spike itself.

## WPF contract spike (paper-only, inside M5.5, Codex #2)

Before the protocol hardens further, produce a written mapping of every RPC, DTO field,
discovery field, and capability flag onto WPF facilities (visual/logical tree,
DependencyProperty + `DependencyPropertyHelper.GetValueSource`, triggers/VSM,
`RenderTargetBitmap`, UIAutomation). Output: a findings doc in `docs/specs/`, in the
established verified-facts format. Exit criterion: **no common-classified contract
member lacks a WPF implementation path**; anything that fails moves to capability-gated
or framework-extension. No WPF code is written. Known asymmetries going in: no headless
test platform (hidden-HWND STA harness, Windows-only CI), no pseudo/style classes, no
ref/lib split (no Compat shim needed).

A paper mapping proves conceptual fit, not implementation feasibility (re-review HIGH).
That residual risk is accepted deliberately instead of building a WPF vertical spike
before 1.0, because the protocol is **provisional, not frozen** — see the versioning
section: both ends ship from this repo, so M10 may still bump `ProtocolVersion` if the
spike's mapping turns out wrong in practice. The protocol is declared stable only after
the WPF agent validates it.

## Protocol & discovery versioning (M5.5, Codex #3)

`ProductVersion` identifies an implementation, not the wire contract. The pipe protocol
is an **internal contract**: agents and the MCP server ship from this repo and are
released together, so **exact-match lockstep versioning is intentional** (re-review
MEDIUM) — no cross-version compatibility matrix. The pipe is not a public API; the
compatibility surfaces users see are the NuGet package APIs and the MCP tool surface.
M5.5 adds:

- `ProtocolVersion` (integer, starts at 1) in `CapabilitiesDto` — the pipe JSON-RPC
  contract version, bumped only on breaking contract changes. The MCP server refuses
  agents with a different value via a typed error whose message names both versions and
  says which side to update (actionable diagnostic, not a bare mismatch). **Division of
  labor:** M5.5 ships the field plus `ProtocolInfo.DescribeMismatch` (the check and the
  message, unit-tested); M8 — the milestone that builds the server — wires it into the
  handshake and adds the boundary-level rejection test to its exit gate. Unknown JSON
  fields are ignored on read (STJ default, now stated as a guarantee); additive fields
  and new capability-gated tools do not bump the version.
- `SchemaVersion` (integer, starts at 1) in the discovery file. Because a version field
  inside a DTO cannot guard that DTO's own deserialization (re-review MEDIUM), reading
  is two-stage: probe the JSON as a `JsonDocument`, read `SchemaVersion`, then map to
  `DiscoveryInstanceDto` and validate required fields. M5.5 ships this as
  `DiscoveryReader` (string → DTO-or-null) plus `DiscoveryCatalog` (directory
  enumeration that skips **and deletes** unknown-version/malformed files), both in
  `XamlMcp.Protocol` and unit-tested against a temp directory. M8's `list-apps`
  consumes the catalog and adds the pid-reuse/dead-pid pruning it already owns.

## Roadmap changes

Two new rows (scope additions get their own milestone, never a silent widening):

- **M5.5 — Rename to XamlMcp + protocol neutrality** (after M5 gates, before M6),
  landing as **three green commits** (Codex #8, re-review MEDIUM):
  1. *Design amendment*: main design doc amended (names, neutrality classification,
     versioning, server distribution), roadmap rows added, WPF contract spike findings
     doc committed. No code.
  2. *Pure mechanical rename*: solution, projects, directories, namespaces, package
     IDs, and every public identifier per the manifest below. No semantic changes;
     compiles and passes tests on both Avalonia lines with **unchanged test counts**.
  3. *Neutrality & versioning implementation*: `FrameworkId`/`FrameworkVersion`,
     `ProtocolVersion`/`SchemaVersion` with the behaviors above, capability flags and
     the `unsupported-capability` error, plus the semantic packaging metadata
     (`PackAsTool`/tool command `xamlmcp`, supported-matrix package descriptions) —
     with their new tests.
  Milestone close: publish the `0.x-preview` packages and file the prefix-reservation
  request (name-control gate above). Completed plans `docs/plans/M1–M5` are
  **historical records — not rewritten**; each gets a one-line header notice that names
  changed at M5.5 (Codex #9). CLAUDE.md, the roadmap, and all future plans use the new
  names.
- **M10 — WPF agent** (after M9): `XamlMcp.Wpf` (net8.0-windows) speaking the existing
  protocol, spec written against the M5.5 contract-spike findings when M9 closes.

M6–M9 content and gates are otherwise untouched, except the two named extensions: M8/M9
inherit the new names, and M9's install gate covers the `xamlmcp` tool.

## Identifier manifest (Codex #7)

The M5.5 plan carries the authoritative old→new table; categories it must cover, with
the decisions already made:

| Identifier | Old | New |
|---|---|---|
| Attach entry point | `AttachAiInspector()` | `AttachXamlMcp()` |
| Gating env var | `AVALONIA_AI_INSPECTOR=1` | `XAML_MCP=1` |
| Discovery dir override | `AVALONIA_AI_INSPECTOR_DIR` | `XAML_MCP_DIR` |
| Discovery dir | `%LOCALAPPDATA%/AvaloniaAiInspector/instances/` | `%LOCALAPPDATA%/XamlMcp/instances/` |
| Capabilities `Product` | `AvaloniaAiInspector` | `XamlMcp.Avalonia` |
| Pipe name | `avalonia-ai-inspector.<pid>` | `xamlmcp.<pid>` |
| Tool command | — | `xamlmcp` |
| Namespaces / assemblies / test assemblies / packages | `AvaloniaAiInspector.*` | `XamlMcp.*` per the table above |

Exit check: a repo-wide search proves old identifiers survive only in historical plan
docs, the git history, and this spec.

## Testing

- Commit 2 (pure rename): full suite green on Avalonia 11.3.x and 12.x — no new tests,
  no skipped tests, same counts as before the rename.
- Commit 3 (neutrality/versioning): existing capability/discovery tests updated for
  `FrameworkId`/`ProtocolVersion`/`SchemaVersion`; new tests for the
  `ProtocolInfo.DescribeMismatch` check (null on match; actionable message naming both
  versions and the side to update), `DiscoveryReader` guards (unknown/missing/wrong-type
  `SchemaVersion`, malformed JSON, incomplete current-schema content → null),
  `DiscoveryCatalog` skip-and-delete over a temp directory, an unknown-extra-JSON-field
  acceptance test, and search tests asserting the `unsupported-capability` error when a
  predicate's flag is forced off. The handshake-boundary rejection test is an M8 exit
  criterion (that milestone builds the server).
- Contract spike is paper-only — its "test" is the exit criterion above.

## Explicit non-goals

- .NET Framework WPF support (ever, absent a future design revision).
- WinUI 3 / MAUI agents.
- Any abstraction layer inside the agents "for reuse" — the protocol is the abstraction.
- Compatibility aliases for renamed identifiers — nothing has shipped; old names die.
