# M26 Final Gate Repair Design

**Date:** 2026-08-02
**Scope:** Repair the post-merge M26 gate failures and contract drift without changing WinUI or MAUI binding support.

## Tool-surface verification

`ToolContractTests` remains the single manual assertion of the exact designed tool surface. Live MCP
tests derive their expected tool names by reflecting the server's annotated tool methods through a
shared test helper. This keeps the live tests meaningful—they still compare transport discovery with
the server declaration—without maintaining two more stale design lists. The Avalonia live-test comment
states the current count rather than the obsolete count of 16.

## Stable binding vocabulary

Binding `Status` and `Errors[].Category` remain separate vocabularies. Status preserves documented
values. `path-error`, `validation-error`, `update-target-error`, and `update-source-error` remain direct
status values; `missing-source`, `converter-error`, and `binding-error` map to `error`. Detailed failure
classification remains in `Errors[].Category`.

DataContext origin never exposes framework enum names. Avalonia maps local, inherited, and unset
explicitly and maps other priorities to `unknown`. WPF maps Local, Inherited, Default, and unknown to
`local`, `inherited`, `default`, and `unknown` respectively.

## Honest bounded output and gaps

Truncated diagnostic text ends with a single Unicode ellipsis within the 256-unit limit. Avalonia
composite bindings report `bindings.path` and `bindings.source` gaps in addition to
`bindings.children`, matching WPF's parent semantics.

`CompatCapabilities.BindingDiagnostics` becomes a required constructor argument so new call sites
cannot silently disable it.

`TemplateIdentityDto.Summary` remains unchanged: it carries the short display name while `Type`
carries the fully qualified runtime name.

## Milestone state

Concurrent M25 work completed in `1c33a98` before this repair branch started, so its `done` roadmap
state remains unchanged. M26 remains complete only after its full Avalonia 11.3.18, Avalonia 12.1.0,
and WPF milestone suites pass. The green closing commit receives the local `m26` tag. This repair does
not create or infer M24/M25 completion tags.

## Verification

Tests are written and observed failing before production changes. Verification runs the directly
affected unit tests, both live MCP tests, and then the three full milestone suites named by the review.
No unrelated builds or test projects run.
