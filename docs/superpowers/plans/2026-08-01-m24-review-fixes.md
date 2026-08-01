# M24 Review Fixes Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make durable target resolution snapshot-neutral, bounded, disambiguating, and verified through framework and MCP boundaries.

**Architecture:** Keep `NodeRef` service APIs, but record locator results into the current snapshot instead of minting hidden snapshots. Traverse with a fixed budget and bounded match storage, carry ancestor metadata during traversal, and resolve Avalonia mutation requests once per dispatch.

**Tech Stack:** C# 13, .NET 10, xUnit, Model Context Protocol SDK, Avalonia, WPF, WinUI, MAUI

## Global Constraints

- Keep protocol v2; add no protocol-v1 or flat-target compatibility path.
- Resolve framework-owned nodes only on the existing UI dispatcher.
- Cap traversal at 10,000 nodes and ambiguity candidates at eight.
- Use test-first changes and focused verification before full framework gates.

---

### Task 1: Snapshot-neutral bounded resolver

**Files:**
- Modify: `tests/XamlMcp.Tests/Nodes/TargetResolverTests.cs`
- Modify: `src/XamlMcp.Agent.Hosting/TargetResolver.cs`

**Interfaces:**
- Produces: `TargetResolver<TNode>.Resolve(TargetDto)` with no new snapshot when one already exists.
- Produces: a `too-large` failure after 10,000 visited nodes and early completion for `nth`.

- [x] Add failing tests which start a registry snapshot, resolve simple and nested locators, and assert `CurrentSnapshotId` remains unchanged.
- [x] Add a failing test whose child provider exceeds 10,000 nodes and assert `InspectorErrorCode.TooLarge`.
- [x] Add a failing indexed-locator test that throws if traversal continues after the requested match.
- [x] Run `dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore --filter FullyQualifiedName~TargetResolverTests` and confirm the new tests fail for snapshot increments, missing traversal limits, and eager traversal.
- [x] Refactor resolver traversal to stream matches, stop indexed lookup at the selected match, and enforce the traversal budget.
- [x] Record successful locator results into the current snapshot; start one only when no snapshot exists. Keep ambiguity candidate snapshots client-visible.
- [x] Rerun the focused tests and confirm they pass.

### Task 2: Bounded, durable ambiguity details

**Files:**
- Modify: `src/XamlMcp.Protocol/TargetDtos.cs`
- Modify: `src/XamlMcp.Agent.Hosting/TargetResolver.cs`
- Modify: `tests/XamlMcp.Tests/Nodes/TargetResolverTests.cs`
- Modify: `tests/XamlMcp.Tests/Mcp/ToolContractTests.cs`
- Modify: `src/XamlMcp.Server/Tools/ToolCall.cs`

**Interfaces:**
- Produces: `TargetCandidateDto.NearestNamedAncestor` as a bounded `TargetDisambiguatorDto`.
- Produces: bounded candidate strings/classes and a JSON error envelope for MCP errors with details.

- [x] Add a failing resolver test with oversized text/classes and a named parent; assert fixed bounds and ancestor metadata.
- [x] Add a failing MCP tool test that sends ambiguity details through the fake agent and parses `{code,message,details}` from the exception message.
- [x] Run the two focused test classes and confirm the new assertions fail.
- [x] Carry nearest named-ancestor metadata in traversal entries, truncate candidate strings, and cap classes.
- [x] Serialize detailed MCP failures as one canonical JSON object while preserving the existing simple message for errors without details.
- [x] Rerun both focused test classes and confirm they pass.

### Task 3: Resolve Avalonia mutations once and verify framework locator paths

**Files:**
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs`
- Modify: `tests/XamlMcp.Tests/InspectorServiceTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Endpoint/WpfInspectorEndpointTests.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Endpoint/WinUiInspectorEndpointTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Endpoint/MauiInspectorEndpointTests.cs`

**Interfaces:**
- Consumes: snapshot-neutral `TargetResolver<TNode>.Resolve`.
- Produces: one resolved request reused for observation scope and mutation.

- [x] Add failing endpoint tests that invoke a representative property read or mutation through a locator on each framework, then prove the locator did not advance the next tree snapshot.
- [x] Add an Avalonia mutation test that catches its current double resolution by asserting one stable snapshot across observation and mutation.
- [x] Run each endpoint-test class and confirm the new snapshot assertions fail.
- [x] Add a resolve-request function to Avalonia's observed dispatch so it resolves once and supplies the resolved `Ref` to both scope and mutation.
- [x] Rerun the endpoint-test classes and confirm they pass.

### Task 4: Real MCP locator gate and milestone verification

**Files:**
- Modify: `tests/XamlMcp.Tests/EndToEnd/LiveMcpTests.cs`
- Modify: `docs/plans/M24-durable-targeting.md`

**Interfaces:**
- Produces: a real MCP flow that reads and mutates by locator before any `tree` or `search` call.

- [x] Add a failing live MCP assertion that calls `props` and `set-prop` with locator targets immediately after attach, then asserts the next explicit tree has snapshot id 2 rather than 3 or higher.
- [x] Run the live MCP test and confirm hidden locator snapshots make the snapshot-id assertion fail.
- [x] Make the smallest integration changes required for the locator-only flow.
- [x] Run focused resolver, contract, endpoint, and live MCP tests.
- [x] Run the Avalonia 11/default and 12.1.0 suites, then WPF, WinUI, and both MAUI targets serially.
- [x] Run `git diff --check`, review the complete diff against the design, update the M24 fix checklist, and commit the implementation.
