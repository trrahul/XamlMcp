# M28 Release Readiness Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn the shipped preview into a reproducible release: verify package installation, diagnose setup, configure an MCP client, run public scenarios, expose XAML source locations, measure the inspection path, and publish the same artifacts CI proves.

**Architecture:** Keep `XamlMcp.Server` as one global tool with four commands: the existing stdio server remains the default, while `doctor`, `init`, and `run` use testable command services. The scenario runner launches a child copy of the packaged server and calls only its public MCP tools. Framework agents add source location to `props`; a shared formatter prevents absolute-path disclosure. Local release scripts build, test, prove, and publish the exact packages.

**Tech Stack:** .NET 10, C# 14, ModelContextProtocol 1.4.1, System.Text.Json, xUnit 2.9.3, PowerShell 7, BenchmarkDotNet 0.14.0, Avalonia 11.3.18/12.1, WPF, WinUI, and .NET MAUI.

## Global Constraints

- Preserve protocol version 2. All wire changes in this milestone are additive, null-omitting fields.
- Preserve `xamlmcp` with no subcommand as the stdio MCP server; MCP stdout must contain protocol traffic only.
- Treat `eng/release-packages.json` as the sole release-version and package inventory source.
- Exercise packaged `.nupkg` files through the public MCP protocol. Project-reference-only tests cannot satisfy release proof.
- Run Avalonia gates against 11.3.18 and 12.1.x. Run WPF, WinUI, MAUI Windows, and MAUI Android consumer gates on their supported hosts.
- Keep authentication, current-user-only pipes, request/response caps, typed failures, and serialized dispatch semantics unchanged.
- Never emit an absolute XAML source path by default. Emit a path relative to an approved root or only the leaf file name.
- Never put tokens, pipe names, unrestricted exception text, absolute developer paths, or client configuration contents in release artifacts.
- Keep `.research/`, `_reference/`, `artifacts/`, and `BenchmarkDotNet.Artifacts/` ignored. Never stage or commit them.
- Follow the repository's direct-to-master, TDD, small-commit, both-Avalonia-line, live verify, review, and milestone-tag rules.
- Do not close the WPF race from repeated green runs. Close it only with captured evidence, a root cause, and a regression test.
- Do not add a sleep as the WPF fix. A positive settle value is a diagnostic experiment only.
- Do not add a performance gate until five equivalent local runs have coefficient of variation at or below 10% for the gated measurement.

## What “release proof” means

Release proof is the evidence bundle from a clean, package-only run. It proves that a user can install the documented packages and server, register a real MCP client, discover and attach to an instrumented app, execute the public scenario, and reproduce the exact NuGet artifacts identified by checksums. A green test run from this checkout is necessary but is not release proof.

The accepted bundle contains `result.json`, redacted `doctor.json`, scenario reports and requested images, TRX/test logs, all eight `.nupkg` files, `SHA256SUMS`, and the rendered MCP registry manifest. `result.json` records the commit, tag, SDK/runtime, OS image, package version, scenario schema, each consumer leg, and relative artifact paths.

## File map

| Area | Files and responsibility |
|---|---|
| CLI host | `src/XamlMcp.Server/Program.cs`, `Cli/CommandLine.cs`, `Cli/ServerApplication.cs`, `Cli/McpHostRunner.cs` — parse and dispatch commands without changing stdio behavior. |
| Doctor/init | `src/XamlMcp.Server/Doctor/*`, `src/XamlMcp.Server/Init/*` — deterministic checks and explicit client registration. |
| Scenarios | `src/XamlMcp.Server/Scenarios/*`, `scenarios/*.json` — versioned public-tool documents, MCP execution, assertions, and artifacts. |
| Source mapping | `src/XamlMcp.Protocol/PropertyDtos.cs`, `src/XamlMcp.Agent.Hosting/SourceLocations/*`, Avalonia/MAUI property services — additive DTO plus safe framework adapters. |
| Performance | `tests/XamlMcp.Benchmarks/*`, `eng/performance/*` — local microbenchmarks, scenario statistics, reviewed baselines, and later budgets. |
| Compact tree | `src/XamlMcp.Protocol/TreeDtos.cs`, `src/XamlMcp.Agent.Hosting/SemanticTreeCompactor.cs`, four tree services — explicit compact projection with raw escape hatch. |
| Release | `eng/release/*`, packaging/live tests, `docs/preview-release.md` — one local proof and publishing path. |

## Execution status — 2026-08-02

Implemented in the current worktree: the CLI seam and `doctor`/`init`/`run` commands; the public
Avalonia release scenario; safe Avalonia and opt-in MAUI source mapping; explicit WPF/WinUI
capability gaps; semantic trees across all agents; a bounded 10,000-node Avalonia search; a
BenchmarkDotNet inspection-path project; generic SemVer consumer validation; and an evidence-backed
WPF provider-queue regression fix.

