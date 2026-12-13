# Coding guidelines

This project follows **Avalonia's own conventions** (which are the
[.NET runtime coding style](https://github.com/dotnet/runtime/blob/main/docs/coding-guidelines/coding-style.md)),
so code here reads like the ecosystem it extends. The enforced rules live in [.editorconfig](../.editorconfig)
(adapted from Avalonia's, minus their internal analyzers). This document covers what an editorconfig can't.

## Build settings (Directory.Build.props)

- `<Nullable>enable</Nullable>` globally — greenfield code, no retrofit exemptions.
- `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` in Release configuration.
- `<LangVersion>latest</LangVersion>` — targets are net8.0/net10.0 only, no multi-target constraints.
- No `#region`s, anywhere.

## Naming and style essentials

- `_camelCase` private/internal fields, `s_camelCase` private static fields, PascalCase constants.
- No `this.` qualification; `var` everywhere; language keywords over BCL type names.
- Allman braces; 4-space indent (2 for XAML/XML/JSON); ~120-char soft line limit.
- Expression bodies for properties/indexers/accessors; block bodies for methods and constructors.
- XML documentation on all public members. The Agent's public surface is deliberately tiny
  (the two `AttachXamlMcp` entry points); everything else should be `internal`.
- Prefer terseness to verbosity, but don't try to be too clever.

## Tests

- Sentence-style names separated by underscores, describing behavior in English:
  `Stale_NodeId_Should_Return_Typed_Error()`, `Click_That_Collapses_Panel_Should_Report_IsVisible_Change()`.
- TDD per capability (design §11). For bug fixes, follow Avalonia's reviewable-history pattern:
  **first a commit with the failing test, then the commit that fixes it** — a reviewer can check
  out the first commit and watch it fail.

### Automated tests

The `Tests` workflow runs on branch pushes, pull requests, and manual dispatch. Every test
project runs without an inclusion filter on a suitable runner: Avalonia 11.3.18/12.1.0 on Linux and
Windows; WPF, Driver, and WinUI on Windows; and both portable and Windows-specific MAUI tests.
WPF runs in Debug, and WinUI runs in both Debug and Release, so sample tests that require diagnostic
attachment execute. The WPF package proof also verifies that Release consumers do not attach.

Windows jobs that exercise live desktop behavior enable the relevant desktop-test flags. Dedicated
jobs build local packages and run the existing consumer proofs, and Linux emulator jobs run Android
API 24/35 tests and consumers. A failure remains a failed check; do not reduce the selected suite to
make a run green. The test runner reports environment skips, and the Android job requires its emulator
tests to execute. The physical Android device test requires external hardware and remains an explicit
skip on hosted emulators. The [CI guide](../eng/ci/README.md) lists all 18 jobs, target frameworks,
consumer configurations, and result-validation rules.

CI packages are temporary inputs for consumer tests. Release approval, publishing, and calibrated
performance budgets remain local. The .NET SDK version used for CI tests is pinned outside the
checkout so it does not change the local release SDK policy.

## Commits

- Each commit tells one story: no unrelated changes, no drive-by style fixes, no spurious
  whitespace churn. Separate style-only changes into their own commits/PRs.
- Meaningful commit messages; conventional `docs:`/`feat:`/`fix:`/`test:` prefixes as already
  used in this repo's history.

## Project-specific rule: version-sensitive API usage

Every use of Avalonia surface that is not Tier P (design §3.1) must carry a comment naming the
constraint it handles:

- **Tier S (Compat shim)** members: state the Avalonia version fork, e.g.
  `// 11.x: TopLevel implements IInputRoot; 12.x: internal PresentationSource via TopLevel.InputRoot`.
- **Tier U suppressions** (`#pragma warning disable CS0618`): state why the member is safe to use,
  e.g. `// [Unstable] in 11.x only; plain public in 12.x`.

These comments are the map for re-verifying the shim against each new Avalonia release — they are
constraints the code cannot express, not narration.

Effective binding modes additionally require private runtime state on Avalonia 11.3/12.x.
Keep that inspection in `BindingModeCompat`: recognize exact framework expression types, check the
member's type, never write it, and report a field-level gap if the expected contract is unavailable.
Do not infer an unknown expression's effective direction from the target property's default.
`MultiBindingExpression` has no retained mode in 11.3.18/12.1.0; its effective `OneWay` result is
an exact-type, version-bound inference verified by source updates and reverse-write tests.
Revalidate that behavior before extending the inference to another runtime version.

Native `MultiBinding` child and converter access belongs in `BindingCompositeCompat`. Probe the
exact runtime type and member shapes, and read retained expressions without creating or starting
bindings. Recursive projection shares row and exception budgets across the response, bounds depth,
and reports missing state without treating an inapplicable parent path/source as a diagnostic gap.

## What we deliberately do not adopt from Avalonia

Monorepo machinery that doesn't apply here: API-compat CI tooling, SBOM generation, Appium
integration-test tiers, ref-assembly patching, and their per-project nullable opt-in (we enable
globally instead).
