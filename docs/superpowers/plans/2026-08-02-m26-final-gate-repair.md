# M26 Final Gate Repair Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Restore the M26 milestone gate and remove the remaining protocol drift identified after merge.

**Architecture:** Keep one manual exact tool-surface contract and let live tests compare MCP discovery with reflected server declarations. Centralize stable status/origin mapping in each binding adapter, preserve detailed error categories, and make truncation and composite omissions explicit.

**Tech Stack:** C# 13, .NET 10, xUnit, Avalonia 11.3/12.1, WPF, MCP SDK

## Global Constraints

- Preserve all concurrent M25 coordinate and screenshot-node-map changes.
- Keep WinUI and MAUI binding diagnostics disabled.
- Use public framework APIs only.
- Test each repair against the smallest affected filter before running the three milestone suites.

---

### Task 1: Eliminate live tool-list drift

**Files:**
- Create: `tests/Shared/McpToolSurface.cs`
- Modify: `tests/XamlMcp.Tests/XamlMcp.Tests.csproj`
- Modify: `tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj`
- Modify: `tests/XamlMcp.Tests/EndToEnd/LiveMcpTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Live/LiveWpfMcpTests.cs`
- Test: `tests/XamlMcp.Tests/Mcp/ToolContractTests.cs`

**Interfaces:**
- Produces: a shared helper that reflects names from public methods carrying `McpServerToolAttribute`.

- [ ] Add a focused helper test that compares the reflected names with the one canonical literal list.
- [ ] Run that test and confirm RED because the helper does not exist.
- [ ] Implement the reflection helper and replace both live literal arrays with it; update the stale count comment.
- [ ] Run `ToolContractTests` and both exact live MCP tests; expect PASS.

### Task 2: Stabilize status, origin, truncation, gaps, and capabilities

**Files:**
- Modify: `src/XamlMcp.Protocol/BindingDtos.cs`
- Modify: `src/XamlMcp.Avalonia/Compat/CompatCapabilities.cs`
- Modify: `src/XamlMcp.Avalonia/Values/BindingDiagnosticsService.cs`
- Modify: `src/XamlMcp.Wpf/Values/WpfBindingDiagnosticsService.cs`
- Modify: `tests/XamlMcp.Tests/Protocol/BindingDtoTests.cs`
- Modify: `tests/XamlMcp.Tests/Values/BindingDiagnosticsServiceTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Values/WpfBindingDiagnosticsServiceTests.cs`
- Modify only constructor call sites that fail after `BindingDiagnostics` becomes required.

**Interfaces:**
- Produces: documented `Status` and `DataContext.Origin` values, ellipsis-marked bounded text, aligned composite gaps, and required capability construction.

- [ ] Add failing assertions for `error` status on missing-source/converter failures, `unknown`/`default` origins, ellipsis-marked truncation, and Avalonia composite path/source gaps.
- [ ] Run only `BindingDtoTests`, `BindingDiagnosticsServiceTests`, and `WpfBindingDiagnosticsServiceTests`; confirm intended RED failures.
- [ ] Implement explicit status/origin mappers, ellipsis-preserving `BoundText`, aligned gaps, and remove the capability default.
- [ ] Update all compile-required capability constructors with explicit values.
- [ ] Re-run the three focused filters on both Avalonia versions and WPF; expect PASS.

### Task 3: Restore and close the milestone gate

**Files:**
- Modify: `docs/roadmap.md`
- Do not modify completed M25 implementation files.

- [ ] Confirm M25 remains complete and update M26's completion date to the green gate date.
- [ ] Run the exact full suites reported by the review:

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore -p:AvaloniaTestVersion=11.3.18
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore -p:AvaloniaTestVersion=12.1.0
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --no-restore
```

- [ ] Run `git diff --check`, confirm only planned files changed, and commit the repair.
- [ ] Merge the repair into `preview-3` while preserving its concurrent changes, rerun the three milestone suites on the merged tree, and create local tag `m26` only if all pass.
