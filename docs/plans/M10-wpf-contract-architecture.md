# M10 — WPF Contract Validation and Architecture Design — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this
> plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Complete the post-M9 contract ledger against WPF, run bounded WinUI/MAUI contradiction
checks, make the protocol-version recommendation, and close the documentation-only M10 milestone.

**Architecture:** Inventory the shipping contract from source, then classify each member as common,
capability-gated, or framework extension. WPF receives concrete source/API evidence and an M13 live
gate; WinUI and MAUI receive only the shallow checks defined by M10. No production project changes.

**Tech Stack:** Markdown, PowerShell/`rg`, current official WPF/Windows App SDK/.NET MAUI
documentation through Context7, pinned `_reference/wpf`, existing Protocol/Server/Driver source.

## Global Constraints

- M10 changes documentation only. Do not modify `src/`, `tests/`, `samples/`, solution files, or
  project files.
- Preserve the concurrent M12 changes in
  `tests/XamlMcp.Tests/EndToEnd/LiveControlMatrixTests.cs` and
  `docs/specs/2026-07-19-control-matrix-findings.md`.
- The ledger covers agent RPCs, every Protocol DTO field, capability flags, typed errors, MCP-local
  `list-apps`/`attach`, all MCP descriptions, and all four M11 Driver tools/contracts/errors.
- WPF evidence order: current official docs, pinned `_reference/wpf`, executable scratch proof.
- WinUI/MAUI work is a contradiction scan, not M14/M15 implementation design.
- Paper similarity never counts as shipped support; every planned WPF behavior names an M13 live
  or package gate.
- Protocol stability at M13 is scoped to desktop in-process agents. M14/M15 may require a later
  exact-match version.
- Commit only M10-owned documentation. No AI attribution or trailers in commits.

## File Structure

- Create: `docs/specs/2026-07-19-m10-contract-ledger.md` — complete source-derived ledger, WPF
  classifications, future-framework sanity results, and evidence index.
- Create: `docs/specs/2026-07-19-m10-protocol-recommendation.md` — explicit v1/v2 recommendation,
  normalized key decision, compatibility argument, and M13 actions.
- Modify: `docs/specs/2026-07-19-m10-wpf-contract-and-architecture-design.md` — status and completed
  deliverable links.
- Modify: `docs/specs/2026-07-17-wpf-contract-spike.md` — close the old spike's coverage caveat by
  linking the completed ledger.
- Modify: `docs/specs/2026-07-11-avalonia-ai-inspector-design.md` — final A3 status and M10 result.
- Modify: `docs/framework-feature-matrix.md` — evidence links and final M10 planned/unsupported
  classifications; no WPF feature becomes shipped.
- Modify: `docs/roadmap.md` — `plan written`, then `in progress`, then closeout `done (2026-07-19)`.
- Modify: this plan — checkbox and review-disposition tracking.

---

### Task 1 [inline]: Commit the M10 plan and establish the inventory

**Files:** Create this plan; modify `docs/roadmap.md`.

**Interfaces produced:** the authoritative task checklist and exact source inventory consumed by
Tasks 2–6.

- [x] **Step 1: Mark the roadmap plan written**

Change only the M10 status cell to:

```markdown
plan written (2026-07-19)
```

- [x] **Step 2: Verify the plan contains no placeholders and does not overlap M12**

Run:

```powershell
$markers = @('T' + 'BD', 'T' + 'ODO', 'FIX' + 'ME', 'X' + 'XX', '\?{3}')
Select-String -Path docs/plans/M10-wpf-contract-architecture.md -Pattern $markers
git diff --check -- docs/plans/M10-wpf-contract-architecture.md docs/roadmap.md
git status --short
```

Expected: `Select-String` has no matches; diff check exits 0; M12 files remain unstaged.

- [x] **Step 3: Commit the plan separately**

```powershell
git add docs/plans/M10-wpf-contract-architecture.md docs/roadmap.md
git commit -m "docs(m10): plan WPF contract validation"
```

- [x] **Step 4: Record the complete shipping inventory**

Run and save the results in the first section of the ledger:

```powershell
rg -n "sealed record|record struct|enum InspectorErrorCode|ProtocolVersion" src/XamlMcp.Protocol
rg -n '\["[A-Za-z].*"\] = new|McpServerTool\(Name' src/XamlMcp.Avalonia src/XamlMcp.Server
rg -n 'tools\["|CapabilityKey' src/XamlMcp.Avalonia src/XamlMcp.Server
rg -n 'sealed record|record struct|DriverException\(' src/XamlMcp.Driver.Contracts src/XamlMcp.Driver
```