Still required before M28 can be marked done: clean package-only install/scenario proof, local MAUI
Android execution, local NuGet publishing automation, and a successful tag dry run. Five stable
benchmark baselines have been recorded. These are release gates, not implied by implementation.

---

### Task 1: Centralize the preview version and repair the consumer proof drift `[subagent]`

Five consumer scripts still accept only `1.0.0-preview.1`, while the inventory and orchestrator use `1.0.0-preview.2`. Fix that contradiction before using those scripts as release evidence.

**Files:**
- Modify: `tests/XamlMcp.Tests/Packaging/ReleaseInventoryTests.cs`
- Modify: `tests/AvaloniaAttachProbe/run-consumer-proof.ps1`
- Modify: `tests/WpfAttachProbe/run-consumer-proof.ps1`
- Modify: `tests/WinUiAttachProbe/run-consumer-proof.ps1`
- Modify: `tests/MauiWindowsAttachProbe/run-consumer-proof.ps1`
- Modify: `tests/MauiAndroidAttachProbe/run-consumer-proof.ps1`

**Interfaces:**
- Consumes: `eng/release-packages.json` property `candidateVersion`.
- Produces: every consumer script accepts the version passed by `Invoke-ReleaseConsumers.ps1`; no consumer script owns a release literal.

- [x] **Step 1: Add the failing inventory test**

Add a test that scans the five `run-consumer-proof.ps1` files and rejects `preview.1`, `preview.2`, or any other hard-coded prerelease literal. It must also assert that each parameter uses this safe SemVer pattern:

```csharp
const string semVerPattern = @"\^\\d\+\\.\\d\+\\.\\d\+(\?:-\[0-9A-Za-z.\-\]\+\)\?\$";
Assert.DoesNotContain("preview.1", script, StringComparison.Ordinal);
Assert.DoesNotContain("preview.2", script, StringComparison.Ordinal);
Assert.Contains("^\\d+\\.\\d+\\.\\d+(?:-[0-9A-Za-z.-]+)?$", script, StringComparison.Ordinal);
```

- [x] **Step 2: Prove the test fails for all five scripts**

