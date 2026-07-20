# M18: Packaging, Release & Distribution Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans for `[inline]`
> tasks (mixed execution; most tasks are inline because they end in USER ACTION gates or
> external verification). Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A stranger who searches for a XAML-framework MCP server finds XamlMcp, copies
version-locked install commands, and successfully inspects a running app. A public
`1.0.0-preview.N` release proves the real NuGet and MCP Registry paths; the first stable release is
`1.0.0` after that preview passes every distribution gate.

**Architecture:** Four layers. (1) *Repo and CI* — the M9-deferred workflow lands before any
public package. (2) *One package inventory* — `eng/release-packages.json` is the dependency-ordered
source of truth and CI rejects drift from `IsPackable=true`. (3) *Two-stage release* — the same
tag workflow publishes `1.0.0-preview.N` candidates and `1.0.0`; each release embeds a versioned
MCP manifest, retains its package bundle, and fails closed on NuGet collisions or network errors.
(4) *Distribution* — both the accepted preview and stable release go to the official MCP Registry;
the landing pages and directory launch happen only for `1.0.0`. There is no per-client store for
local stdio servers, so Claude Code/Codex distribution means registry discovery plus exact README
commands.

**Tech Stack:** GitHub Actions (windows-latest), .NET SDK 10.0.301 (`dnx`, `dotnet pack`),
`mcp-publisher` CLI (GitHub device-flow auth), Jekyll/Chirpy (blog repo
`D:\workspace\repos\trrahul.github.io`, site `https://www.rahultr.dev`).

## Global Constraints

- **Both Avalonia legs** before every commit touching src/tests: `dotnet test` and
  `dotnet test -p:AvaloniaTestVersion=12.1.0`; capture **per-leg exit codes immediately**
  (never gate a chained commit on `$LASTEXITCODE` after multiple dotnet commands). Tasks
  that touch only workflows/docs/blog may skip the legs but must still leave HEAD green.
- **No AI signatures/trailers in commit messages — ever.** Applies to subagents. Applies to
  the blog repo too.
- **USER ACTION** items (marked per task) need credentials or judgment only the user has:
  GitHub repo settings (rename/visibility/rulesets/environments), nuget.org Trusted
  Publishing policy + prefix reservation, `mcp-publisher login github` device flow,
  directory submissions, pushing either repo.
- **Release train:** publish `1.0.0-preview.1` first. If any public-distribution check fails,
  fix forward and publish `1.0.0-preview.2`, then `.3`, and so on. Publish `1.0.0` only after
  one preview passes every gate in Tasks 7-9. `XamlMcp.Protocol 0.1.0-preview.1` already exists
  from M6; it does not collide with this train. Local builds keep `0.1.0-dev` from
  `Directory.Build.props`.
- **Version lockstep:** every public agent install command and every server command names the same
  exact release. The agent/server protocol uses exact-match compatibility, so `--prerelease`
  without `--version` is forbidden in user-facing commands. Before each tag, commit matching
  versions in README and `.mcp/server.json`; the workflow validates them and never rewrites tracked
  content.
- **Registry identity:** server name `io.github.trrahul/xamlmcp` (GitHub device-flow auth
  grants exactly the `io.github.trrahul/*` namespace). nuget.org must render a README
  containing the HTML comment `<!-- mcp-name: io.github.trrahul/xamlmcp -->` before the
  registry accepts the publish, and nuget.org only exposes the README after post-push
  validation — construct the flat-container README URL from the candidate tag and poll it until
  200 before running `mcp-publisher publish`.
- **Pack per project** — multi-project pack fails on this SDK. The dependency-ordered inventory is
  `XamlMcp.Protocol`, `XamlMcp.Agent.Hosting`, `XamlMcp.Windows.Input`, `XamlMcp.Avalonia`,
  `XamlMcp.Wpf`, `XamlMcp.WinUI`, `XamlMcp.Maui`, `XamlMcp.Server`. `XamlMcp.Driver` and
  `XamlMcp.Driver.Contracts` remain `IsPackable=false`; their payload rides inside Server.
  `eng/release-packages.json` is the only hard-coded package list. The workflow derives preflight,
  pack, artifact-count, and push operations from it and fails when its project set differs from
  `IsPackable=true`.
- **Release CI must run windows-latest:** the Server csproj's `PackDriverPayload` target is
  `Condition="$([MSBuild]::IsOSPlatform('Windows'))"` — a Linux pack silently ships a
  driverless tool. Test legs also need Windows for `XamlMcp.Wpf.Tests`.
- **SDK/workload determinism:** `global.json` pins SDK `10.0.301` with patch roll-forward. Both
  workflows install the Android and MAUI Windows workloads explicitly; they do not assume that a
  mutable runner image contains compatible workload manifests.
- **CI safety of live tests:** desktop/driver live tests are gated by
  `DesktopFactAttribute`/`WpfDesktopFactAttribute` (`XAMLMCP_DESKTOP_TESTS=1` + interactive
  session) and auto-skip on runners. Headless TestHost e2e tests run everywhere.
- **M19 is in flight.** It also touches MAUI, Server transport, README, the feature matrix, and
  roadmap. Do not begin the preview candidate until M19 closes. During earlier M18 setup work,
  stage only the named M18 files and never sweep unrelated M19 changes into a commit.
- **User-facing install story — keep this framing everywhere:** a user touches exactly
  **two** things — one agent package in their app (`XamlMcp.Avalonia`, `XamlMcp.Wpf`,
  `XamlMcp.WinUI`, or `XamlMcp.Maui`) and one server command in their AI client
  (`dnx XamlMcp.Server@1.0.0-preview.1 --yes` for the first final-test candidate, then the exact
  accepted preview or `dnx XamlMcp.Server@1.0.0 --yes`; no install step).
  `XamlMcp.Agent.Hosting` and
  `XamlMcp.Protocol` are transitive dependencies; `XamlMcp.Windows.Input` is Windows-agent
  plumbing. Never present these three as direct user installs.
- **Promotion discipline:** final `v1.0.0` must be based on the last accepted preview. Between the
  accepted preview tag and final tag, only README/manifest version promotion plus release
  notes, evidence, and roadmap bookkeeping may change. Any source, project, workflow, package
  inventory, or other package-content change requires a new preview.
