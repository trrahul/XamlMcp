# XamlMcp release

The current release is `1.0.0`, the first stable release. Use the same version for the agent
package and the server tool.

See the [changelog](../CHANGELOG.md) for a high-level summary of changes in this release.

## Choose a package

Applications reference one framework agent:

| Package | Application target |
|---|---|
| `XamlMcp.Avalonia` | Avalonia 11.3.18 and 12.x applications targeting .NET 8 or later |
| `XamlMcp.Wpf` | Modern .NET WPF applications |
| `XamlMcp.WinUI` | Self-contained unpackaged WinUI 3 applications using Windows App SDK 2.3.1 |
| `XamlMcp.Maui` | .NET MAUI 10.0.80 applications on Windows or Android API 24+ |

These supporting libraries install transitively where needed:

- `XamlMcp.Protocol` contains the framework-neutral wire contract.
- `XamlMcp.Agent.Hosting` provides desktop discovery, authentication, and named-pipe hosting.
- `XamlMcp.Windows.Input` provides guarded Windows raw-input support.

`XamlMcp.Server` is different: it is the executable MCP server tool that connects an AI client to
an instrumented application.

## Install an agent

Choose the command for your application:

```powershell
dotnet add package XamlMcp.Avalonia --version 1.0.0
dotnet add package XamlMcp.Wpf --version 1.0.0
dotnet add package XamlMcp.WinUI --version 1.0.0
dotnet add package XamlMcp.Maui --version 1.0.0
```

Follow the framework-specific attachment example in the [README](../README.md). Agent attachment
requires an explicit diagnostic build or launch opt-in.

## Install or run the MCP server

Install the server as a global .NET tool:

```powershell
dotnet tool install --global XamlMcp.Server --version 1.0.0
```

Or run the package directly:

```powershell
dnx XamlMcp.Server@1.0.0
```

Register the pinned package directly with Claude Code or Codex:

```powershell
claude mcp add --scope user xamlmcp -- dnx XamlMcp.Server@1.0.0
codex mcp add xamlmcp -- dnx XamlMcp.Server@1.0.0
```

If you installed the global tool, replace everything after `--` with `xamlmcp`. Each client starts
the stdio server when needed; no persistent server process is required. The server lists
instrumented applications, authenticates with their per-launch credentials, and exposes the
supported tools.

The server also provides repeatable setup and diagnosis commands:

```powershell
xamlmcp init --client claude --scope user --transport global
xamlmcp init --client codex --scope user --transport dnx
xamlmcp check --json
xamlmcp check --pid 1234 --json
```

Use `--dry-run` with `init` to inspect the registration command without changing client state.
`check` returns warnings when no app is running and failures for broken runtime, discovery, or
attachment checks. Its JSON output is suitable for support bundles and does not expose discovery
paths or credentials.

## Run a release scenario

Scenario files call only the public MCP tool surface and produce a bounded JSON report:

```powershell
xamlmcp run scenarios/avalonia-release.json --pid 1234 `
  --output artifacts/scenario/report.json `
  --artifacts artifacts/scenario
```

Exit code `0` means every expectation passed; `3` means attachment failed; `4` means a scenario
expectation failed. The checked-in Avalonia scenario proves source mapping, mutation, action,
deterministic waiting, and screenshot node-map capture in one flow.

## Compact inspection output

Pass `profile: "semantic"` to `tree` to omit unnamed, keyless intermediate nodes while retaining
roots, named nodes, and nodes with key properties. The response identifies the profile and reports
both total and per-branch omission counts. The default `raw` profile is unchanged.

Avalonia `props` reports safe XAML source locations when runtime metadata is present. MAUI does the
same when diagnostics source information is enabled, for example with
`ENABLE_XAML_DIAGNOSTICS_SOURCE_INFO=1`. Paths inside the configured source root are relative;
external paths are reduced to their file name. WPF and WinUI report this capability as unavailable.

## Platform requirements

