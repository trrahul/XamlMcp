# M26 Binding Diagnostics Review Fixes Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make M26 binding diagnostics stable, honest, side-effect-safe, and response-bounded.

**Architecture:** Add shared binding-diagnostic limits to the protocol project, then apply them in the WPF and Avalonia adapters. Preserve framework evidence in descriptions while normalizing contract fields and representing unavailable facts as explicit gaps.

**Tech Stack:** C# 13, .NET 10, xUnit, Avalonia 11.3/12.x, WPF

## Global Constraints

- Keep WinUI and MAUI binding diagnostics disabled.
- Use public framework APIs only; do not add non-public reflection or field access.
- Write and run focused failing tests before each production change.
- Run only binding-diagnostics test filters; do not build the full solution.

---

### Task 1: Shared diagnostic bounds

**Files:**
- Modify: `src/XamlMcp.Protocol/BindingDtos.cs`
- Modify: `tests/XamlMcp.Tests/Protocol/BindingDtoTests.cs`

**Interfaces:**
- Produces: `BindingDiagnosticRules.MaxBindings`, `MaxErrors`, and `BoundText(string?)`.

- [ ] **Step 1: Write the failing protocol tests**

Add literal assertions that long text is surrogate-safe and no longer than 256 UTF-16 units, and that binding/error limits are positive fixed bounds.

- [ ] **Step 2: Verify RED**

Run:
```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore --filter "FullyQualifiedName~BindingDtoTests"
```
Expected: compilation fails because `BindingDiagnosticRules` does not exist.

- [ ] **Step 3: Add the minimal shared rules**

Add constants and a nullable text helper that uses `ProtocolText.SafePrefixLength` and appends no unbounded content.

- [ ] **Step 4: Verify GREEN**

Run the Step 2 command. Expected: PASS.

### Task 2: WPF normalized, complete, bounded diagnostics

**Files:**
- Modify: `src/XamlMcp.Wpf/Values/WpfBindingDiagnosticsService.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Values/WpfBindingDiagnosticsServiceTests.cs`

**Interfaces:**
- Consumes: `BindingDiagnosticRules`.
- Produces: stable WPF kinds/statuses, composite facts and gaps, bounded output, and DataContext section degradation.

- [ ] **Step 1: Write failing WPF regressions**

Cover these observable results with real WPF expressions:

```csharp
Assert.Equal("binding", simple.Kind);
Assert.Equal("multi-binding", multi.Kind);
Assert.Equal("priority-binding", priority.Kind);
Assert.Equal("unknown", WpfBindingDiagnosticsService.StatusText((BindingStatus)int.MaxValue));
Assert.Equal(typeof(JoinConverter).FullName, multi.ConverterType);
Assert.Contains(multi.Gaps, gap => gap.Field == "bindings.source");
Assert.True(unsupportedDataContext.Degraded);
Assert.All(result.Bindings, row => Assert.True(row.FrameworkDescription?.Length <= 256));
```

Also add a validation fixture with more than `MaxErrors` entries and assert the emitted list is capped with a truncation gap.

- [ ] **Step 2: Verify RED**

Run:
```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --no-restore --filter "FullyQualifiedName~WpfBindingDiagnosticsServiceTests"
```
Expected: the new normalization, composite, degradation, and bound assertions fail.

- [ ] **Step 3: Implement the minimal WPF changes**

Normalize kinds and unknown status. Project `MultiBinding.ParentMultiBinding.Mode` and converter. Add parent gaps for facts without a single value, aggregate child gaps recursively, use guarded bounded text for all descriptions and errors, cap rows/errors, and add a top-level DataContext gap when the section is unavailable.

- [ ] **Step 4: Verify GREEN**

Run the Step 2 command. Expected: PASS.

### Task 3: Avalonia normalized, side-effect-safe, bounded diagnostics

**Files:**
- Modify: `src/XamlMcp.Avalonia/Compat/BindingDiagnosticsCompat.cs`
- Modify: `src/XamlMcp.Avalonia/Values/BindingDiagnosticsService.cs`
- Modify: `tests/XamlMcp.Tests/Compat/BindingDiagnosticsCompatTests.cs`
- Modify: `tests/XamlMcp.Tests/Values/BindingDiagnosticsServiceTests.cs`

**Interfaces:**
- Consumes: `BindingDiagnosticRules`.
- Produces: normalized Avalonia kinds, captured current values, explicit composite/DataContext gaps, and bounded output.

- [ ] **Step 1: Write failing Avalonia regressions**

Add real binding tests that assert `kind == "binding"`, a direct-property getter is not invoked again during projection, unsupported DataContext yields `Degraded:true`, long description/path values are bounded, and any non-enumerable composite reports `bindings.children` rather than manufacturing a path.

- [ ] **Step 2: Verify RED on both supported lines**

Run:
```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore -p:AvaloniaTestVersion=11.3.18 --filter "FullyQualifiedName~BindingDiagnosticsCompatTests|FullyQualifiedName~BindingDiagnosticsServiceTests"
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore -p:AvaloniaTestVersion=12.1.0 --filter "FullyQualifiedName~BindingDiagnosticsCompatTests|FullyQualifiedName~BindingDiagnosticsServiceTests"
```
Expected: the new normalization, getter, degradation, and bound assertions fail.

- [ ] **Step 3: Implement the minimal Avalonia changes**

Normalize expression kinds in Compat, bound descriptions and paths, retain null for descriptions that are not paths, encode `info.CurrentValue`, add composite child-detail and unsupported DataContext gaps, cap rows, and aggregate all gaps recursively.

- [ ] **Step 4: Verify GREEN and inspect the diff**

Run both Step 2 commands, then:
```powershell
git diff --check
git status --short
```
Expected: both focused suites pass, `git diff --check` is clean, and only planned M26 files changed.
