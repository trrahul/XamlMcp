# Local Preview Release Design

**Status:** Approved

**Date:** 2026-07-23

**Amended:** 2026-07-23 after compatibility and repository-consistency review

## Goal

Produce one fully local, reproducible `1.0.0-preview.1` release candidate for XamlMcp. A single
local command must build, test, pack, inspect, consume, and exercise the candidate across Avalonia,
WPF, WinUI, .NET MAUI Windows, and .NET MAUI Android, then emit a self-contained evidence bundle.
Consumer-loaded packages use the lowest verified, supported framework and platform floors rather
than inheriting the release host's newest SDK targets.

The result is a candidate that is ready for a later publication decision. This design does not
publish it.

## Lean execution amendment (2026-07-24)

The final harness keeps only scripts that perform the release transaction. The large
`Test-ReleaseScripts.ps1` meta-test and its process-injection hooks are removed. Product contract
tests, direct package validation, TRX validation, and package-consumer workflows remain.

The separate packaged-Server smoke originally planned after the consumer matrix is also removed.
All seven package consumers already restore and launch the packaged `XamlMcp.Server` through
`dnx`, so a second smoke repeated the same proof without increasing release confidence.

## Non-goals

- No GitHub Actions or other CI workflow.
- No git push or release tag.
- No NuGet upload.
- No MCP Registry publication.
- No repository rename, landing page, directory submission, or stable `1.0.0` promotion.
- No physical Android-device requirement. Minimum-floor and full-fidelity Android emulator proofs
  are mandatory.
- No change to the repository's default development version, `0.1.0-dev`.
- No .NET MAUI 8 or 9 compatibility promise. The first preview targets the current .NET MAUI 10
  line.

The existing public-release work in M18 is replaced for the current milestone by this local
candidate scope. Its earlier publication design remains recoverable from git history if public
distribution is authorized later.

## Chosen approach

Use a local PowerShell release harness under `eng/release/`.

A manual checklist would be too easy to execute inconsistently, especially across eight packages,
two Avalonia compatibility lines, desktop processes, and an Android emulator. A custom MSBuild
orchestrator would handle compilation and packing but would be a poor fit for process lifetime,
ADB forwarding, MCP smoke tests, redacted evidence, and cleanup. PowerShell is already used by the
repository's package-consumer proofs and is the natural orchestration boundary on the required
Windows host.

## Candidate contract

The candidate version is exactly `1.0.0-preview.1`.

`Directory.Build.props` remains at `0.1.0-dev`. The release harness supplies the candidate version
to every pack operation and renders versioned MCP metadata into the run's staging directory.
Neither a successful nor a failed run changes tracked version files.

An accepted run must produce exactly these eight packages from one clean commit:

1. `XamlMcp.Protocol`
2. `XamlMcp.Agent.Hosting`
3. `XamlMcp.Windows.Input`
4. `XamlMcp.Avalonia`
5. `XamlMcp.Wpf`
6. `XamlMcp.WinUI`
7. `XamlMcp.Maui`
8. `XamlMcp.Server`

`eng/release-packages.json` is the dependency-ordered source of truth. Preflight fails if its
project set differs from the projects declaring `IsPackable=true`.

Compatibility floors follow these rules:

- framework-neutral and desktop consumer libraries target .NET 8, the lowest supported LTS that
  covers the implemented Avalonia, WPF, and WinUI integrations;
- the standalone Server and its private Driver payload target .NET 10 LTS because they do not load
  into consumer applications;
- `XamlMcp.WinUI` targets `net8.0-windows10.0.19041.0`, the lowest Windows SDK target verified to
  compile the implementation, while retaining Windows 10 1809 (`10.0.17763.0`) as the runtime
  minimum; the reproducible spike is recorded in
  [`docs/evidence/m18/winui-19041-build-spike.md`](../../evidence/m18/winui-19041-build-spike.md);
- `XamlMcp.Maui` targets .NET MAUI 10 and supports Android API 24 or later;
- Android API 24–25 supports inspection, mutation, actions, input, assets, and observation but
  reports screenshots as an unavailable capability; API 26 or later provides the full screenshot
  surface through `PixelCopy`;