- **Public preview vs. launch:** preview packages and their Registry entry are public but labeled
  as final testing. Landing pages, directory submissions, and stable install snippets go live only
  after `1.0.0` passes its post-publish verification.
- **Decision defaults** (user can override at Task 5, nothing before Task 5 depends on
  them): recommend renaming the GitHub repo `AvaloniaAiInspector` → `xamlmcp` *before* it
  goes public (GitHub auto-redirects; directories index whatever name they first see; the
  current name misses both "mcp" and WPF). All URLs below assume the rename; if declined,
  substitute `AvaloniaAiInspector` — everything still works.

## File structure

Repo `d:\workspace\repos\AvaloniaAiInspector`:

- Create: `global.json`, `eng/release-packages.json`, `.github/workflows/ci.yml`,
  `.github/workflows/release.yml`, `src/XamlMcp.Server/.mcp/server.json`,
  `docs/evidence/m18/preview.md`
- Modify: `src/XamlMcp.Server/XamlMcp.Server.csproj` (PackageType + pack the manifest),
  `README.md` (mcp-name comment, tagline, install matrix), `docs/roadmap.md` (M18 row)

Repo `D:\workspace\repos\trrahul.github.io` (Jekyll/Chirpy, pattern precedent:
`_tabs/nodify-avalonia.md` + `nodify-avalonia/docs/*`):

- Create: `_tabs/xamlmcp.md`, `xamlmcp/docs/getting-started.md`,
  `xamlmcp/docs/clients.md`, `xamlmcp/docs/tools.md`, `xamlmcp/docs/security.md`

---

### Task 0: Preflight & plan commit `[inline]`

- [ ] Confirm ground truth still holds: `git tag --list "m1[2-4]"` (m12 exists; note m13
  tag is **missing** despite the roadmap saying M13 done — flag to user, create it at
  Task 5 push time if they confirm). Confirm `XamlMcp.Protocol` contains only
  `0.1.0-preview.1`, the other seven inventory IDs return 404, and
  `io.github.trrahul/xamlmcp` is absent from the MCP Registry.
- [ ] Create `global.json`:

```json
{
  "sdk": {
    "version": "10.0.301",
    "rollForward": "latestPatch"
  }
}
```

- [ ] Create `eng/release-packages.json` in dependency order:

```json
[
  { "id": "XamlMcp.Protocol", "project": "src/XamlMcp.Protocol/XamlMcp.Protocol.csproj" },
  { "id": "XamlMcp.Agent.Hosting", "project": "src/XamlMcp.Agent.Hosting/XamlMcp.Agent.Hosting.csproj" },
  { "id": "XamlMcp.Windows.Input", "project": "src/XamlMcp.Windows.Input/XamlMcp.Windows.Input.csproj" },
  { "id": "XamlMcp.Avalonia", "project": "src/XamlMcp.Avalonia/XamlMcp.Avalonia.csproj" },
  { "id": "XamlMcp.Wpf", "project": "src/XamlMcp.Wpf/XamlMcp.Wpf.csproj" },
  { "id": "XamlMcp.WinUI", "project": "src/XamlMcp.WinUI/XamlMcp.WinUI.csproj" },
  { "id": "XamlMcp.Maui", "project": "src/XamlMcp.Maui/XamlMcp.Maui.csproj" },
  { "id": "XamlMcp.Server", "project": "src/XamlMcp.Server/XamlMcp.Server.csproj" }
]
```
- [ ] Add the roadmap row (after M17):
  `| M18 | Packaging, release & distribution | mixed | plan revised — public preview acceptance gates stable 1.0.0 |`
- [ ] Commit the revised plan, roadmap row, SDK pin, and package inventory:
  `git add docs/plans/M18-packaging-release.md docs/roadmap.md global.json eng/release-packages.json && git commit -m "docs(m18): revise stable release and preview gates"`

---

### Task 1: CI workflow `[inline]`

**Files:** Create `.github/workflows/ci.yml`.

**Interfaces:** Produces the workflow whose **job name `test` is the check name** GitHub
exposes (checks are identified by job, not workflow, name). Merely creating the workflow
does **not** protect master — requiring the `test` check via a ruleset is a Task 5 USER
ACTION. release.yml (Task 4) duplicates the two test legs rather than depending on it.

- [ ] **Step 1: Write the workflow**

```yaml
name: CI
on:
  push:
    branches: [master]
  pull_request:

jobs:
  test:
    runs-on: windows-latest
    permissions:
      contents: read
    steps:
      - uses: actions/checkout@df4cb1c069e1874edd31b4311f1884172cec0e10 # v6
      - uses: actions/setup-dotnet@a98b56852c35b8e3190ac28c8c2271da59106c68 # v6
        with:
          dotnet-version: 10.0.301
          workloads: android, maui-windows
      - name: Test - full suite, Avalonia 11.3.x leg
        run: dotnet test -c Release
      - name: Test - full suite, Avalonia 12.x leg
        run: dotnet test -c Release -p:AvaloniaTestVersion=12.1.0
```

(Each `run:` is its own step, so per-leg exit codes gate the job natively. Desktop-gated
live tests auto-skip on the runner; headless e2e runs. **Matrix rule — framework-neutral:
one leg per supported framework-version line.** Every leg runs the whole solution —
Avalonia, WPF, and driver test projects. Today only Avalonia contributes multiple lines
(the app picks an Avalonia *package* version; we support 11.3.18+ and 12.x), so only its
  pins vary between legs. WPF is TFM-bound runtime, one line, nothing to vary. WinUI currently
  supports one tested Windows App SDK line; if it supports multiple lines later, add one full-suite
  leg per line to this same job.)

- [ ] **Step 2: Local sanity** — YAML parses: `pwsh -c "ConvertFrom-Yaml"` isn't stock;
  instead `python -c "import yaml,sys; yaml.safe_load(open('.github/workflows/ci.yml'))"`
  or eyeball indentation. Real verification is Task 6 (needs the remote).
- [ ] **Step 3: Commit** — `git add .github/workflows/ci.yml && git commit -m "ci: pin SDK workloads and run both test legs"`

---

### Task 2: Server package becomes a typed MCP server `[inline]`

**Files:** Modify `src/XamlMcp.Server/XamlMcp.Server.csproj`; create
`src/XamlMcp.Server/.mcp/server.json`.