Expected inventory families: discovery/authentication, tree/search/ancestors, properties/styles/
resources, screenshot/pseudo-class, input/actions/assets, observation, MCP-local app tools, and
Driver tools.

---

### Task 2 [inline]: Build the ledger skeleton from the shipping contract

**Files:** Create `docs/specs/2026-07-19-m10-contract-ledger.md`.

**Interfaces produced:** one auditable row per contract member and a coverage index that later tasks
fill with WPF/future-framework evidence.

- [x] **Step 1: Write the ledger header and classification rules**

Use this column set for every table:

```markdown
| Contract member | Current Avalonia/Server semantics | WPF classification and path |
| Fidelity | Contract action | M13 proof | Evidence |
|---|---|---|---|---|---|---|
```

Define `common`, `capability-gated`, and `framework extension` exactly as the M10 design does.
State that Driver availability is a server CLI gate, not `CapabilitiesDto`.

- [x] **Step 2: Add coverage tables for every inventory family**

Create separate tables for:

1. transport, authentication, discovery, and protocol version;
2. tree/search/ancestors DTO fields;
3. property/style/resource/value DTO fields;
4. screenshot and pseudo-class fields;
5. input/action/asset fields;
6. observation fields;
7. capabilities and all `InspectorErrorCode` values;
8. MCP-local `list-apps`/`attach` and every MCP description;
9. Driver tools, Driver contracts, CLI registration, and error slugs.

Each DTO row must name every positional constructor field and every request init property. Grouping
is allowed only when fields share identical semantics and evidence; list grouped field names.

- [x] **Step 3: Prove source coverage mechanically**

Run:

```powershell
rg -n "sealed record|record struct|public .*\{ get; init; \}|enum InspectorErrorCode" src/XamlMcp.Protocol src/XamlMcp.Driver.Contracts
rg -n 'McpServerTool\(Name' src/XamlMcp.Server/Tools
```

Compare each emitted type/tool with the ledger coverage index. Add any omitted member before
continuing.

- [x] **Step 4: Commit the source-complete skeleton**

```powershell
git add docs/specs/2026-07-19-m10-contract-ledger.md
git commit -m "docs(m10): inventory the shipping contract"
```

---

### Task 3 [inline]: Complete WPF mappings for inspection and values

**Files:** Modify the ledger.

**Interfaces consumed:** Task 2 coverage tables.

**Interfaces produced:** evidence-backed WPF mappings for discovery, tree, node identity,
properties, styles, resources, screenshots, and unsupported Avalonia extensions.

- [x] **Step 1: Verify roots, visual/logical traversal, and dispatch paths**

Use current official WPF documentation and `_reference/wpf` to cite:

- `Application.Windows` and the single supported application dispatcher;
- `PresentationSource.CurrentSources`/`HwndSource` for popup candidates;
- `VisualTreeHelper` and `LogicalTreeHelper`;
- `DispatcherOperation.Abort` and operation status;
- the explicit exclusion of secondary UI-thread windows.

Assign M13 hidden-HWND/live gates for popup roots, dispatcher abort branches, mixed traversal,
deduplication, cycles, and stale snapshot behavior.

- [x] **Step 2: Verify dependency-property and value paths**

Cite `DependencyObject.GetLocalValueEnumerator`, `DependencyPropertyDescriptor`,
`DependencyPropertyHelper.GetValueSource`, `SetValue`, `ClearValue`, read-only metadata, and BCL/WPF
type converters. Record WPF source-category normalization and the M13 round-trip matrix.

- [x] **Step 3: Verify styles, resources, and screenshots**

Cite `FrameworkElement.Style`, setters/triggers, resource dictionaries/merged dictionaries,
`TryFindResource`, `RenderTargetBitmap`, and `PngBitmapEncoder`. Mark styles degraded because no
public complete applied-cascade diagnostic exists. Assign M13 DPI, size-cap, hidden-HWND, popup,
and airspace caveat gates.

- [x] **Step 4: Record unsupported framework extensions**

Set WPF `search.styleClass`, `search.pseudoClass`, and `pseudo-class` to unsupported. State that
visual states are not aliases. Assign typed `unsupported-capability` tests.

- [x] **Step 5: Commit the inspection/value mapping**

```powershell
git add docs/specs/2026-07-19-m10-contract-ledger.md
git commit -m "docs(m10): map WPF inspection and value contracts"
```

---

### Task 4 [inline]: Complete WPF mappings for interaction, assets, observation, and Driver

**Files:** Modify the ledger.

