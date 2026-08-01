# M23.5 Cross-Agent Convergence Implementation Plan

> **For agentic workers:** Execute this plan task by task. Keep each behavior change test-first, and run the listed focused test before editing production code.

**Goal:** Make property mutation and node-reference behavior consistent across the Avalonia, WPF, WinUI, and MAUI agents without changing MCP or pipe DTOs.

**Architecture:** Put framework-neutral mutation policy in `XamlMcp.Protocol.ProtocolValueRules`, while each framework codec remains responsible for framework-native conversions. Extend the generic hosting `NodeRegistry<TNode>` with a four-snapshot weak-reference history and protected validation/metadata hooks, then reduce the WinUI registry to a specialization of that shared implementation.

**Tech stack:** C#/.NET 10, xUnit, Avalonia, WPF, WinUI, .NET MAUI, MSBuild multi-targeting.

**Global constraints:** Preserve the user's `.gitignore` edit. Do not change MCP or pipe DTOs. Do not rework the M23 change-digest or dispatcher abstractions unless a required test exposes a defect. Do not commit from this dirty shared workspace unless the user explicitly asks.

## Task 1: Lock down and fix the two known codec divergences

**Files:**

- Modify: `tests/XamlMcp.Tests/Values/ValueCodecTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Values/MauiValueCodecTests.cs`
- Modify: `src/XamlMcp.Avalonia/Values/ValueCodec.cs`
- Modify: `src/XamlMcp.Maui/Values/MauiValueCodec.cs`

1. Add an Avalonia regression test proving `ValueKind.Collection` returns `NotSettable` for mutation.
2. Run `dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter FullyQualifiedName~ValueCodecTests` and confirm the new test fails for the missing collection guard.
3. Add `ValueKind.Collection` to Avalonia's read-only mutation kinds.
4. Re-run the focused Avalonia test and confirm it passes.
5. Add a MAUI regression test proving empty text assigned to a nullable value type returns `null`.
6. Run `dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj --filter FullyQualifiedName~MauiValueCodecTests` and confirm the new test fails with `InvalidQuery`.
7. Move MAUI's nullable-empty handling ahead of its general empty-text rejection.
8. Re-run the focused MAUI test and confirm it passes.

## Task 2: Extract one shared mutation policy and conformance matrix

**Files:**

- Create: `tests/Shared/ValueMutationConformanceCases.cs`
- Modify: `tests/XamlMcp.Tests/XamlMcp.Tests.csproj`
- Modify: `tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj`
- Modify: `tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj`
- Modify: `tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj`
- Modify: `tests/XamlMcp.Tests/Values/ValueCodecTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Values/WpfValueCodecTests.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Values/WinUiValueCodecTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Values/MauiValueCodecTests.cs`
- Modify: `src/XamlMcp.Protocol/ProtocolRules.cs`
- Modify: `src/XamlMcp.Avalonia/Values/ValueCodec.cs`
- Modify: `src/XamlMcp.Wpf/Values/WpfValueCodec.cs`
- Modify: `src/XamlMcp.WinUI/Values/WinUiValueCodec.cs`
- Modify: `src/XamlMcp.Maui/Values/MauiValueCodec.cs`

1. Create literal, production-independent shared cases covering every `ValueKind` classification plus reference, nullable-value, non-nullable-value, string, object, Boolean, numeric, and enum targets.
2. Link the shared test source into all four test projects and add thin framework-specific theory adapters that invoke each codec's public `ConvertForSet` API.
3. Run the four focused codec suites and confirm any policy gaps fail before extraction.
4. Add a documented shared conversion template to `ProtocolValueRules` that owns always-read-only kinds (`Binding`, `Template`, `ControlRef`, `Collection`, `Complex`), `Unset`, nullability, nullable empty text, string/object, Boolean, numeric, enum, and stable `InspectorException` mapping. Accept a framework conversion callback and an optional framework-only read-only predicate.
5. Refactor all four codecs to delegate the common path to that template. Keep Avalonia/WPF/WinUI framework conversions local; preserve MAUI `Brush` as an additional read-only kind.
6. Run each focused codec suite again and confirm all conformance and existing conversion tests pass.

## Task 3: Add four-snapshot retention to the shared registry

**Files:**

- Modify: `tests/XamlMcp.Tests/Hosting/NodeRegistryTests.cs`
- Modify: `src/XamlMcp.Agent.Hosting/NodeRegistry.cs`