**Interfaces:** Produces the nupkg shape nuget.org needs to tag the package "MCP Server"
and auto-generate `dnx` snippets; produces the version-committed `server.json` that Task 4
validates and Tasks 9 and 10 publish to the Registry.

- [ ] **Step 1: csproj** — inside the first `<PropertyGroup>` add, directly under
  `<PackAsTool>true</PackAsTool>`:

```xml
    <PackageType>McpServer</PackageType>
```

  and a new item group after the existing `<ItemGroup>`s:

```xml
  <ItemGroup>
    <None Include=".mcp\server.json" Pack="true" PackagePath=".mcp/" />
  </ItemGroup>
```

- [ ] **Step 2: server.json** — create `src/XamlMcp.Server/.mcp/server.json`
  (`description` must be ≤100 chars):

```json
{
  "$schema": "https://static.modelcontextprotocol.io/schemas/2025-12-11/server.schema.json",
  "name": "io.github.trrahul/xamlmcp",
  "title": "XamlMcp",
  "description": "Inspect and drive running Avalonia, WPF, WinUI, and .NET MAUI apps through MCP.",
  "version": "1.0.0-preview.1",
  "websiteUrl": "https://www.rahultr.dev/xamlmcp/",
  "repository": {
    "url": "https://github.com/trrahul/xamlmcp",
    "source": "github"
  },
  "packages": [
    {
      "registryType": "nuget",
      "registryBaseUrl": "https://api.nuget.org/v3/index.json",
      "identifier": "XamlMcp.Server",
      "version": "1.0.0-preview.1",
      "runtimeHint": "dnx",
      "transport": { "type": "stdio" }
    }
  ]
}
```

  (Before every preview candidate and final tag, compare this file with the current
  `mcp-publisher init` output and adopt a newer schema before packing.)