Run:

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~ReleaseInventoryTests"
```

Expected: FAIL naming each script that pins `1.0.0-preview.1`.

- [x] **Step 3: Replace the five pinned validators**

Use the same validator in each script:

```powershell
[Parameter(Mandatory)]
[ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')]
[string] $PackageVersion,
```

Do not read the inventory inside a consumer script; the release orchestrator already passes the selected version.

- [ ] **Step 4: Run packaging tests and both Avalonia lines**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~Packaging"
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -p:AvaloniaTestVersion=12.1.0 --filter "FullyQualifiedName~Packaging"
```

Expected: both commands PASS.

- [ ] **Step 5: Commit**

```powershell
git add tests/XamlMcp.Tests/Packaging/ReleaseInventoryTests.cs tests/*AttachProbe/run-consumer-proof.ps1
git commit -m "fix(release): use inventory version in consumer proofs"
```

### Task 2: Root-cause the WPF invoke race with resumable evidence `[inline]`

This task is an investigation gate. Use `superpowers:systematic-debugging` while executing it. The gate ends only when evidence identifies one boundary: provider dispatch, endpoint dispatch, observation settling, fixture state, or process/test interference. Record the finding before changing product synchronization.

**Files:**
- Create: `tests/XamlMcp.Wpf.Tests/Live/WpfInvokeEvidence.cs`
- Create: `eng/test/Invoke-WpfInvokeStress.ps1`
- Create: `docs/specs/2026-08-02-wpf-invoke-race.md`
- Modify: `tests/XamlMcp.Wpf.Tests/Live/LiveWpfControlMatrixTests.cs`
- Modify only after evidence identifies the boundary: `src/XamlMcp.Wpf/Interaction/WpfActionService.cs`, `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`, `src/XamlMcp.Wpf/Dispatch/WpfDispatcher.cs`, or `tests/XamlMcp.Wpf.Tests/Live/WpfSampleMcpFixture.cs`

**Interfaces:**
- Produces: `WpfInvokeEvidence` with `RunId`, `Pid`, `ManagedThreadId`, `DispatcherSequence`, `SnapshotId`, `NodeId`, `StartedUtc`, `CompletedUtc`, `ActionJson`, `BeforeText`, and `AfterText`.
- Produces: `Invoke-WpfInvokeStress.ps1 -Iterations <int> -Scope Isolated|Project|SolutionLoad -OutputDirectory <path>`.
- Produces: a regression test named for the established cause, not for a guessed delay.

- [ ] **Step 1: Capture the failing cell's complete evidence**

Change the first invoke cell so it retains the action response and writes one bounded JSON record only on failure:

```csharp
var before = await Prop("counterText", "Text");
var action = await ActionWithEvidence("incrementButton", "invoke");
var after = await Prop("counterText", "Text");
Assert.True(
    after == (int.Parse(before, CultureInfo.InvariantCulture) + 1)
        .ToString(CultureInfo.InvariantCulture),
    WpfInvokeEvidence.Format(_fixture.ProcessId, before, after, action));
```

Cap serialized action evidence at 64 KiB and redact discovery paths, tokens, and pipe names.

- [ ] **Step 2: Add the stress driver**

The script runs the exact test 100 times isolated, the WPF project 25 times, and the solution-load case 25 times. For `SolutionLoad`, start a parallel `dotnet test XamlMcp.slnx --no-restore` process, then run the exact WPF test; stop only the process the script started. Write TRX files below the explicit output directory.

```powershell
pwsh eng/test/Invoke-WpfInvokeStress.ps1 -Iterations 100 -Scope Isolated -OutputDirectory artifacts/wpf-race/isolated
pwsh eng/test/Invoke-WpfInvokeStress.ps1 -Iterations 25 -Scope Project -OutputDirectory artifacts/wpf-race/project
pwsh eng/test/Invoke-WpfInvokeStress.ps1 -Iterations 25 -Scope SolutionLoad -OutputDirectory artifacts/wpf-race/load
```

- [ ] **Step 3: Run the settle experiment without treating it as a fix**

Run the same three scopes with `settleMs=0` and `settleMs=100`. Record failure counts, dispatcher sequence, and action/props timestamps in the spec. Revert the experimental test parameter before the product fix.

- [x] **Step 4: Write the evidence-backed contract**

The spec must state: exact reproduction command, observed failure count, event ordering, root cause, why isolated runs differed, the synchronization guarantee users receive, and the regression test that proves it. Use one of these dispositions and include its evidence:

```text
provider dispatch     -> complete action only after provider-enqueued UI work crosses a dispatcher sentinel
endpoint dispatch     -> preserve FIFO ordering across action and following props calls
observation settling  -> correct zero-settle semantics without adding a fixed delay
fixture state         -> isolate/reset the mutable sample state before each matrix test
process interference  -> remove the shared external resource and retain the public contract
```

- [x] **Step 5: Add the failing regression test, then implement the smallest boundary fix**

Run the new regression test before production changes and capture its failure. Implement only the disposition recorded in the spec. A dispatcher sentinel must be asynchronous and awaited from `WpfInspectorEndpoint`; it must never block the WPF UI thread waiting on its own queue.

- [ ] **Step 6: Re-run all three stress scopes**

Expected: zero failures, with the diagnostic record still capable of explaining any future failure. Repeated green runs satisfy this step only because Steps 1–5 already established and fixed the cause.

- [ ] **Step 7: Run WPF and solution gates**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj
dotnet test XamlMcp.slnx --no-restore
```

Expected: PASS, with existing documented skips only.

- [ ] **Step 8: Commit the diagnosis and fix**

```powershell
git add docs/specs/2026-08-02-wpf-invoke-race.md eng/test/Invoke-WpfInvokeStress.ps1 tests/XamlMcp.Wpf.Tests/Live src/XamlMcp.Wpf
git commit -m "fix(wpf): synchronize invoke postconditions"
```

### Task 3: Split the stdio server into a testable command application `[subagent]`

**Files:**
- Create: `src/XamlMcp.Server/Cli/CommandLine.cs`
- Create: `src/XamlMcp.Server/Cli/ServerApplication.cs`
- Create: `src/XamlMcp.Server/Cli/McpHostRunner.cs`
- Create: `tests/XamlMcp.Tests/Cli/CommandLineTests.cs`
- Create: `tests/XamlMcp.Tests/Cli/ServerApplicationTests.cs`
- Modify: `src/XamlMcp.Server/Program.cs`

**Interfaces:**
- Produces: `internal enum ServerCommandKind { Serve, Doctor, Init, Run, Version, Help }`.
- Produces: `internal sealed record ServerCommandInvocation(ServerCommandKind Kind, string[] Arguments)`.
- Produces: `internal static ServerCommandInvocation CommandLine.Parse(string[] args)`.
- Produces: `internal interface ICommandHandler { Task<int> RunAsync(string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken); }`.
- Produces: `internal sealed class McpHostRunner : ICommandHandler` containing the current host setup.

- [x] **Step 1: Write parser tests**

Cover empty arguments, existing server options, explicit `serve`, `doctor`, `init`, `run`, `--version`, `--help`, and an unknown command. Empty arguments and a leading server option such as `--enable-driver` must select `Serve` and preserve every argument.

```csharp
[Theory]
[InlineData(ServerCommandKind.Serve)]
[InlineData(ServerCommandKind.Serve, "--enable-driver")]
[InlineData(ServerCommandKind.Doctor, "doctor", "--json")]
[InlineData(ServerCommandKind.Run, "run", "scenario.json")]
public void Parse_Should_Select_The_Command(ServerCommandKind expected, params string[] args)
    => Assert.Equal(expected, CommandLine.Parse(args).Kind);
```

- [x] **Step 2: Prove the tests fail**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~Cli"
```

Expected: FAIL because the CLI types do not exist.

- [x] **Step 3: Move the existing host composition unchanged**

`McpHostRunner.RunAsync` must build the same `IDriverHost`, `AndroidServerOptions`, `AgentSession`, MCP server info, stdio transport, and tool registrations now in `Program.cs`. Do not add console output.

- [x] **Step 4: Implement dispatch and stable exit codes**

Use this contract:

```csharp
internal static class ExitCodes
{
    public const int Success = 0;
    public const int Failure = 1;
    public const int Usage = 2;
    public const int Connection = 3;
    public const int ScenarioFailed = 4;
}
```

Unknown commands write one line to stderr and return `Usage`. `--version` writes only the informational version. `--help` writes command names and directs users to `xamlmcp <command> --help`.

- [x] **Step 5: Reduce `Program.cs` to one call**

```csharp
return await ServerApplication.CreateDefault()
    .RunAsync(args, Console.Out, Console.Error, CancellationToken.None);
```

- [ ] **Step 6: Run CLI, MCP contract, and live smoke tests**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~Cli|FullyQualifiedName~Mcp"
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~LiveMcpTests"
```

Expected: PASS; the live test proves the default command still speaks MCP.

- [ ] **Step 7: Commit**

```powershell
git add src/XamlMcp.Server/Program.cs src/XamlMcp.Server/Cli tests/XamlMcp.Tests/Cli
git commit -m "refactor(server): add testable command host"
```

### Task 4: Add deterministic `xamlmcp doctor` diagnostics `[inline]`

**Files:**
- Create: `src/XamlMcp.Server/Doctor/DoctorModels.cs`
- Create: `src/XamlMcp.Server/Doctor/DoctorCommand.cs`
- Create: `src/XamlMcp.Server/Doctor/DoctorChecks.cs`
- Create: `src/XamlMcp.Server/Doctor/DoctorRenderer.cs`
- Create: `tests/XamlMcp.Tests/Doctor/DoctorCommandTests.cs`
- Create: `tests/XamlMcp.Tests/Doctor/DoctorLiveTests.cs`
- Modify: `src/XamlMcp.Server/Cli/ServerApplication.cs`

**Interfaces:**
- Produces: `internal enum DoctorState { Pass, Warning, Fail }`.
- Produces: `internal sealed record DoctorCheck(string Id, DoctorState State, string Message, string? Remediation = null)`.
- Produces: `internal sealed record DoctorReport(int SchemaVersion, string ServerVersion, IReadOnlyList<DoctorCheck> Checks)`.
- Produces: `doctor [--json] [--instance <id>|--pid <pid>] [--android] [--source-name <name>]`.

- [x] **Step 1: Write deterministic unit cases**

Use fakes for catalogs, connections, driver status, environment, and ADB. Pin these outcomes:

```text
runtime major >= 10                         pass
discovery directory readable               pass
no discovered app                          warning + start/instrument remediation
dead discovery record                      warning + stale-record remediation
attach authentication/protocol mismatch    fail + package-version remediation
Driver requested on non-Windows            fail + platform remediation
ADB requested but executable absent        fail + install/platform-tools remediation
source flag false                           warning + framework-specific enablement text
```

- [x] **Step 2: Prove the tests fail**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~Doctor"
```

Expected: FAIL because the doctor command does not exist.

- [x] **Step 3: Implement the check pipeline**

Run checks in fixed ID order: `runtime`, `server-version`, `discovery-directory`, `desktop-instances`, optional `attachment`, optional `source-location`, optional `driver`, optional `adb`. Continue after failures when later checks can run safely. Do not create a discovery sentinel file.

- [x] **Step 4: Implement human and JSON renderers**

Human output uses one line per check: `[PASS]`, `[WARN]`, or `[FAIL]`, followed by remediation on the next indented line. JSON uses `InspectorJson.Options`. Both renderers pass output through the existing release redaction vocabulary; neither includes discovery tokens, pipe names, full environment dumps, or absolute paths.

- [x] **Step 5: Implement attached source probing**

When `--source-name` is present, require an attachment selector, call public `search` by `name`, require one match, then call public `props`. A missing `sourceLocation` field is a warning. The remediation is:

```text
Avalonia: build Debug or set AvaloniaXamlCreateSourceInfo=true.
MAUI: enable Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics or set ENABLE_XAML_DIAGNOSTICS_SOURCE_INFO=1 before XAML objects are created.
WPF/WinUI: source mapping is not supported by this release.
```

- [x] **Step 6: Add a broken-host live test**

Create a discovery entry for a live test process with an invalid token or unreachable pipe. Run `doctor --json --pid <pid>` and assert `attachment` is `fail`, the output contains remediation, and the output omits the token and pipe name.

- [x] **Step 7: Run unit and live tests**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~Doctor"
```

Expected: PASS. JSON reports with warnings return 0; any failed check returns 1; invalid arguments return 2.

- [ ] **Step 8: Commit**

```powershell
git add src/XamlMcp.Server/Doctor src/XamlMcp.Server/Cli/ServerApplication.cs tests/XamlMcp.Tests/Doctor
git commit -m "feat(cli): add doctor diagnostics"
```

### Task 5: Add explicit, non-shelling `xamlmcp init` client registration `[inline]`

`init` configures an MCP client; it does not edit application projects or reinstall agent packages. The user must choose the client and scope. The implementation passes an argument array to a process API and never builds a shell command string.

**Files:**
- Create: `src/XamlMcp.Server/Init/InitModels.cs`
- Create: `src/XamlMcp.Server/Init/InitCommand.cs`
- Create: `src/XamlMcp.Server/Init/McpClientConfigurator.cs`
- Create: `src/XamlMcp.Server/Processes/IProcessRunner.cs`
- Create: `src/XamlMcp.Server/Processes/ProcessRunner.cs`
- Create: `tests/XamlMcp.Tests/Init/InitCommandTests.cs`
- Modify: `src/XamlMcp.Server/Cli/ServerApplication.cs`

**Interfaces:**
- Produces: `internal enum McpClientKind { Claude, Codex }` and `internal enum McpRegistrationScope { Project, User }`.
- Produces: `internal sealed record InitRequest(McpClientKind Client, McpRegistrationScope Scope, string ServerCommand, IReadOnlyList<string> ServerArguments, bool DryRun)`.
- Produces: `internal sealed record ProcessSpec(string FileName, IReadOnlyList<string> Arguments, string? WorkingDirectory = null, IReadOnlyDictionary<string,string?>? Environment = null)`.
- Produces: `init --client claude|codex --scope project|user [--transport dnx|global] [--version <version>] [--dry-run]`.

- [x] **Step 1: Write exact command-construction tests**

Pin the documented preview forms. `dnx` is the default transport and uses the inventory version; global transport uses `xamlmcp` with no version argument.

```text
claude/user/dnx -> claude mcp add --scope user xamlmcp -- dnx XamlMcp.Server@<version>
codex/user/dnx  -> codex mcp add xamlmcp -- dnx XamlMcp.Server@<version>
claude/project  -> claude mcp add --scope project xamlmcp -- <server command...>
codex/project   -> run with the requested project as WorkingDirectory; never synthesize a user path
```

Assert each argument separately so spaces and metacharacters cannot become shell syntax.

- [x] **Step 2: Add refusal and dry-run tests**

Require both `--client` and `--scope`. Reject an unknown client, version, or transport with exit 2. `--dry-run` must print the redacted executable/argument array and make zero process calls. A client executable not found returns exit 1 with its install remediation.

- [x] **Step 3: Prove the tests fail**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~Init"
```

Expected: FAIL because the init types do not exist.

- [x] **Step 4: Implement process execution without a shell**

Use `ProcessStartInfo.ArgumentList`, `UseShellExecute = false`, redirected stdout/stderr, a 30-second timeout, and cancellation. Return bounded stdout/stderr of at most 64 KiB each. Kill only the process instance started by this call when cancellation or timeout occurs.

- [x] **Step 5: Implement client configuration**

Read the default version from `eng/release-packages.json` when running from the checkout and from the server assembly informational version when installed. Refuse a requested version that differs from the running stable/prerelease package unless `--transport global` is selected. Preserve the client CLI's nonzero exit code as a failed result; do not retry or overwrite an existing entry automatically.

- [x] **Step 6: Run tests and a dry run**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~Init|FullyQualifiedName~ProcessRunner"
dotnet run --project src/XamlMcp.Server -- init --client codex --scope user --transport dnx --dry-run
```

Expected: tests PASS; dry-run prints the exact `codex mcp add` argument vector and changes no client configuration.

- [ ] **Step 7: Commit**

```powershell
git add src/XamlMcp.Server/Init src/XamlMcp.Server/Processes src/XamlMcp.Server/Cli/ServerApplication.cs tests/XamlMcp.Tests/Init
git commit -m "feat(cli): configure MCP clients with init"
```

### Task 6: Add the source-location wire contract and path policy `[subagent]`

**Files:**
- Create: `src/XamlMcp.Agent.Hosting/SourceLocations/SourceLocationFormatter.cs`
- Create: `tests/XamlMcp.Tests/Hosting/SourceLocationFormatterTests.cs`
- Modify: `src/XamlMcp.Protocol/PropertyDtos.cs`
- Modify: `tests/XamlMcp.Tests/Protocol/DtoSerializationTests.cs`
- Modify: `tests/XamlMcp.Tests/Protocol/InteractionDtoTests.cs`

**Interfaces:**
- Produces: `public sealed record SourceLocationDto(string Source, int Line, int Column, bool PathRedacted)`.
- Changes: `PropsResult(..., IReadOnlyList<CommandSlotDto> CommandSlots, SourceLocationDto? SourceLocation = null)`.
- Produces: `public static SourceLocationDto? SourceLocationFormatter.Format(Uri? sourceUri, int line, int column, string? configuredRoot = null, string? workingDirectory = null)`.
- Uses: capability key `props.sourceLocation` in the existing `CapabilitiesDto.Tools` dictionary.

- [x] **Step 1: Pin the additive JSON shape**

Add `sourceLocation` to the reflected `PropsResult` property list and add a round-trip test:

```csharp
var source = new SourceLocationDto("Views/MainView.axaml", 12, 9, false);
var json = JsonSerializer.Serialize(new PropsResult([], [], [], source), InspectorJson.Options);
Assert.Contains("\"sourceLocation\":{\"source\":\"Views/MainView.axaml\",\"line\":12,\"column\":9,\"pathRedacted\":false}", json);
```

Also assert that a null source location is omitted, preserving old clients.

- [x] **Step 2: Write path-policy tests**

Cover Windows and Unix separators, a file inside the configured root, a file outside it, a relative URI, an `avares:` URI, invalid line/column values, `..` traversal, and roots that only share a string prefix. Pin these results:

```text
inside approved root  -> forward-slash relative path, PathRedacted=false
outside approved root -> leaf file name, PathRedacted=true
safe non-file URI     -> normalized URI, PathRedacted=false
missing URI or line<1 or column<1 -> null
```

- [x] **Step 3: Prove the tests fail**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~SourceLocation|FullyQualifiedName~DtoSerializationTests"
```

Expected: FAIL because the DTO and formatter do not exist.

- [x] **Step 4: Implement canonical containment**

For file URIs, canonicalize the candidate and approved root with `Path.GetFullPath`, compute `Path.GetRelativePath`, and accept the relative path only when it is neither rooted nor `..` nor prefixed by `..` plus a directory separator. If no configured root exists, use a working directory only when it contains the file. Catch URI/path format exceptions and return the leaf file name when possible.

- [x] **Step 5: Read the approved root without leaking it**

Framework adapters pass `Environment.GetEnvironmentVariable("XAML_MCP_SOURCE_ROOT")` and `Environment.CurrentDirectory` to the formatter. The formatter never returns either root itself. `doctor` may report that the override is set and valid, but never its value.

- [x] **Step 6: Run protocol and formatter tests**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~SourceLocation|FullyQualifiedName~Protocol"
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -p:AvaloniaTestVersion=12.1.0 --filter "FullyQualifiedName~SourceLocation|FullyQualifiedName~Protocol"
```

Expected: PASS on both Avalonia lines.

- [ ] **Step 7: Commit**

```powershell
git add src/XamlMcp.Protocol/PropertyDtos.cs src/XamlMcp.Agent.Hosting/SourceLocations tests/XamlMcp.Tests/Hosting/SourceLocationFormatterTests.cs tests/XamlMcp.Tests/Protocol
git commit -m "feat(protocol): add safe XAML source locations"
```

### Task 7: Expose Avalonia source locations through `props` `[subagent]`

**Reference evidence:**
- `_reference/Avalonia-11/src/Markup/Avalonia.Markup.Xaml/Diagnostics/XamlSourceInfo.cs`
- `_reference/Avalonia-11/packages/Avalonia/AvaloniaBuildTasks.targets`
- `_reference/Avalonia/src/Markup/Avalonia.Markup.Xaml/Diagnostics/XamlSourceInfo.cs`
- `_reference/Avalonia/packages/Avalonia/AvaloniaBuildTasks.targets`

**Files:**
- Create: `src/XamlMcp.Avalonia/Values/AvaloniaSourceLocationProvider.cs`
- Create: `tests/XamlMcp.Tests/Values/AvaloniaSourceLocationTests.cs`
- Modify: `src/XamlMcp.Avalonia/Values/PropertyService.cs`
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs`
- Modify: `tests/XamlMcp.Tests/InspectorServiceTests.cs`
- Modify: `samples/SampleApp/MainWindow.axaml`
- Modify: `tests/XamlMcp.Tests/EndToEnd/LiveMcpTests.cs`

**Interfaces:**
- Produces: `internal static SourceLocationDto? AvaloniaSourceLocationProvider.Get(object node)` using public `Avalonia.Markup.Xaml.Diagnostics.XamlSourceInfo.GetXamlSourceInfo`.
- Produces: `CapabilitiesDto.Tools["props.sourceLocation"] = true` on both supported Avalonia lines.
- Produces: `PropsResult.SourceLocation` for XAML-created nodes when compiler metadata exists.

- [x] **Step 1: Write unit tests against attached source metadata**

Create a control, attach an `XamlSourceInfo(12, 9, <path>)`, call `props`, and assert the formatted file, line, column, and redaction flag. Add a control with no metadata and assert `sourceLocation` is omitted without failing property enumeration.

- [ ] **Step 2: Prove the test fails on both Avalonia lines**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~AvaloniaSourceLocation"
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -p:AvaloniaTestVersion=12.1.0 --filter "FullyQualifiedName~AvaloniaSourceLocation"
```

Expected: FAIL because `PropertyService` does not populate the field.

- [x] **Step 3: Implement the public API adapter**

Use the public getter directly; do not add reflection or a compatibility shim. Catch only path-format failures in the shared formatter. An exception from `GetXamlSourceInfo` is a framework defect and should remain visible in tests.

- [x] **Step 4: Advertise support and preserve null semantics**

Add `props.sourceLocation=true` beside the existing `props.complete`/feature flags. Capability means this agent can return the field. A null field means the selected runtime node has no compiler metadata, commonly because the app is a Release build.

- [ ] **Step 5: Prove a compiled sample node maps live**

Use an existing named XAML-created control such as `incrementButton`. The live MCP test calls `search`, then `props`, and asserts the returned source ends in `MainWindow.axaml` with positive line and column values. Do not assert an absolute checkout path.

- [ ] **Step 6: Run both-line unit and live tests**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --filter "FullyQualifiedName~SourceLocation|FullyQualifiedName~LiveMcpTests"
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -p:AvaloniaTestVersion=12.1.0 --filter "FullyQualifiedName~SourceLocation|FullyQualifiedName~LiveMcpTests"
```

Expected: PASS; Debug builds report source data and outputs contain no absolute repository root.

- [ ] **Step 7: Commit**

```powershell
git add src/XamlMcp.Avalonia tests/XamlMcp.Tests samples/SampleApp/MainWindow.axaml
git commit -m "feat(avalonia): map runtime nodes to XAML source"
```

### Task 8: Expose capability-gated MAUI source locations `[inline]`

**Reference evidence:**
- `_reference/maui/src/Core/src/VisualDiagnostics/VisualDiagnostics.cs`
- `_reference/maui/src/Core/src/VisualDiagnostics/SourceInfo.cs`
- `_reference/maui/src/Core/src/RuntimeFeature.cs`

**Files:**
- Create: `src/XamlMcp.Maui/Values/MauiSourceLocationProvider.cs`
- Create: `tests/XamlMcp.Maui.Tests/Values/MauiSourceLocationTests.cs`
- Modify: `src/XamlMcp.Maui/Values/MauiPropertyService.cs`
- Modify: `src/XamlMcp.Maui/MauiInspectorEndpoint.cs`
- Modify: `tests/XamlMcp.Maui.Tests/MauiCapabilityTests.cs`
- Modify: `samples/MauiSampleApp/MainPage.xaml`
- Modify: `tests/XamlMcp.Maui.Tests/Live/LiveMauiWindowsPackageConsumerTests.cs`

**Interfaces:**
- Produces: `internal static bool MauiSourceLocationProvider.DiagnosticsEnabled()`.
- Produces: `internal static SourceLocationDto? MauiSourceLocationProvider.Get(object node)` using public `Microsoft.Maui.VisualDiagnostics.GetSourceInfo`.
- Produces: `CapabilitiesDto.Tools["props.sourceLocation"]` equal to the diagnostics enablement state captured when the endpoint is created.

- [ ] **Step 1: Pin MAUI's enablement rules**

Tests must cover the exact public runtime switches and environment override:

```text
Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics=true -> enabled
Microsoft.Maui.RuntimeFeature.EnableDiagnostics=true and no specific override -> enabled
ENABLE_XAML_DIAGNOSTICS_SOURCE_INFO=1 -> enabled
all absent or false -> disabled
```

The provider reads these settings; it must not reflect the internal `VisualDiagnostics.IsEnabled` or `RuntimeFeature` type.

- [x] **Step 2: Write source and absence tests**

Enable diagnostics before registering source info, call `VisualDiagnostics.RegisterSourceInfo`, then assert `props` returns the safe DTO. Add disabled and enabled-without-node-metadata cases. Disabled capability is false; enabled missing metadata omits the field.

- [x] **Step 3: Prove the tests fail**

```powershell
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj --filter "FullyQualifiedName~MauiSourceLocation|FullyQualifiedName~MauiCapability"
```

Expected: FAIL because the adapter and capability key do not exist.

- [x] **Step 4: Implement the provider and property integration**

Call `VisualDiagnostics.GetSourceInfo(node)` directly. Pass `SourceUri`, `LineNumber`, and `LinePosition` through the shared formatter. Capture the enabled state during composition and inject it into `MauiPropertyService`; do not let tests mutate global switches after endpoint construction.

- [ ] **Step 5: Add a package-consumer proof**

Launch the MAUI Windows sample with `ENABLE_XAML_DIAGNOSTICS_SOURCE_INFO=1`, select a named XAML-created control from `MainPage.xaml`, and assert public `props` reports the file name and positive coordinates. Add the inverse test with diagnostics absent and assert the capability flag is false.

- [x] **Step 6: Keep WPF and WinUI explicit**

Add `props.sourceLocation=false` to WPF and WinUI capability dictionaries and their exact-capability tests. Do not add private reflection paths for those frameworks.

- [x] **Step 7: Run MAUI, WPF, and WinUI capability tests**

```powershell
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj --filter "FullyQualifiedName~SourceLocation|FullyQualifiedName~Capability"
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --filter "FullyQualifiedName~Capability"
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --filter "FullyQualifiedName~Capability"
```

Expected: PASS with true only where metadata registration is enabled/supported.

- [ ] **Step 8: Commit**

```powershell
git add src/XamlMcp.Maui src/XamlMcp.Wpf src/XamlMcp.WinUI tests/XamlMcp.Maui.Tests tests/XamlMcp.Wpf.Tests tests/XamlMcp.WinUI.Tests samples/MauiSampleApp/MainPage.xaml
git commit -m "feat(maui): expose diagnostic XAML source locations"
```

### Task 9: Add the public scenario runner and release scenario `[inline]`

- [x] Preserve no-subcommand stdio behavior behind a testable CLI dispatcher.
- [x] Add schema-versioned scenario documents, bounded reports, typed error capture, and image artifacts.
- [x] Run scenarios through the public MCP client and tool surface.
- [x] Check in an Avalonia scenario covering inspect, mutate, action, wait, and screenshot evidence.
- [ ] Prove that scenario against a clean package-only consumer and preserve its evidence bundle.

### Task 10: Add semantic trees and measured inspection benchmarks `[inline]`

- [x] Add an explicit `raw|semantic` tree profile without changing the raw default.
- [x] Preserve roots, named nodes, and nodes with key properties; report omission counts.
- [x] Integrate the projection in Avalonia, WPF, WinUI, and MAUI.
- [x] Copy CDP's BenchmarkDotNet structure: memory diagnosis, baseline comparisons, and handwritten controls.
- [x] Benchmark fingerprint/serialization at 100, 500, 1,000, and 10,000 nodes; do not mislabel the 10,000-node case as a tree-response case.
- [x] Record five stable local baselines before defining a regression budget.

### Task 11: Bound Avalonia search and close the WPF action race `[inline]`

- [x] Replace recursive search with cycle-safe iterative traversal capped at 10,000 visited nodes.
- [x] Reproduce the WPF queued-provider action with `settleMs=0` in a focused regression test.
- [x] Establish a dispatcher queue-order boundary at `Background` priority instead of sleeping.
- [x] Record root cause and resumable evidence in `docs/specs/2026-08-02-wpf-invoke-race.md`.
- [x] Run the original live failing matrix cell once on a desktop-enabled host.

### Task 12: Establish local platform gates `[inline]`

- [x] Keep build, test, package proof, and publishing automation local; this repository does not use hosted CI.
- [ ] Run MAUI Android live fixtures locally on API 24 and API 26+ emulators.
- [x] Preserve bounded diagnostics below the ignored local release artifact directory.
- [ ] Add a local tag publishing command that accepts only the exact previously proved packages.

### Task 13: Produce release proof and close M28 `[inline]`

- [ ] Install all packages into clean consumers from the candidate feed.
- [ ] Run `doctor` and public scenarios against each supported consumer leg.
- [ ] Preserve redacted reports, hashes, manifests, and exact commit/package identity.
- [ ] Perform a no-publish tag dry run, review the artifact bundle, then run local NuGet publication.
- [ ] Update the roadmap and feature matrix and tag M28 only after every gate above passes.