- The server tool requires the .NET 10 runtime.
- Avalonia applications require Avalonia 11.3.18 or 12.x.
- WinUI applications use the `net8.0-windows10.0.19041.0` compile target, Windows 10 1809 runtime
  floor, and an unpackaged self-contained x64 deployment.
- MAUI requires 10.0.80. Android applications require API 24+; screenshots require API 26+.
- iOS and Mac Catalyst are unsupported.
- Native dialogs and top-level window management require Windows and the server's
  `--enable-driver` option.

See the [framework feature matrix](framework-feature-matrix.md) for tool-level support.

## Verify an installation

Confirm that NuGet resolves the requested version:

```powershell
dotnet list package --include-transitive
dotnet tool list --global
```

Launch the instrumented application, then call `list-apps`, `attach`, and `tree` from the MCP
client. A successful `tree` response proves the package, server tool, discovery transport, and
authentication path work together.

### Reattach after a rebuild

After one successful direct `attach`, an agent can start a bounded replacement wait before it
rebuilds or stops the application:

```json
{
  "waitForReplacement": true,
  "timeoutMs": 20000
}
```

Replacement mode accepts no `instanceId` or `pid`. Its timeout defaults to 20 seconds and accepts
1–45 seconds. Configure the MCP client's outer tool deadline above `timeoutMs + 10000` milliseconds.
The server matches only stable discovery fields, excludes every matching instance observed during
the original attachment, authenticates the replacement's new per-launch token, and proves it can
answer one bounded read-only tree request. It does not wait for a particular screen; call
`wait-for` after attachment for application-screen readiness.

Successful attach results include `attachment.instanceId` and `attachment.replacement`. Exact
snapshot/node references from the previous process are stale by design; resolve a durable locator
against the replacement. Typed replacement failures include a machine-readable
`details.recommendedAction` and at most five credential-free candidates. XamlMcp never retries a
mutation across the process boundary.

### Correlate XAML failures to an action

Avalonia and WPF mutation results include a `failureCursor`. Pass that object unchanged to
`failures` after the action to retrieve only later binding warnings/errors and dispatcher
exceptions. Optional exact `categories` filter the result. If `truncated` is true, pass
`nextCursor` into the next call; it identifies the last delivered entry rather than the newest
recorded entry. Results omit substituted or quoted application values and exception messages, are
capped at 100 entries per call, retained for at most 512 entries, and invalidated by detach or
replacement. Capture starts only before the first mutation or `failures` query. On WPF that first
use initializes the framework's process-wide trace infrastructure, which public APIs cannot undo;
detach still removes XamlMcp's listener and restores its source level. WinUI and MAUI return
`unsupported-capability` until M38 supplies equivalent public framework evidence.

For a reproducible proof, run `check --pid <pid> --json` followed by the appropriate checked-in
scenario. Release proof means preserving the exact package version and commit, install command,
scenario report, and artifacts that demonstrate a clean consumer can install, attach, inspect,
mutate, wait for the observable result, and capture evidence.

The [CI test matrix](../eng/ci/README.md) also runs fresh package consumers. Its temporary,
framework-specific feeds are CI inputs; they do not form the complete approved release proof or
publish packages. Keep the local release proof and publishing checks below.

## Package upload order

Maintainers publish dependencies before consumers:

1. `XamlMcp.Protocol`
2. `XamlMcp.Agent.Hosting`
3. `XamlMcp.Windows.Input`
4. `XamlMcp.Avalonia`, `XamlMcp.Wpf`, `XamlMcp.WinUI`, and `XamlMcp.Maui`
5. `XamlMcp.Server`

All eight packages use the same version.

After a clean local proof and review, tag its exact commit and dry-run the local publisher:

```powershell
git tag v1.0.0
pwsh eng/release/Publish-LocalPreview.ps1 `
  -ProofDirectory artifacts/releases/1.0.0/<run-id> -WhatIf
```

For the actual push, set `NUGET_API_KEY` in the current process and rerun without `-WhatIf`.
The publisher rejects a dirty checkout, a mismatched tag or commit, changed package hashes, an
incomplete consumer matrix, and package names outside the release inventory.