1. Replace the immediate-staleness expectation with tests proving current plus previous three snapshots resolve.
2. Add tests proving the fifth snapshot evicts the first as `StaleSnapshot`, a collected retained node becomes `StaleNode`, and a retained node rejected by a validation hook becomes `StaleNode`.
3. Add a test subclass that records metadata and exposes access/validity hook behavior without depending on a UI framework.
4. Run `dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter FullyQualifiedName~Hosting.NodeRegistryTests` and confirm the retention/hook tests fail against the current registry.
5. Replace the single current map with a bounded four-snapshot map of weak entries. Add documented protected virtual access, metadata-capture, and validity hooks.
6. Ensure missing/evicted snapshots map to `StaleSnapshot`; missing, collected, or invalid nodes in a retained snapshot map to `StaleNode`.
7. Re-run the focused shared registry tests and confirm they pass.

## Task 4: Specialize WinUI on the shared registry

**Files:**

- Modify: `tests/XamlMcp.WinUI.Tests/Nodes/WinUiNodeRegistryTests.cs`
- Modify: `src/XamlMcp.WinUI/Nodes/WinUiNodeRegistry.cs`

1. Update WinUI tests to prove a historical reference resolves while its dispatcher, `XamlRoot`, and top-root metadata remain valid.
2. Add or retain tests proving detached, re-rooted, wrong-dispatcher, and collected historical entries return `StaleNode`, and evicted snapshots return `StaleSnapshot`.
3. Run `dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter FullyQualifiedName~WinUiNodeRegistryTests` and confirm the new historical behavior fails against the forked implementation.
4. Make `WinUiNodeRegistry` inherit `NodeRegistry<DependencyObject>`. Move dispatcher enforcement into the access hook, and store weak `XamlRoot`/top-root state through the metadata hook.
5. Delete the duplicated ID and snapshot-map implementation from the WinUI class.
6. Re-run the focused WinUI registry suite and confirm it passes.

## Task 5: Verify M23.5 across every supported line

**Files:**

- Modify, only if results require it: `docs/specs/2026-08-01-feature-program.md`
- Modify, only if results require it: `docs/roadmap.md`

1. Run focused suites for all four codecs and both registry implementations.
2. Run `dotnet test` for the default Avalonia line and all protocol/hosting/framework suites.
3. Run `dotnet test -p:AvaloniaTestVersion=12.1.0` for the second supported Avalonia line.
4. Run the repository's Release build/package validation with warnings as errors. Do not run live-agent tests against Release binaries: agent exposure is intentionally Debug-only.
5. Inspect `git diff --check`, `git status --short`, and the final diff. Confirm there are no DTO changes, superseded source documents or citations, accidental `.gitignore` edits, or unrelated rewrites.
6. Update the M23.5 roadmap/spec status only if the repository's established status convention supports marking completed implementation work.

## Task 6: Close pre-tag review findings

**Files:**

- Modify: `docs/specs/2026-07-11-avalonia-ai-inspector-design.md`
- Modify: `docs/specs/2026-08-01-feature-program.md`
- Modify: `src/XamlMcp.Protocol/ProtocolRules.cs`
- Modify: `src/XamlMcp.Agent.Hosting/NodeRegistry.cs`
- Modify: framework node registries and their focused tests
- Modify: `src/XamlMcp.Server/Tools/InspectionTools.cs`
- Modify: `src/XamlMcp.Server/Tools/InteractionTools.cs`
- Modify: `tests/Shared/ValueMutationConformanceCases.cs`

1. Amend the authoritative design before code: define the four-snapshot rule, UI-thread confinement,
   reusable-container identity policy, unsupported-target error, empty-object behavior, and `Uri`
   support. Renumber the later durable-targeting amendment without changing its content.
2. Add labeled failing conformance cases for unsupported target types and empty object values; make
   Avalonia return `NotSettable` when its `TypeConverter` cannot accept strings.
3. Add focused WinUI tests whose observable failures cover collected history, changed XamlRoot/top
   root, and the owning-DispatcherQueue predicate before changing registry implementation.
4. Replace duplicated framework value-identity records with one hosting helper and cover exposed
   Avalonia, WPF, and WinUI reusable container shapes. Keep MAUI's logical/native boundary explicit.
5. State the UI-thread-only contract on the shared, Avalonia, WPF, and MAUI registries.
6. Correct model-facing snapshot-window descriptions and restore an assertion on both branches of
   the WPF virtualization test.
7. Run only the focused codec, registry, MCP-contract, and virtualization tests affected by these
   changes, plus `git diff --check`.