- [ ] **Step 3: Verify pack shape** —
  `dotnet pack src/XamlMcp.Server -c Release -o "$env:TEMP\m18pack"`, then expand the
  nupkg (it's a zip) and assert **all** of:
  - `.mcp/server.json` at package root;
  - the nuspec contains **both** `<packageType name="DotnetTool" />` and
    `<packageType name="McpServer" />`;
  - the driver payload actually shipped — these archive entries exist under
    `tools/net10.0/any/driver/`: `XamlMcp.Driver.dll`, `FlaUI.Core.dll`,
    `FlaUI.UIA3.dll`, `Interop.UIAutomationClient.dll`, `System.Management.dll`.
    (A Linux/misconfigured pack produces a *driverless* package that passes every other
    check silently — this assertion is the guard.)
- [ ] **Step 4: Both test legs** (csproj changed): run both, capture per-leg exit codes.
- [ ] **Step 5: Commit** — `git add src/XamlMcp.Server && git commit -m "feat(server): McpServer package type + embedded .mcp/server.json manifest"`

---

### Task 3: README — mcp-name, SEO tagline, per-client install matrix `[inline]`

**Files:** Modify `README.md`.

- [ ] **Step 1: mcp-name comment** — very first line of the file, above the H1:

```markdown
<!-- mcp-name: io.github.trrahul/xamlmcp -->
```

  (nuget.org renders the README as the package page; the MCP Registry verifies ownership by
  finding this comment there.)

- [ ] **Step 1.5: Packages table — separate "you install" from plumbing.** The current
  five-row table gives transitive dependencies equal weight with the two things a user
  actually touches. Restructure to:

```markdown
## Packages

You install exactly one agent package (in your app) and run one server (from your AI
client):

| You use | What it is |
|---|---|
| `XamlMcp.Avalonia` | In-process agent for Avalonia apps (net8.0, Avalonia 11.3.18+ and 12.x) |
| `XamlMcp.Wpf` | In-process agent for modern .NET WPF apps (net8.0-windows) |
| `XamlMcp.WinUI` | In-process agent for unpackaged WinUI 3 apps |
| `XamlMcp.Maui` | In-process agent for .NET MAUI apps on the platforms listed in the feature matrix |
| `XamlMcp.Server` | The `xamlmcp` MCP server your AI client launches (run via `dnx`, or install as a dotnet global tool) |

`XamlMcp.Agent.Hosting` (shared authenticated transport), `XamlMcp.Protocol` (shared JSON-RPC
contract), and `XamlMcp.Windows.Input` (Windows input plumbing) also exist on NuGet, but only as
dependencies — restore pulls them in automatically; you never install them directly.
```

- [ ] **Step 2: H1 + tagline** — replace `# XamlMcp` and the opening sentence so the literal
  search phrases appear in the first heading block:

```markdown
# XamlMcp — MCP server for Avalonia, WPF, WinUI, and .NET MAUI

An Avalonia MCP, WPF MCP, WinUI MCP, and .NET MAUI MCP toolkit: let an AI assistant inspect and
drive a **running** app you build — walk the visual/logical tree, read and write properties,
inspect styles and resources, take screenshots, synthesize input, invoke commands and automation
patterns, and observe what changed over an authenticated local transport.
```

- [ ] **Step 3: Verify `dnx` arg forwarding + live driver before publishing snippets** —
  read the projects from `eng/release-packages.json` and pack them at `1.0.0-preview.1` into a
  clean local feed. The server prints **no banner and has no custom
  `--help`** (`Program.cs` goes straight to the stdio host), so "it started" proves
  nothing — the observable contract is `tools/list`: driver tools are statically
  advertised only when `--enable-driver` produced a live driver. Using the repo's
  existing M8 `McpClient`-over-stdio e2e pattern (see
  `tests/XamlMcp.Tests/EndToEnd/`), point the client's command at
  `dnx XamlMcp.Server@1.0.0-preview.1 --source "$env:TEMP\m18feed" --yes --enable-driver`
  and assert `tools/list` contains the four driver tools
  (`dialog-wait`, `dialog-act`, `window-list`, `window-act`). If `dnx` refuses to forward
  `--enable-driver` bare, find the supported separator (`--`) and use that exact shape in
  every snippet below. Without `--enable-driver`, assert those four tools are absent; compare all
  other tool names with the enabled result so the gate does not freeze a stale total count.
- [ ] **Step 4: Replace the "Connect an AI client" install block** with a `dnx`-first
  matrix (keep `dotnet tool install --global XamlMcp.Server --version 1.0.0-preview.1` + bare
  `xamlmcp` as the version-locked global-tool fallback paragraph):

````markdown
## Connect an AI client

`1.0.0-preview.1` is the public final-test candidate. Keep the agent and server on this exact
version; the README changes to stable `1.0.0` only after the candidate passes every release gate.

Install the agent and server at the same version. For example:

```
dotnet add package XamlMcp.Avalonia --version 1.0.0-preview.1
```

The one-shot runner [`dnx`](https://learn.microsoft.com/dotnet/core/tools/dnx) ships with the
.NET 10 SDK. Append `--enable-driver` for native dialog and window management on Windows.

**Claude Code**

```
claude mcp add xamlmcp -- dnx XamlMcp.Server@1.0.0-preview.1 --yes
```

**OpenAI Codex** (note: Codex TOML is snake_case `mcp_servers`, not `mcpServers`)

```
codex mcp add xamlmcp -- dnx XamlMcp.Server@1.0.0-preview.1 --yes
```

or in `~/.codex/config.toml`:

```toml
[mcp_servers.xamlmcp]
command = "dnx"
args = ["XamlMcp.Server@1.0.0-preview.1", "--yes"]
```

**VS Code** — `.vscode/mcp.json` (or click *Configure* on the
[nuget.org package page](https://www.nuget.org/packages/XamlMcp.Server)):

```json
{
  "servers": {
    "xamlmcp": {
      "type": "stdio",
      "command": "dnx",
      "args": ["XamlMcp.Server@1.0.0-preview.1", "--yes"]
    }
  }
}
```

**Visual Studio** — create `<SOLUTIONDIR>/.mcp.json` (including the leading dot), using the same
`servers` shape as the VS Code snippet above. Visual Studio also discovers
`<SOLUTIONDIR>/.vscode/mcp.json`. Alternatively, use the package page's *Configure* button.

**Cursor** — `~/.cursor/mcp.json` (or project `.cursor/mcp.json`):

```json
{
  "mcpServers": {
    "xamlmcp": {
      "command": "dnx",
      "args": ["XamlMcp.Server@1.0.0-preview.1", "--yes"]
    }
  }
}
```

**Gemini CLI** — `~/.gemini/settings.json`, same `mcpServers` shape as Cursor.

**JetBrains (Rider) AI Assistant** — Settings → Tools → AI Assistant → Model Context Protocol
(MCP), add a STDIO server with command `dnx` and the args above.
````

- [ ] **Step 5: Version-pin note** — add an HTML comment next to the matrix:
  `<!-- release checklist: keep every agent --version and XamlMcp.Server@ pin identical -->`
- [ ] **Step 6: Commit** — `git add README.md && git commit -m "docs: mcp-name comment, SEO tagline, dnx-first per-client install matrix"`

---

### Task 4: Release workflow `[inline]`

**Files:** Create `.github/workflows/release.yml`.

**Interfaces:** Consumes `v1.0.0-preview.N` or `v1.0.0`; produces one retained package bundle and
publishes every inventory package to nuget.org. Auth is NuGet Trusted Publishing through GitHub
OIDC. A partial push never rebuilds or silently skips packages: the workflow stops, preserves the
original bundle, and requires explicit recovery from that bundle.

- [ ] **Step 1: Write the workflow**

```yaml
name: Release
on:
  push:
    tags: ['v1.0.0', 'v1.0.0-preview.*']

jobs:
  publish:
    runs-on: windows-latest
    environment: release
    permissions:
      id-token: write
      contents: read
    steps:
      - uses: actions/checkout@df4cb1c069e1874edd31b4311f1884172cec0e10 # v6
      - uses: actions/setup-dotnet@a98b56852c35b8e3190ac28c8c2271da59106c68 # v6
        with:
          dotnet-version: 10.0.301
          workloads: android, maui-windows
      - name: Validate release tag
        shell: pwsh
        run: |
          $tag = '${{ github.ref_name }}'
          if ($tag -notmatch '^v(1\.0\.0(?:-preview\.[1-9]\d*)?)$') {
            Write-Error "Tag '$tag' is not v1.0.0-preview.N or v1.0.0"; exit 1
          }
          "VERSION=$($Matches[1])" >> $env:GITHUB_ENV
      - name: Verify package inventory matches the repository
        shell: pwsh
        run: |
          $inventory = @(Get-Content eng/release-packages.json -Raw | ConvertFrom-Json)
          $declared = @($inventory.project | Sort-Object)
          $actual = @(Get-ChildItem src -Filter *.csproj -Recurse |
            Where-Object { Select-String -Path $_.FullName -Pattern '<IsPackable>true</IsPackable>' -Quiet } |
            ForEach-Object { [IO.Path]::GetRelativePath($PWD.Path, $_.FullName).Replace('\', '/') } |
            Sort-Object)
          $drift = Compare-Object $declared $actual
          if ($drift) { $drift | Format-Table | Out-String | Write-Error; exit 1 }
      - name: Verify committed public versions match the tag
        shell: pwsh
        run: |
          $manifest = Get-Content src/XamlMcp.Server/.mcp/server.json -Raw | ConvertFrom-Json
          if ($manifest.version -ne $env:VERSION -or $manifest.packages[0].version -ne $env:VERSION) {
            Write-Error 'server.json versions do not match the tag'; exit 1
          }
          $text = Get-Content README.md -Raw
          $agentIds = 'Avalonia','Wpf','WinUI','Maui'
          foreach ($id in $agentIds) {
            if ($text -notmatch "dotnet add package XamlMcp\.$id --version $([regex]::Escape($env:VERSION))") {
              Write-Error "README is missing the XamlMcp.$id $env:VERSION install pin"; exit 1
            }
          }
          $versions = @(
            [regex]::Matches($text, 'dotnet add package XamlMcp\.(?:Avalonia|Wpf|WinUI|Maui) --version ([0-9A-Za-z.-]+)') |
              ForEach-Object { $_.Groups[1].Value }
            [regex]::Matches($text, 'XamlMcp\.Server@([0-9A-Za-z.-]+)') |
              ForEach-Object { $_.Groups[1].Value }
          )
          if (-not $versions.Count -or ($versions | Where-Object { $_ -ne $env:VERSION })) {
            Write-Error "README agent/server pins must all equal $env:VERSION"; exit 1
          }
      - name: NuGet preflight - every target version must be absent
        shell: pwsh
        run: |
          $inventory = @(Get-Content eng/release-packages.json -Raw | ConvertFrom-Json)
          foreach ($pkg in $inventory) {
            try {
              $idx = Invoke-RestMethod "https://api.nuget.org/v3-flatcontainer/$($pkg.id.ToLowerInvariant())/index.json"
              if ($idx.versions -contains $env:VERSION) {
                Write-Error "$($pkg.id) $env:VERSION already exists; never rebuild or skip a published version"
                exit 1
              }
            } catch {
              $response = $_.Exception.Response
              if ($null -ne $response -and [int]$response.StatusCode -eq 404) { continue }
              throw
            }
          }
      - name: Test - full suite, Avalonia 11.3.x leg
        run: dotnet test -c Release
      - name: Test - full suite, Avalonia 12.x leg
        run: dotnet test -c Release -p:AvaloniaTestVersion=12.1.0
      - name: Pack in dependency order
        shell: pwsh
        run: |
          $inventory = @(Get-Content eng/release-packages.json -Raw | ConvertFrom-Json)
          foreach ($pkg in $inventory) {
            dotnet pack $pkg.project -c Release -p:Version=$env:VERSION -o artifacts/packages
            if ($LASTEXITCODE -ne 0) { exit 1 }
          }
      - name: Verify package set and Server payload
        shell: pwsh
        run: |
          $inventory = @(Get-Content eng/release-packages.json -Raw | ConvertFrom-Json)
          $files = @(Get-ChildItem artifacts/packages/*.nupkg)
          if ($files.Count -ne $inventory.Count) {
            Write-Error "Expected $($inventory.Count) nupkgs, found $($files.Count)"; exit 1
          }
          foreach ($pkg in $inventory) {
            $expected = "$($pkg.id).$env:VERSION.nupkg"
            if (-not (Test-Path "artifacts/packages/$expected")) {
              Write-Error "Missing $expected"; exit 1
            }
          }
          $scratch = Join-Path $env:RUNNER_TEMP 'xamlmcp-server-package'
          New-Item $scratch -ItemType Directory -Force | Out-Null
          $zip = Join-Path $env:RUNNER_TEMP 'xamlmcp-server-package.zip'
          Copy-Item "artifacts/packages/XamlMcp.Server.$env:VERSION.nupkg" $zip
          Expand-Archive $zip $scratch -Force
          if (-not (Test-Path "$scratch/.mcp/server.json")) { Write-Error 'Missing .mcp/server.json'; exit 1 }
          $packedManifest = Get-Content "$scratch/.mcp/server.json" -Raw | ConvertFrom-Json
          if ($packedManifest.version -ne $env:VERSION -or $packedManifest.packages[0].version -ne $env:VERSION) {
            Write-Error 'Packed manifest versions do not match the tag'; exit 1
          }
          [xml]$nuspec = Get-Content (Get-ChildItem $scratch/*.nuspec).FullName -Raw
          $types = @($nuspec.SelectNodes('//*[local-name()="packageType"]') | ForEach-Object { $_.name })
          foreach ($type in 'DotnetTool','McpServer') {
            if ($types -notcontains $type) { Write-Error "Missing package type $type"; exit 1 }
          }
          foreach ($name in 'XamlMcp.Driver.dll','FlaUI.Core.dll','FlaUI.UIA3.dll','Interop.UIAutomationClient.dll','System.Management.dll') {
            if (-not (Test-Path "$scratch/tools/net10.0/any/driver/$name")) { Write-Error "Missing driver payload $name"; exit 1 }
          }
      - name: Retain exact package bundle before publishing
        uses: actions/upload-artifact@330a01c490aca151604b8cf639adc76d48f6c5d4 # v5
        with:
          name: xamlmcp-${{ github.ref_name }}-packages
          path: artifacts/packages/*.nupkg
          if-no-files-found: error
          retention-days: 30
      - name: NuGet login (Trusted Publishing, OIDC)
        id: nuget-login
        uses: NuGet/login@ebc737b6fc418a6ca0073cf116ec8dc156d8b81e # v1
        with:
          user: trrahul
      - name: Push to nuget.org in dependency order
        shell: pwsh
        env:
          NUGET_API_KEY: ${{ steps.nuget-login.outputs.NUGET_API_KEY }}
        run: |
          $inventory = @(Get-Content eng/release-packages.json -Raw | ConvertFrom-Json)
          foreach ($pkg in $inventory) {
            $file = "artifacts/packages/$($pkg.id).$env:VERSION.nupkg"
            dotnet nuget push $file --api-key $env:NUGET_API_KEY --source https://api.nuget.org/v3/index.json
            if ($LASTEXITCODE -ne 0) { exit 1 }
          }
```

- [ ] **Step 2: Document partial-push recovery** — if a push fails after one or more packages
  publish, do not rerun the workflow. Download `xamlmcp-<git-ref-name>-packages` from the failed run,
  confirm its SHA-256 locally, and push only the missing files from that retained bundle. Record the
  incident and exact commands in the release notes.
- [ ] **Step 3: Commit** —
  `git add .github/workflows/release.yml && git commit -m "ci: add fail-closed preview and stable release workflow"`

---

### Task 5: Repo goes public — USER ACTION

Nothing here is scriptable with the credentials in this session; present as a checklist:

- [ ] **(USER)** Rename repo `trrahul/AvaloniaAiInspector` → `trrahul/xamlmcp`
  (recommended; GitHub redirects the old URL) — or explicitly decline, then substitute the
  old name everywhere the next step touches.
- [ ] **[inline, after the rename decision] Sweep the old repo URL out of package
  metadata and docs** — the rename otherwise ships packages whose nuspec points at the
  old name:
  - `Directory.Build.props`: `PackageProjectUrl` and `RepositoryUrl` →
    `https://github.com/trrahul/xamlmcp` (both currently say `AvaloniaAiInspector`).
  - Every absolute `github.com/trrahul/AvaloniaAiInspector` link in `README.md` (the
    samples section links at minimum) and in `src/XamlMcp.Server/.mcp/server.json`.
  - Verify: repack `dotnet pack src/XamlMcp.Server -c Release -o "$env:TEMP\m18pack2"`,
    open the nuspec, assert `repository url` and `projectUrl` contain
    `github.com/trrahul/xamlmcp` and the string `AvaloniaAiInspector` appears nowhere in
    it. Commit: `git commit -m "chore: point package metadata and docs at the renamed repo"`.
- [ ] **(USER)** `git remote set-url origin https://github.com/trrahul/xamlmcp.git` (if
  renamed), `git push origin master` (check what's ahead first:
  `git rev-list --count origin/master..master` — don't trust any count written in this
  plan, it goes stale), push the missing `m13` tag if confirmed, make the repo **public**.
- [ ] **(USER)** Repo settings: description
  `MCP server for Avalonia, WPF, WinUI, and .NET MAUI — inspect and drive running XAML apps`,
  topics: `mcp`, `model-context-protocol`, `mcp-server`, `avalonia`, `wpf`, `winui`,
  `dotnet-maui`, `xaml`, `devtools`, `dotnet`, `ai-agent`.
- [ ] **(USER)** After the first CI run completes (Task 6): create a **ruleset** on
  `master` requiring the **`test`** status check (that's the job name — GitHub identifies
  checks by job, not workflow, name). Creating the workflow alone protects nothing.
- [ ] **(USER)** nuget.org **Trusted Publishing**: create a trusted-publishing policy for
  `trrahul/xamlmcp` + workflow `release.yml`, and in GitHub create the protected
  `release` **environment** the workflow declares (restrict it to `v1.0.0` and
  `v1.0.0-preview.*` tags, with required approval). Fallback
  only if Trusted Publishing is unavailable: repo secret `NUGET_API_KEY` scoped to push
  `XamlMcp.*`, and swap the workflow's login step for the secret.
- [ ] **(USER)** GitHub Actions settings: require actions to be pinned to full commit SHAs.
- [ ] **(USER)** nuget.org: verify whether the M6 `XamlMcp.*` **prefix reservation**
  request went through; if not, re-request via the nuget.org prefix-reservation issue form.

---

### Task 6: CI green on the remote `[inline]`

- [ ] Watch the `CI` run for the Task 5 push (`gh run watch` or Actions tab). Expected:
  both legs pass, desktop-gated tests report skipped.
- [ ] If red: fix forward on master (runner-only issues like missing display or timing are
  the likely class), keeping every commit green locally first.

---

### Task 7: Build and test the local preview candidate `[inline]`

**Candidate:** Start with `1.0.0-preview.1`. Increase only `N` after a failed public preview.

- [ ] Confirm the stable-release scope is complete: Avalonia, WPF, WinUI, MAUI Windows, and MAUI
  Android rows in `docs/framework-feature-matrix.md` contain no promise-only enabled capability.
  M20 iOS and M21 Mac Catalyst are outside `1.0.0` and receive no launch page in this milestone.
- [ ] Replace every README agent `--version` and server `@version` pin with
  `1.0.0-preview.1`. Set both version fields in `src/XamlMcp.Server/.mcp/server.json` to the same
  value. Commit: `git commit -m "chore: prepare XamlMcp 1.0.0-preview.1"`.
- [ ] Download the latest `mcp-publisher` Windows AMD64 asset from the official Registry release.
  Verify its SHA-256 against the release asset digest or its Sigstore bundle before executing it.
- [ ] Run `mcp-publisher init` in a scratch directory, compare its schema and package shape with
  `src/XamlMcp.Server/.mcp/server.json`, and validate the committed manifest against its `$schema`.
  Fix and commit schema drift before continuing.
- [ ] Pack every entry in `eng/release-packages.json` at `1.0.0-preview.1` into a new local feed.
  Run the same package-set, nuspec, manifest, and driver-payload assertions as the release workflow.
- [ ] Run fresh-consumer gates against the local feed before any immutable upload:
  - Avalonia 11.3.18 and 12.1.0 template consumers install `XamlMcp.Avalonia --version
    1.0.0-preview.1` and complete `list-apps → attach → tree`.
  - A modern .NET WPF template installs `XamlMcp.Wpf --version 1.0.0-preview.1` and completes the
    same flow.
  - An unpackaged WinUI template installs `XamlMcp.WinUI --version 1.0.0-preview.1`, publishes the
    supported x64 shape, launches outside `bin`, and completes the same flow.
  - MAUI Windows and Android consumers install `XamlMcp.Maui --version 1.0.0-preview.1`; Windows
    completes the desktop flow, and Android completes the approved emulator plus physical-device
    ADB flow.
- [ ] Run `dnx XamlMcp.Server@1.0.0-preview.1 --source "$env:TEMP\m18feed" --yes` through the real MCP
  client harness. Verify the full non-driver tool set, then enable the driver and verify exactly the
  four driver tools are added.
- [ ] Run both complete test legs on final candidate HEAD and record their independent exit codes.
- [ ] Push candidate HEAD to `master`, fetch `origin`, and verify the intended tag commit is exactly
  `origin/master`. Never publish an orphaned or unreviewed tag commit.

---

### Task 8: Publish and smoke `v1.0.0-preview.1` `[inline + USER gate]`

- [ ] **(USER)** Approve the public final-test candidate; then run:
  `git tag v1.0.0-preview.1 && git push origin v1.0.0-preview.1`.
- [ ] Watch the `Release` workflow. Download the retained package bundle and record SHA-256 hashes
  for every `.nupkg` in the release evidence.
- [ ] For every ID in `eng/release-packages.json`, poll the NuGet flat-container index until it
  contains `1.0.0-preview.1`. Verify `XamlMcp.Server` displays the MCP Server type and generated
  `dnx` configuration.
- [ ] Poll
  `https://api.nuget.org/v3-flatcontainer/xamlmcp.server/1.0.0-preview.1/readme` until it returns
  200 and contains `mcp-name: io.github.trrahul/xamlmcp`.
- [ ] On a clean machine, repeat the Task 7 consumer matrix using nuget.org only. Exercise every
  README client configuration: Claude Code, Codex, VS Code, Visual Studio, Cursor, Gemini CLI, and
  JetBrains AI Assistant. Record the client/version/result matrix in `docs/evidence/m18/preview.md`.
- [ ] Repeat server startup with and without `--enable-driver`; verify the four driver tools are
  present only in the enabled run.

---

### Task 9: Publish the preview to the MCP Registry and accept it `[inline + USER gate]`

- [ ] **(USER)** Run `mcp-publisher login github`; the device flow must authenticate the
  `io.github.trrahul/*` namespace.
- [ ] Check out `v1.0.0-preview.1` or verify `HEAD` is its exact commit, then run
  `mcp-publisher publish src/XamlMcp.Server/.mcp/server.json`.
- [ ] Verify
  `https://registry.modelcontextprotocol.io/v0.1/servers?search=io.github.trrahul/xamlmcp`
  returns `1.0.0-preview.1` with the correct NuGet package reference.
- [ ] Install from at least one downstream registry/client that has ingested the official entry and
  complete `list-apps → attach → tree`.
- [ ] Review `docs/evidence/m18/preview.md`. If any NuGet, Registry, client, framework, driver, or
  documentation check failed, fix forward, change all pins and manifest versions to the next
  `1.0.0-preview.N`, and repeat Tasks 7-9. Never reuse a tag or registry version.
- [ ] When every row passes, record the accepted preview tag and commit SHA in
  `docs/evidence/m18/preview.md`; this tag becomes the only valid base for Task 10.

---

### Task 10: Promote the accepted preview to `v1.0.0` `[inline + USER gate]`

- [ ] Diff the accepted preview tag against `HEAD`. Before promotion, only README, MCP manifest,
  release notes/evidence, and roadmap changes are allowed. If code, project, workflow, package
  inventory, or package content changed, publish and accept a new preview first.
- [ ] Change every README agent/server pin and both manifest version fields to `1.0.0`. Change the
  copy from "preview/final testing" to stable installation. Commit:
  `git commit -m "chore: promote XamlMcp 1.0.0"`.
- [ ] Repeat the manifest validation, local-feed consumer matrix, driver gate, and both full test
  legs from Task 7 at version `1.0.0`.
- [ ] Push the promotion commit to `master`, fetch `origin`, and verify the intended stable tag
  commit is exactly `origin/master`.
- [ ] **(USER)** Approve stable publication; then run
  `git tag v1.0.0 && git push origin v1.0.0`.
- [ ] Watch the Release workflow, retain the artifact hashes, and repeat the nuget.org package,
  README, typed MCP Server, fresh-client, framework, and driver checks from Task 8 at `1.0.0`.
- [ ] Check out `v1.0.0`, run `mcp-publisher publish src/XamlMcp.Server/.mcp/server.json`, and
  verify the `/v0.1/servers` response marks `1.0.0` as the current stable version.

---

### Task 11: Stable landing page, framework spokes, and docs `[inline]` (repo `D:\workspace\repos\trrahul.github.io`)

**Sequencing:** this task runs only after Task 10 publishes and verifies `1.0.0`. It documents the
stable scope: Avalonia, WPF, WinUI, MAUI Windows, and MAUI Android. Do not create iOS or Mac
Catalyst pages in M18; M20/M21 add those pages only after their own packages are publicly released.

**Structure — hub and spokes.** The hub is a nav tab (precedent: `_tabs/nodify-avalonia.md`);
the spokes are plain permalink pages, **not** tabs (the nav must not grow five entries) —
same mechanism as `nodify-avalonia/docs/*`. Sitemap:

| Page | File | Target phrase |
|---|---|---|
| `/xamlmcp/` (hub, tab) | `_tabs/xamlmcp.md` | "xaml mcp", brand |
| `/xamlmcp/avalonia/` | `xamlmcp/avalonia.md` | "avalonia mcp" |
| `/xamlmcp/wpf/` | `xamlmcp/wpf.md` | "wpf mcp" |
| `/xamlmcp/winui/` | `xamlmcp/winui.md` | "winui mcp" |
| `/xamlmcp/maui/` | `xamlmcp/maui.md` | "maui mcp" / ".net maui mcp" |
| `/xamlmcp/maui/windows/` | `xamlmcp/maui-windows.md` | "maui windows mcp" |
| `/xamlmcp/maui/android/` | `xamlmcp/maui-android.md` | "maui android mcp" |
| `/xamlmcp/docs/…` | `xamlmcp/docs/*.md` | reference, linked from everything |

- [ ] **Step 1: Check tab ordering** —
  `Select-String -Path _tabs/*.md -Pattern '^order:'` (PowerShell environment — no
  `grep`) and pick the next free `order:` value (nodify-avalonia is 6; assume 7, adjust
  to the first free slot).
- [ ] **Step 2: Hub page** — create `_tabs/xamlmcp.md`. Pragmatic layout, command-first:
  hero one-liner → the two-command quickstart **above the fold** → framework cards →
  compact tool overview → client links → docs links. Every install command uses stable version
  `1.0.0`:

```markdown
---
layout: page
title: XamlMcp — MCP Server for Avalonia, WPF, WinUI, and .NET MAUI
nav_title: XamlMcp
description: Open-source MCP server that lets AI assistants like Claude Code, Codex, and Copilot inspect and drive running Avalonia, WPF, WinUI, and .NET MAUI applications — visual tree, properties, styles, screenshots, input, and UI automation.
permalink: /xamlmcp/
order: 7
seo:
  type: WebPage
---

# MCP server for XAML applications

XamlMcp is an open-source [Model Context Protocol](https://modelcontextprotocol.io) toolkit
that lets an AI assistant inspect and drive a **running** XAML app you build: walk the
visual and logical tree, read and write properties, inspect styles and resources, take
screenshots, synthesize input, invoke commands and automation patterns, and observe what
changed.

Unlike XAML-authoring MCP servers, XamlMcp attaches to the live process — the AI sees what
is actually on screen, not what the markup says should be.

## Quickstart

Add the agent to your app, point your AI client at the server:

    dotnet add package XamlMcp.Avalonia --version 1.0.0
    claude mcp add xamlmcp -- dnx XamlMcp.Server@1.0.0 --yes

## Your framework

- [Avalonia]({{ '/xamlmcp/avalonia/' | relative_url }})
- [WPF]({{ '/xamlmcp/wpf/' | relative_url }})
- [WinUI]({{ '/xamlmcp/winui/' | relative_url }})
- [.NET MAUI]({{ '/xamlmcp/maui/' | relative_url }}) — [Windows]({{ '/xamlmcp/maui/windows/' | relative_url }}) and [Android]({{ '/xamlmcp/maui/android/' | relative_url }})

## Start here

- [Getting started]({{ '/xamlmcp/docs/getting-started/' | relative_url }}) — install both
  pieces and drive the sample app.
- [Connect your AI client]({{ '/xamlmcp/docs/clients/' | relative_url }}) — Claude Code,
  Codex, VS Code, Visual Studio, Cursor, Gemini CLI, JetBrains.
- [Tools reference]({{ '/xamlmcp/docs/tools/' | relative_url }}) — every MCP tool.
- [Security model]({{ '/xamlmcp/docs/security/' | relative_url }}) — dev-gating, the token
  handshake, and what never leaves the machine.

Source, issues, and the framework feature matrix live in the
[XamlMcp repository](https://github.com/trrahul/xamlmcp). Apache-2.0.
```

  (Framework/tool lists come from the accepted `1.0.0` feature matrix. The hub copies the exact
  stable README commands, including both version pins.)

- [ ] **Step 3: Spoke pages** — one per stable framework plus MAUI Windows and Android, all from this
  skeleton, with **hard rules**: unique `title`/`description`/H1 each containing that
  page's exact target phrase; the framework-specific attach snippet on the first screen;
  no verbatim duplication of the README or of sibling spokes (write for the audience —
  the WPF dev gets the `OnStartup` snippet first, the Avalonia dev the `AppBuilder` one);
  capability summaries **derived from `docs/framework-feature-matrix.md`** at execution
  time, never hand-written, so pages can't drift from shipped reality. Skeleton
  (`xamlmcp/wpf.md` shown; vary per page):

```markdown
---
layout: page
title: WPF MCP Server — AI Inspection for Running WPF Apps | XamlMcp
description: Connect Claude Code, Codex, or Copilot to a running WPF application - inspect the visual tree, read and set properties, screenshot windows, send input, and drive native dialogs over MCP.
permalink: /xamlmcp/wpf/
seo:
  type: WebPage
---

# WPF MCP server

XamlMcp connects an AI assistant to a running modern .NET WPF application. It inspects the live
visual and logical trees, reads and changes dependency properties, captures windows, sends routed
input, and invokes supported automation patterns.

## Attach the WPF agent

Use the exact `App.OnStartup` sample from the stable README. State directly beneath it that the
`[Conditional("DEBUG")]` call site is removed from Release builds.

## Connect your AI client

Use `dnx XamlMcp.Server@1.0.0 --yes` and link to `/xamlmcp/docs/clients/`.

## What works on WPF

Translate the accepted `1.0.0` WPF row from `docs/framework-feature-matrix.md`, including no
pseudo-classes, degraded style inspection, and routed input.

## FAQ

Answer the supported .NET/WPF version, Release-build gating, CI use, secondary UI-thread boundary,
and native-dialog driver questions. End with links to the XamlMcp hub, docs, and GitHub repository.
```

  The MAUI hub spoke (`/xamlmcp/maui/`) carries a per-platform status table linking to Windows and
  Android. It identifies iOS and Mac Catalyst as future work without install commands or SEO spokes.
- [ ] **Step 4: Docs pages** — create the four files, each with this frontmatter shape
  (title/permalink varying):

```markdown
---
layout: page
title: Getting Started with XamlMcp
permalink: /xamlmcp/docs/getting-started/
---
```

  Content is ported from the repo README, which stays canonical — copy these sections and
  fix relative links to absolute GitHub links:
  - `getting-started.md` ← "Install" + the per-framework attach sections + "Sample"
    sections, ending with the `list-apps → attach → tree` flow.
  - `clients.md` ← the Task 3 per-client install matrix, verbatim.
  - `tools.md` ← the tool table + the two AI-client-author notes (observation digests,
    snapshot/staleness) + the per-framework capability notes + driver choreography section.
  - `security.md` ← "Security model" section + the dev-gating explanation from the attach
    sections.
- [ ] **Step 5: Build check** — `./jekyll-clean-serve.ps1` (or
  `bundle exec jekyll build`) from the blog repo root; expect a clean build and
  `_site/xamlmcp/index.html`, every spoke's `index.html`, and the four docs pages present.
- [ ] **Step 6: Commit (blog repo)** —
  `git add _tabs/xamlmcp.md xamlmcp && git commit -m "Add XamlMcp landing pages and docs"`
- [ ] **(USER)** Push the blog repo; confirm `https://www.rahultr.dev/xamlmcp/` and each
  spoke render.
- [ ] **Step 7: Back-link (main repo)** — README gains, under the H1 tagline:
  `Docs and guides: <https://www.rahultr.dev/xamlmcp/>` — commit
  `git commit -m "docs: link the rahultr.dev landing page"`. (The bidirectional link is the
  SEO play: the hub and spokes rank for the phrase searches and funnel to the repo; the
  repo README links back to the hub.)

---

### Task 12: Directory submissions — USER ACTION

Execute this only after Tasks 10 and 11 have published and verified stable `1.0.0`. These services
scrape public GitHub, so Task 5 must also be complete and settled:

- [ ] **(USER)** PulseMCP (pulsemcp.com — submit form), Glama (glama.ai/mcp/servers —
  auto-indexes public repos; claim the listing), mcp.so (submit form).
- [ ] **(USER)** GitHub MCP Registry (github.com/mcp): manual curation today via
  `partnerships@github.com`; the stable `io.github.trrahul/xamlmcp` registry entry from Task 10
  positions us for their announced self-serve ingestion — recheck whether that shipped
  before emailing.
- [ ] **(USER, optional)** Record a ~30s GIF of an agent driving SampleApp for the README
  and landing page — highest-leverage single asset for both conversion and directory cards.
- [ ] **Deferred by decision:** Claude Desktop `.mcpb` bundle (curated interest-form
  directory; low ROI pre-traction) and Anthropic Connectors Directory (remote-HTTP-only —
  structurally inapplicable to a local stdio server).

---

### Task 13: Closeout `[inline]`

- [ ] Roadmap row → `done (YYYY-MM-DD)` with a note recording: accepted preview version/SHA,
  stable `1.0.0`, all eight package IDs, registry name `io.github.trrahul/xamlmcp`, rename
  decision, directory submissions, and live landing pages.
- [ ] Both test legs green (per-leg exit codes) on final HEAD.
- [ ] Tag `m18`; **(USER)** push master + tag.
