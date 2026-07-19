# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

**XamlMcp** — an MCP-based AI inspection toolkit for XAML UI frameworks (Avalonia today; WPF
design in M10 and implementation planned as M13; WinUI and MAUI investigations planned as M14 and
M15). Free and license-clean vs. Avalonia Accelerate's AI
tooling: an in-process agent NuGet package (`XamlMcp.Avalonia`, net8.0, Avalonia 11.3+/12.x)
serving UI inspection over a named pipe (JSON-RPC 2.0, hand-rolled System.Text.Json framing),
plus a stdio **MCP server** (`XamlMcp.Server`, net10.0, ModelContextProtocol SDK).
Implementation is milestone-driven; see the roadmap status table for where things stand.

## Commands

```powershell
dotnet build                 # whole solution (XamlMcp.slnx - SDK 10 XML solution format)
dotnet test                  # full suite (xunit, tests/XamlMcp.Tests, net10.0) on Avalonia 11.3.18
dotnet test -p:AvaloniaTestVersion=12.1.0   # same suite on the 12.x line - run BOTH before any commit touching Compat/
dotnet test --filter "FullyQualifiedName~LoopbackTests"                       # one test class
dotnet test --filter "FullyQualifiedName~LoopbackTests.Authenticated_Echo"    # one test
dotnet pack src/XamlMcp.Protocol -c Release   # pack one project (multi-project pack fails on this SDK)
```

Projects: `src/XamlMcp.Protocol` (net8.0, zero deps — DTOs, framing, JSON-RPC),
`src/XamlMcp.Avalonia` (net8.0), `src/XamlMcp.Server` (net10.0 exe),
`tests/XamlMcp.Tests` (net10.0), `tests/TestHost` (net10.0 exe — minimal Avalonia
app for live out-of-process tests; `--headless` switch).

## Read before working

- [docs/specs/2026-07-11-avalonia-ai-inspector-design.md](docs/specs/2026-07-11-avalonia-ai-inspector-design.md)
  (historical filename — pre-rename; Amendment A1 maps the names)
  — the authoritative design. Wherever another doc disagrees, this one wins.
- [docs/roadmap.md](docs/roadmap.md) — milestone order, status table, and **task governance**
  (execution model per milestone, definition of done, review gates). Update its status table in
  the same commit that completes the work.
- [docs/framework-feature-matrix.md](docs/framework-feature-matrix.md) — living per-framework tool,
  capability, action, observation, and Driver support; update it at milestone close.
- [docs/coding-guidelines.md](docs/coding-guidelines.md) — Avalonia/.NET-runtime style; test
  naming (`Calling_Foo_Should_Increment_Bar`); the failing-test-commit-then-fix-commit pattern
  for bug fixes.
- [docs/specs/2026-07-16-stress-test-findings.md](docs/specs/2026-07-16-stress-test-findings.md)
  — historical audit; its verified API facts are still good, its amendments are already folded
  into the design.

## The one concept everything hinges on (design §3.1)

Avalonia NuGet packages ship **patched reference assemblies**: members of `[PrivateApi]` types and
of `*Impl`-named interfaces are `internal` in `ref/` but **public at runtime** in `lib/`.
"Is it public in the Avalonia source?" is therefore the wrong question — ask "does it compile
against the package (ref)" and "is it invokable at runtime (lib)". Capabilities are tiered
(P = public, U = unstable-public, S = runtime-public via the Compat reflection shim), and every
Tier-S/U usage in code must carry a comment naming the Avalonia version fork it handles
(see coding-guidelines).

## Verification discipline

- `_reference/` (gitignored) holds shallow clones: `Avalonia` (master/12.x line), `Avalonia-11`
  (tag `11.3.18` — keep this pinned to the Agent's exact compile floor; an M5 review cycle chased
  a "bug" that upstream had already fixed between 11.3.9 and 11.3.18), `mcp-csharp-sdk`.
  **Grep these for ground truth instead of fetching GitHub or answering from memory** — several design decisions came from facts that contradicted plausible
  assumptions (e.g. `PopupOverlayLayer` is internal; the MCP SDK text-serializes unknown results;
  `GetRegisteredAttached` already walks base types).
- API-accessibility claims must account for the ref/lib split — check
  `_reference/Avalonia*/nukebuild/RefAssemblyGenerator.cs` semantics, not just source visibility.
- Change control: design changes are amended in the design doc **first** (with verified facts and
  `_reference/` file citations), then the milestone plan, then code.

## Workflow rules

- Work proceeds milestone-by-milestone per the roadmap: write `docs/plans/M<N>-<slug>.md`
  just-in-time, execute (subagent/inline/mixed as the status table says), then gates:
  tests green on both Avalonia lines → `/verify` end-to-end → `/code-review` + `/codex-review` on
  the cumulative diff → tag `m<N>` and update the status table in the closing commit.
- Direct commits to master; every commit compiles and passes tests (sole exception: the
  deliberate failing-test commit immediately followed by its fix). Never leave HEAD red.
- The commercial `AvaloniaUI.DiagnosticsSupport`/`DeveloperTools.exe` binaries must never be
  decompiled or referenced (design §12); all reverse-engineering knowledge comes from the
  open-source clones in `_reference/`.
