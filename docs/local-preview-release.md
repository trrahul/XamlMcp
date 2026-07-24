# Local preview release

`1.0.0-preview.1` is a local, unpublished candidate. The release process never pushes, tags,
uploads packages, publishes to the MCP Registry, or creates CI configuration.

## Prerequisites

- Windows x64 in an interactive desktop session.
- A stable .NET SDK from `10.0.301` through `10.0.399`.
- The `android` and `maui-windows` workloads.
- One online Android emulator at exactly API 24.
- A different online Android emulator at API 26 or later.
- A completely clean Git worktree, including untracked files.

Install or repair the required workloads explicitly:

```powershell
pwsh -NoProfile -File eng/release/Initialize-LocalReleaseEnvironment.ps1
```

Use `-WhatIf` to inspect the workload commands without changing the machine.

## Run the gate

The only accepted-candidate entry point is:

```powershell
pwsh -NoProfile -File eng/release/Invoke-LocalPreview.ps1 `
  -Version 1.0.0-preview.1 `
  -MinimumAndroidDevice <api-24-emulator-serial> `
  -FullAndroidDevice <api-26-or-later-emulator-serial>
```

The runner performs preflight, the mandatory Release build/test matrix, packs and directly
validates exactly eight packages, then runs the seven package-only consumer workflows. Every
consumer launches `XamlMcp.Server` from the current local feed through `dnx`; a second standalone
Server smoke is intentionally omitted.

## Output

Each attempt writes beneath:

```text
artifacts/releases/1.0.0-preview.1/<run-id>/
```

An accepted run contains exactly eight packages, `result.json`, `summary.md`, and an eight-line
`checksums.sha256`, plus run-local logs, TRX files, NuGet caches, and consumer results. Commands
access the run-private caches through a short temporary junction for compatibility with legacy
Windows XAML tooling; cleanup removes generated restore metadata that references the alias and
then removes only that junction.

A failed run writes failure evidence and no checksum file. Cleanup removes only resources
registered as owned by that run. Inspect `result.json` and the named gate log, correct the cause,
and start a new run; do not reuse a failed run directory.

The packages remain local. To try one, use the accepted run's `packages` directory as a NuGet
source and request version `1.0.0-preview.1`.