- API 24 is the durable Android floor: .NET 10 can target API 21, but
  [.NET 11 raises its minimum to API 24](https://learn.microsoft.com/en-us/dotnet/core/compatibility/maui/11/android-minimum-api-level),
  so this preview does not make an API 21–23 promise that its next TFM would have to retract.

A higher consumer requirement is acceptable only when a used API or supported dependency requires
it and a lower-floor compatibility test proves the boundary. Test and sample projects may target
.NET 10 without raising package consumer requirements.

## Components and responsibilities

### Package inventory

`eng/release-packages.json` records each package ID and project path in dependency order. Packing,
expected-file checks, internal dependency checks, and checksum generation all consume this file.
No release script carries a second package list.

### Environment bootstrap

`eng/release/Initialize-LocalReleaseEnvironment.ps1` is an explicit, separately invoked bootstrap
command. It verifies that a stable .NET `10.0.3xx` SDK is installed, creates a temporary
`global.json` outside the tracked source tree with baseline `10.0.301` and
`rollForward: latestPatch`, and restores or installs the Android and MAUI Windows workloads
selected by the resolved patch SDK.

The bootstrap is separate because it changes machine-wide tooling. The release runner never
installs workloads, modifies the SDK, starts an emulator, or silently selects an Android device.
The repository does not gain a tracked `global.json`: ordinary development may use another
compatible SDK, while the release harness creates an ephemeral pin beneath the current run
directory and executes every release `dotnet` command from beneath that pin.

### Release runner

`eng/release/Invoke-LocalPreview.ps1` is the only command that can produce an accepted local
candidate. It:

1. validates the environment and repository state;
2. creates a unique run directory;
3. runs compilation and automated-test gates;
4. packs the eight projects into a local feed;
5. validates every package archive;
6. builds and runs fresh package consumers;
7. runs real MCP and Android emulator proofs;
8. writes sanitized evidence and package checksums.

The runner requires the caller to identify two Android emulators: one API 24 minimum-floor device
and one API 26-or-later full-fidelity device. It rejects an offline, unauthorized, physical,
wrong-API, or ambiguous device.

### Shared process helpers

Shared PowerShell helpers own external-process execution, log capture, duration measurement,
exit-code handling, redaction, path validation, and cleanup registration. Every external command
is invoked directly with an argument list; scripts do not use `Invoke-Expression`.

The helper records each command's exit code immediately. It does not depend on `$LASTEXITCODE`
after another command has run.

### MCP manifest template

A committed template describes the typed MCP Server package without a candidate version baked into
source. The runner renders it under the current run directory with both manifest version fields set
to `1.0.0-preview.1`.

M18 changes `XamlMcp.Server.csproj` to permanently declare the `DotnetTool` and `McpServer` package
types. During candidate packing, the runner supplies the rendered manifest path and the project
packs it as `.mcp/server.json`.

### Consumer proofs

The harness reuses the existing WinUI, MAUI Windows, and MAUI Android
`run-consumer-proof.ps1` scripts after parameterizing them for the current feed, version, and run
directory. WPF's existing test-driven probe becomes a package-only script. Both Avalonia
compatibility rows are new package-consumer work. The release harness coordinates all seven rows
without duplicating consumers that already exist.

## Run isolation and data flow

Every invocation creates a new directory:

```text
artifacts/releases/1.0.0-preview.1/<run-id>/
├── staging/
├── packages/
├── logs/
├── consumer-results/
├── result.json
├── summary.md
└── checksums.sha256
```

The run ID is unique and an existing directory is never reused. Package restore uses new NuGet
caches physically within the run directory. On Windows, build and consumer commands reach those
caches through a per-run junction below the OS temporary directory so legacy XAML tooling never
receives package paths beyond `MAX_PATH`. Cleanup removes generated restore and assembly-reference
metadata that points through the alias, then verifies and removes only the junction; the evidence and caches remain
owned by the run. Consumers reference only the local feed for XamlMcp packages and contain no
project references back to the repository.

The data flow is:

```text
clean commit + package inventory + manifest template
    -> preflight
    -> compilation and tests
    -> eight Release packages
    -> archive validation
    -> isolated fresh consumers
    -> MCP and Android live proofs
    -> result, summary, and checksums
```

An accepted candidate consists only of artifacts from one uninterrupted full run. Phase-specific
commands may exist for diagnosis, but their outputs cannot be combined into an accepted result.

## Preflight

Preflight verifies:

- the tracked working tree is clean;
- the operating system is Windows x64 and the session is interactive;
- the run-local ephemeral `global.json` with baseline `10.0.301` and patch roll-forward resolves a
  stable SDK `>=10.0.301` and `<10.0.400`, and the exact resolved patch is recorded;
- the selected SDK has compatible `android` and `maui-windows` workloads;
- Java, Android SDK tools, and ADB are available;
- the explicitly selected minimum-floor emulator is online, authorized, emulated, and API 24;
- the explicitly selected full-fidelity emulator is online, authorized, emulated, and API 26 or
  later;
- no current release process or test host from an earlier run is using the selected output paths;
- the candidate version is exactly `1.0.0-preview.1`;
- the package inventory matches every `IsPackable=true` source project.

NuGet restore is allowed. Publishing and registry network operations are not.

The interactive-session requirement is deliberate because the mandatory desktop Driver
choreography needs a foreground-capable input desktop. This harness cannot be moved to unattended
scheduled execution or CI without a new design that replaces or reclassifies that gate.

## Compilation and automated tests

### Release build

The complete solution builds in Release with warnings treated as errors. Every package is packed
from Release output.

### Avalonia and server

Run `XamlMcp.Tests` in Release against both supported compatibility lines:

- Avalonia `11.3.18`;
- Avalonia `12.1.0`.

The two invocations have independent logs and exit-code records.

Release Avalonia fresh consumers attach through the non-conditional `AppBuilder.AttachXamlMcp()`
path and launch with `XAML_MCP=1`. They do not call the
`Application.AttachXamlMcp()` overload, whose `[Conditional("DEBUG")]` attribute intentionally
removes a Release consumer's call site.

### Driver

Run `XamlMcp.Driver.Tests` in Release. The interactive Driver choreography is mandatory on the
local release host and must be enabled explicitly.

### WPF

WPF's public attachment method is intentionally marked `[Conditional("DEBUG")]`, so a consumer's
Release call site disappears. The current blanket Release test command contradicts that product
contract and is replaced by two complementary gates:

- run the complete WPF functional and live suite in Debug;
- run a Release contract suite that proves a Release consumer produces no discovery credential
  from the conditional call site, while reflection-level tests exercise the packaged method's
  argument validation and lifecycle behavior.

The WPF package itself is always built and packed in Release. A fresh functional consumer is built
in Debug while referencing that Release-built package.

### WinUI

Change the package target from `net8.0-windows10.0.26100.0` to the spike-verified
`net8.0-windows10.0.19041.0` floor while retaining
`SupportedOSPlatformVersion=10.0.17763.0`. Run the complete WinUI suite in Release with required
interactive gates enabled. Tests that depend on the Debug-only public sample report an explicit
Release skip; the fresh Release consumer supplies the packaged runtime proof. Add a package-only consumer targeting exactly
`net8.0-windows10.0.19041.0`; restore must prove that the package does not force the consumer to
retarget to Windows SDK `26100`.

Then repeat the credential-cleanup test enough times to detect the observed intermittent
discovery-file cleanup failure. Any recurrence fails the candidate; the runner does not retry a
failure into a pass.

### .NET MAUI

Lower the Android package floor and build-transitive consumer check from API 26 to API 24. Guard
all `PixelCopy` use behind an API-26 runtime check. On API 24–25, the capability descriptor omits
screenshot support and a direct screenshot request returns the protocol's typed unavailable
result; the agent does not attempt `PixelCopy`.

Run the neutral and Windows MAUI suites in Release, followed by Android policy tests. Run the live
agent, transport, MCP, and package-consumer tests once against an API 24 emulator and once against
an API 26-or-later emulator. The API 24 lane proves the degraded screenshot contract and every
other advertised capability. The API 26+ lane proves the full screenshot surface.

Mandatory test groups must report zero unexplained skips. The optional physical-device group is
excluded from the mandatory count and is reported as intentionally out of scope.

## Package validation

The archive verifier requires:

- exactly eight `.nupkg` files and no symbol or stale packages in the candidate feed;
- package filenames and nuspec versions equal to `1.0.0-preview.1`;
- every internal XamlMcp dependency uses `1.0.0-preview.1`;
- license, README, description, repository URL, and exact repository commit metadata;
- expected assemblies and XML documentation for every target framework;
- the MAUI neutral, Windows, and Android assets plus `buildTransitive` targets;
- the MAUI package accepts an API 24 consumer and does not impose API 26 at restore or build time;
- the Server's `DotnetTool` and `McpServer` package types;
- `.mcp/server.json` with matching manifest and NuGet package versions;
- the complete Windows Driver payload inside the Server package;
- no build or pack warning.

The verifier reads package archives directly. It does not trust successful `dotnet pack` exit codes
as proof of package shape.

## Fresh-consumer matrix

Every consumer uses the isolated feed and package cache from the current run:

| Consumer | Required line or platform |
|---|---|
| Avalonia | 11.3.18; Release consumer attaches through `AppBuilder` with `XAML_MCP=1` |
| Avalonia | 12.1.0; Release consumer attaches through `AppBuilder` with `XAML_MCP=1` |
| WPF | modern .NET, Debug consumer against Release package |
| WinUI | `net8.0-windows10.0.19041.0`, self-contained unpackaged Windows x64 |
| .NET MAUI | Windows x64 |
| .NET MAUI | Android API 24 emulator, screenshots unavailable |
| .NET MAUI | Android API 26-or-later emulator, full screenshot fidelity |

Each applicable consumer must:

1. install the exact candidate package without a project reference;
2. build successfully;
3. start and publish valid discovery credentials;
4. attach through the packaged Server;
5. inspect a tree and mutate observable state;
6. prove the screenshot contract: capture a screenshot on screenshot-capable rows; on the API 24
   Android row, explicitly request a screenshot and assert the typed unavailable result;
7. exercise supported input and action paths;
8. read a packaged asset;
9. exit and remove private discovery credentials and ADB forwards.

The packaged Server is also launched from the local feed through a real MCP client. The smoke test
must perform application listing, attach, tree inspection, and one mutation through MCP rather
than calling server classes directly.

## Failure semantics and cleanup

The scripts use strict PowerShell error handling. A failed mandatory gate stops subsequent gates,
but a `finally` path always:

- terminates only processes started by the current run;
- removes only ADB forwards registered by the current run;
- removes only temporary paths proven to be below the current run directory;
- records cleanup success or failure;
- writes a partial `result.json` and `summary.md`.

Failed runs do not write `checksums.sha256` and cannot report an accepted status. The runner never
silently retries a failed test, reuses a package, or merges evidence from another run.

Logs redact discovery tokens, private credential paths, forwarded ports, and Android device
serials. A sanitized emulator API level, ABI, and model category may be retained.

## Evidence contract

`result.json` records:

- candidate version;
- exact git commit and clean-tree result;
- SDK and workload versions;
- sanitized operating-system and emulator facts;
- every gate's name, command identifier, duration, exit code, pass/fail/skip status, and log path;
- package IDs, filenames, sizes, and SHA-256 hashes;
- cleanup results;
- final `accepted` or `failed` status.

`summary.md` presents the same result for a human reviewer without secrets or machine-specific
private paths.

`checksums.sha256` is written only after every mandatory gate passes. It contains all and only the
eight accepted packages.

Generated evidence remains under the gitignored `artifacts/` tree. This avoids changing the commit
after package metadata has captured it and avoids a self-referential evidence commit.

## Documentation and milestone state

Add a maintainer-facing local release guide containing the bootstrap command, the single full-run
command, prerequisites, expected output, and failure-recovery guidance. Public installation text
remains labeled as prerelease/unpublished and does not claim that `1.0.0-preview.1` exists on
NuGet. The implementation explicitly updates
`docs/specs/2026-07-19-m19-maui-multiplatform-backbone-design.md` and
`docs/framework-feature-matrix.md` to distinguish the API 24 package floor from the API 26
screenshot floor. The completed M19 implementation plan and API-26 evidence remain unchanged as
historical records.

Rewrite `docs/plans/M18-packaging-release.md` around this local-preview scope rather than creating
a competing milestone plan. Explicitly exclude CI and publication tasks.

M18 moves from `plan written` to `in progress` when implementation starts. It reaches its local
candidate gate only when one full run is accepted. It does not claim that XamlMcp has been publicly
released.

## Acceptance criteria

The local preview candidate is ready only when one uninterrupted run proves all of the following:

1. preflight passes on a clean commit;
2. the complete Release build succeeds with no warnings;
3. every mandatory automated test group passes with no unexplained skip;
4. exactly eight valid `1.0.0-preview.1` packages are produced;
5. all package-content and metadata assertions pass;
6. all seven fresh-consumer matrix rows pass;
7. the real packaged MCP Server smoke test passes;
8. both mandatory Android emulator proofs pass and clean up;
9. every process, credential, temporary directory, and ADB forward owned by the run is cleaned up;
10. `result.json`, `summary.md`, and `checksums.sha256` agree on the version, commit, status, and
    package set.

Anything less is a failed candidate, not a partial release.