**Interfaces produced:** mappings for every post-M5.5 surface omitted from the original WPF spike.

- [x] **Step 1: Map routed/raw input and normalized keys**

Document routed-event construction, focus/coordinate limitations, `InputManager` raw candidate,
modifier mapping, and synthetic mechanism attribution. Inventory every Avalonia `Key` enum name
accepted by today's parser and compare it with WPF `System.Windows.Input.Key` names. Put the exact
intersection, Avalonia-only names, and WPF-only names in the ledger appendix.

- [x] **Step 2: Map automation actions and commands**

Cite `UIElementAutomationPeer`, the provider interfaces for every advertised verb, and `ICommand`.
Assign one representative M13 live proof per verb and M16 as the exhaustive per-control gate.

- [x] **Step 3: Prove or reject WPF asset enumeration**

Use WPF source to document public known-URI opening and the absence of public enumeration. Inspect
SDK-style `*.g.resources` generation through `ResourceManager`; record the convention and exact M13
fresh-template proof. Classification is conditional: both asset tools become true only when the
proof passes, otherwise false.

- [x] **Step 4: Map observation fields and assumptions**

For every `ObserveOptionsDto` and digest field, record the WPF fingerprint source, single-dispatcher
settle assumption, popup/window journal candidate, pixel-hash path, truncation limit, and scoped
snapshot behavior. Assign live proofs for transient popup open/close and timeout attribution.

- [x] **Step 5: Map MCP-local and Driver surfaces**

Classify `list-apps`/`attach` as desktop discovery/handshake behavior. Classify the four Driver
tools as Windows framework-agnostic candidates and record M13's WPF window plus native-dialog
choreographies. List every Driver error slug and path/ownership/integrity boundary.

- [x] **Step 6: Commit the post-M5.5 mapping**

```powershell
git add docs/specs/2026-07-19-m10-contract-ledger.md
git commit -m "docs(m10): map WPF interaction and driver contracts"
```

---

### Task 5 [inline]: Run WinUI and MAUI contradiction checks

**Files:** Modify the ledger; modify M14/M15 charters only if a contradiction changes their scope.

**Interfaces produced:** bounded evidence that M10 corrections do not contain an obvious third- or
fourth-framework contradiction.

- [x] **Step 1: Fetch current official WinUI documentation**

Follow the repository Context7 rule: resolve `Windows App SDK / WinUI 3`, then query visual-tree,
dependency-property, dispatcher, resource/asset, automation, and screenshot paths. Record only:

- a plausible public path;
- a capability/degradation warning for M14; or
- a contradiction that rejects an M10 correction.

- [x] **Step 2: Fetch current official MAUI documentation**

Resolve `.NET MAUI`, then query `IVisualTreeElement`, bindable properties, handlers/`PlatformView`,
resources/commands, dispatch, screenshots, and supported platform transports. Record logical/native
identity and multi-run-loop assumptions for M15.

- [x] **Step 3: Check the proposed neutral corrections**

Evaluate asset URI wording, normalized key names, resource terminology, capability-gated framework
extensions, node-layer identity, observation semantics, and separation of UI RPC from desktop
discovery. Do not claim WinUI/MAUI support.

- [x] **Step 4: Commit the sanity-check appendix**

```powershell
git add docs/specs/2026-07-19-m10-contract-ledger.md docs/specs/2026-07-19-m14-winui-investigation-design.md docs/specs/2026-07-19-m15-maui-investigation-design.md
git commit -m "docs(m10): check future-framework contract assumptions"
```

Stage M14/M15 only when they actually changed.

---

### Task 6 [inline]: Make the protocol recommendation and update living documentation

**Files:** Create the protocol recommendation; modify M10 design, old WPF spike, main design,
feature matrix, and this plan.

**Interfaces produced:** the definite M13 protocol action and user-visible evidence trail.

- [x] **Step 1: Decide normalized key compatibility first**

Retain protocol version 1 only if the normalized vocabulary contains every currently accepted
Avalonia key name with unchanged meaning. Otherwise recommend version 2 and list the exact breaking
names. Do not use future WinUI/MAUI uncertainty alone to force a version bump; later exact-match
bumps remain cheap before external clients exist.

- [x] **Step 2: Write the recommendation**

The document must state:

- recommended version at M13 start;
- whether changes are wording-only, additive, or breaking;
- the key-vocabulary result;
- asset URI and property-source decisions;
- desktop in-process stability scope;
- M13 file families that apply the decision atomically;
- conditions under which M14/M15 may require a later version.

- [x] **Step 3: Link completed M10 evidence**

Change the M10 design status to completed evidence pending closeout, link the ledger and protocol
recommendation, and mark each deliverable complete. Update the old WPF spike notice and A3 with the
result. Keep WPF feature states planned in the matrix; add ledger evidence links and conditional
asset/input-raw notes.

- [x] **Step 4: Commit the recommendation and documentation updates**

```powershell
git add docs/specs/2026-07-19-m10-protocol-recommendation.md docs/specs/2026-07-19-m10-wpf-contract-and-architecture-design.md docs/specs/2026-07-17-wpf-contract-spike.md docs/specs/2026-07-11-avalonia-ai-inspector-design.md docs/framework-feature-matrix.md docs/plans/M10-wpf-contract-architecture.md
git commit -m "docs(m10): recommend the WPF-validated protocol"
```

---

### Task 7 [inline]: M10 review, closeout, and tag

**Files:** Modify ledger/recommendation/design for review findings; modify roadmap and this plan.

- [x] **Step 1: Run the documentation verification gate**

Verify:

```powershell
$markers = @('T' + 'BD', 'T' + 'ODO', 'FIX' + 'ME', 'X' + 'XX', '\?{3}')
Select-String -Path docs/specs/2026-07-19-m10-*.md,
  docs/plans/M10-wpf-contract-architecture.md -Pattern $markers
git diff --check
```

Then run a link checker across all M10-owned Markdown and prove every shipping DTO/tool/error from
Task 1 appears in the ledger coverage index.

- [x] **Step 2: Run review gates against the cumulative M10 diff**

Review from the parent of the plan commit through HEAD for:

- omitted contract members;
- paper claims without WPF evidence or M13 proof;
- accidental WinUI/MAUI implementation commitments;
- unqualified protocol stability;
- M12 overlap.

Record each finding and disposition in a `## Review disposition` section of this plan.

- [x] **Step 3: Close the milestone**

Check all plan boxes. Set the M10 roadmap row to `done (2026-07-19)`. Change the M10 design status
to `completed`. State that M13 is the next dependent milestone and that M12 may continue
independently.

- [x] **Step 4: Commit and tag**

```powershell
git add docs/roadmap.md docs/plans/M10-wpf-contract-architecture.md docs/specs/2026-07-19-m10-*.md
git commit -m "docs(m10): close WPF contract design milestone"
git tag m10
```

- [x] **Step 5: Verify closeout evidence**

```powershell
git status --short
git show --stat --oneline HEAD
git tag --list m10
rg -n '^\| M10 .*done \(2026-07-19\)' docs/roadmap.md
```

Expected: only the pre-existing M12 work and `.mcp.json` remain; tag `m10` exists; roadmap says
done; the closing commit contains documentation only.

## Review disposition

Reviewed the M10-owned paths from `3083a1f^` through `8b3dabf`, then rechecked the review fixes in
the working tree. The interleaved M12 commits and its unstaged live-control test file were excluded
from the M10 diff.

1. **Fixed — M13 retained rejected asset wording.** M13 still described the common asset contract
   as absolute URIs after the MAUI scan widened it. M13 now defines opaque agent-issued identifiers
   and states that WPF's representation is specifically an absolute pack URI.
2. **Fixed — raw-input proof set was unnamed.** M13 referred to “M10's minimum kind set,” but the
   ledger did not define it. Both documents now name click, move, key, and type; raw wheel remains a
   typed per-kind gap unless separately proved.
3. **Fixed — the coverage index omitted public transport helper members.** The mechanical audit
   exposed framing exception data, serialization options, discovery helpers, and PascalCase error
   enum identities that were only implicit. The ledger now lists and classifies them explicitly.

Verification evidence:

- placeholder scan: 0 matches;
- relative-link scan across M10-owned documents: 0 broken links;
- all public Protocol/Driver types and fields: 0 missing from the ledger;
- 19 MCP tools, 13 agent RPCs, 18 method/behavior capability keys, 12 Driver slugs, and all checked
  enum members: 0 missing;
- every MCP schema parameter is listed in ledger §10.1;
- all M10 commits touched documentation only;
- `git diff --check`: clean;
- isolated committed-HEAD test legs: default and `AvaloniaTestVersion=12.1.0` each passed 391
  XamlMcp tests and 47 Driver tests, with the two opt-in Driver live tests skipped;
- the ordinary working-tree run failed only the two tests currently being edited in the unstaged
  M12 `LiveControlMatrixTests.cs`; M10 did not stage, modify, or claim those concurrent changes.

M13 is the next milestone that depends on M10. M12 remains independent and may continue in
parallel; its working files and status are not part of this closeout.
