# M18: Packaging, Release & Distribution Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans for `[inline]`
> tasks (mixed execution; most tasks are inline because they end in USER ACTION gates or
> external verification). Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A stranger who searches "wpf mcp" or "avalonia mcp" finds XamlMcp, copies one
command per install surface, and it works — all five packages live on nuget.org, the server
discoverable as a typed MCP server (nuget.org MCP filter, `dnx` one-shot run), listed in the
official MCP Registry under `io.github.trrahul/xamlmcp`, with per-client install snippets
(Claude Code, Codex, VS Code, Cursor, Gemini, JetBrains) in the README and a standalone
SEO landing page + docs on rahultr.dev.

**Architecture:** Three layers. (1) *Repo goes public with CI* — the M9-deferred workflow
lands with the remote push. (2) *Modern NuGet release* — `XamlMcp.Server` gains
`<PackageType>McpServer</PackageType>` and an embedded `.mcp/server.json`; a tag-triggered
release workflow packs all five packages on windows-latest (the driver payload only packs on
Windows) and pushes to nuget.org. (3) *Distribution* — one publish to the official MCP
Registry (GitHub's registry has announced ingestion from it — still forthcoming per
Microsoft's guide, hence Task 10's manual path — and directory sites track it), README
install matrix,
blog landing page, then directory submissions. There is **no per-client store** for local
stdio servers: Claude's Connectors Directory is remote-HTTP-only and Codex has no directory,
so "publish to claude/codex" = registry + README snippets.

**Tech Stack:** GitHub Actions (windows-latest), .NET 10 SDK (`dnx`, `dotnet pack`),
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
- **Release version for this milestone: `0.1.0-preview.2`** (stays prerelease — the
  protocol may still move for WinUI/MAUI; README already documents `--prerelease`).
  `XamlMcp.Protocol 0.1.0-preview.1` already exists on nuget.org (M6 ID claim); the other
  four IDs are unpublished. Local builds keep `0.1.0-dev` from `Directory.Build.props`; CI
  stamps the real version from the git tag.
- **Registry identity:** server name `io.github.trrahul/xamlmcp` (GitHub device-flow auth
  grants exactly the `io.github.trrahul/*` namespace). nuget.org must render a README
  containing the HTML comment `<!-- mcp-name: io.github.trrahul/xamlmcp -->` before the
  registry accepts the publish, and nuget.org only exposes the README after post-push
  validation — poll `https://api.nuget.org/v3-flatcontainer/xamlmcp.server/<version>/readme`
  until 200 before running `mcp-publisher publish`.
- **Pack per project** — multi-project pack fails on this SDK. Packable projects (exactly
  five **as of plan-writing, post-M13**): `XamlMcp.Protocol`, `XamlMcp.Agent.Hosting`,
  `XamlMcp.Avalonia`, `XamlMcp.Wpf`, `XamlMcp.Server`. `XamlMcp.Driver`/
  `XamlMcp.Driver.Contracts` are `IsPackable=false` by design (payload rides inside the
  Server tool package). **Package-set drift:** WinUI (M17) and MAUI (M15/M19–M21) agent
  packages join this set before some M18 tasks execute — at execution time, re-enumerate
  `IsPackable=true` projects (`Select-String -Path src/*/*.csproj -Pattern IsPackable`)
  and update every hard-coded list that mirrors it: the release workflow's pack loop,
  preflight ID list, and artifact-count assertion (Task 4), the README packages table
  (Task 3), the smoke matrix (Task 7), and the closeout note (Task 11). The counts baked
  into assertions ("5 nupkgs", "19 tools") are plan-time snapshots, not invariants.
- **Release CI must run windows-latest:** the Server csproj's `PackDriverPayload` target is
  `Condition="$([MSBuild]::IsOSPlatform('Windows'))"` — a Linux pack silently ships a
  driverless tool. Test legs also need Windows for `XamlMcp.Wpf.Tests`.
- **CI safety of live tests:** desktop/driver live tests are gated by
  `DesktopFactAttribute`/`WpfDesktopFactAttribute` (`XAMLMCP_DESKTOP_TESTS=1` + interactive
  session) and auto-skip on runners. Headless TestHost e2e tests run everywhere.
- **M14 is in flight** in the working tree. M18 touches disjoint files (workflows, Server
  csproj, README, roadmap, blog repo). Stage only M18 files in each commit; never sweep the
  M14 modifications in.
- **User-facing install story — keep this framing everywhere:** a user touches exactly
  **two** things — one agent package in their app (`XamlMcp.Avalonia` *or* `XamlMcp.Wpf`)
  and one server command in their AI client (`dnx XamlMcp.Server@<version> --yes`; no
  install step). `XamlMcp.Agent.Hosting` and `XamlMcp.Protocol` are transitive
  dependencies only — never name them in install instructions, landing-page copy, or
  directory descriptions. The five-package set exists solely for the release workflow
  (dependency chains must resolve on nuget.org).
- **Decision defaults** (user can override at Task 5, nothing before Task 5 depends on
  them): recommend renaming the GitHub repo `AvaloniaAiInspector` → `xamlmcp` *before* it
  goes public (GitHub auto-redirects; directories index whatever name they first see; the
  current name misses both "mcp" and WPF). All URLs below assume the rename; if declined,
  substitute `AvaloniaAiInspector` — everything still works.

## File structure

Repo `d:\workspace\repos\AvaloniaAiInspector`:

- Create: `.github/workflows/ci.yml`, `.github/workflows/release.yml`,
  `src/XamlMcp.Server/.mcp/server.json`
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
  Task 5 push time if they confirm), five 404s/200 on
  `https://api.nuget.org/v3-flatcontainer/xamlmcp.<id>/index.json` unchanged.
- [ ] Add the roadmap row (after M17):
  `| M18 | Packaging, release & distribution | mixed | plan written — may run ahead of M15–M17 (precedent: M11) |`
- [ ] Commit **only** this plan + roadmap:
  `git add docs/plans/M18-packaging-release.md docs/roadmap.md && git commit -m "docs(m18): packaging, release and distribution plan"`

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
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: 10.0.x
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
pins vary between legs. WPF is TFM-bound runtime, one line, nothing to vary. When the
WinUI agent ships (M17), Windows App SDK is again app-pinned — add its version legs to
this same job then.)

- [ ] **Step 2: Local sanity** — YAML parses: `pwsh -c "ConvertFrom-Yaml"` isn't stock;
  instead `python -c "import yaml,sys; yaml.safe_load(open('.github/workflows/ci.yml'))"`
  or eyeball indentation. Real verification is Task 6 (needs the remote).
- [ ] **Step 3: Commit** — `git add .github/workflows/ci.yml && git commit -m "ci: build and both-leg test matrix on windows-latest"`

---

### Task 2: Server package becomes a typed MCP server `[inline]`

**Files:** Modify `src/XamlMcp.Server/XamlMcp.Server.csproj`; create
`src/XamlMcp.Server/.mcp/server.json`.

**Interfaces:** Produces the nupkg shape nuget.org needs to tag the package "MCP Server"
and auto-generate `dnx` snippets; produces the `server.json` that Task 4 stamps and Task 8
publishes to the registry.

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
  (`description` must be ≤100 chars; this one is 98):

```json
{
  "$schema": "https://static.modelcontextprotocol.io/schemas/2025-12-11/server.schema.json",
  "name": "io.github.trrahul/xamlmcp",
  "title": "XamlMcp",
  "description": "Inspect and drive running Avalonia and WPF apps: tree, props, styles, screenshots, input, actions.",
  "version": "0.1.0-preview.2",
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
      "version": "0.1.0-preview.2",
      "runtimeHint": "dnx",
      "transport": { "type": "stdio" }
    }
  ]
}
```

  (If `mcp-publisher init` at Task 8 emits a newer `$schema` date, adopt it then.)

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
| `XamlMcp.Server` | The `xamlmcp` MCP server your AI client launches (run via `dnx`, or install as a dotnet global tool) |

`XamlMcp.Agent.Hosting` (shared pipe host) and `XamlMcp.Protocol` (shared JSON-RPC
contract) also exist on NuGet, but only as dependencies — restore pulls them in
automatically; you never install them directly.
```

- [ ] **Step 2: H1 + tagline** — replace `# XamlMcp` and the opening sentence so the literal
  search phrases appear in the first heading block:

```markdown
# XamlMcp — MCP server for Avalonia and WPF

An Avalonia MCP / WPF MCP toolkit: let an AI assistant (Claude Code, Codex, Copilot, Cursor,
…) inspect and drive a **running** app you build — walk the visual/logical tree, read and
write properties, inspect styles and resources, take screenshots, synthesize input, invoke
commands and automation patterns, and observe what changed — over a local named pipe.
```

- [ ] **Step 3: Verify `dnx` arg forwarding + live driver before publishing snippets** —
  pack all five packages at `0.1.0-preview.2` into a local feed
  (`dotnet pack src/<proj> -c Release -p:Version=0.1.0-preview.2 -o "$env:TEMP\m18feed"`,
  five invocations, per-leg exit codes). The server prints **no banner and has no custom
  `--help`** (`Program.cs` goes straight to the stdio host), so "it started" proves
  nothing — the observable contract is `tools/list`: driver tools are statically
  advertised only when `--enable-driver` produced a live driver. Using the repo's
  existing M8 `McpClient`-over-stdio e2e pattern (see
  `tests/XamlMcp.Tests/EndToEnd/`), point the client's command at
  `dnx XamlMcp.Server@0.1.0-preview.2 --source "$env:TEMP\m18feed" --yes --enable-driver`
  and assert `tools/list` returns **all 19 tools including the four driver tools**
  (`dialog-wait`, `dialog-act`, `window-list`, `window-act`). If `dnx` refuses to forward
  `--enable-driver` bare, find the supported separator (`--`) and use that exact shape in
  every snippet below. Without `--enable-driver`, assert exactly 15 tools (driver tools
  absent) — that pins the gating in both directions.
- [ ] **Step 4: Replace the "Connect an AI client" install block** with a `dnx`-first
  matrix (keep `dotnet tool install --global XamlMcp.Server --prerelease` + bare `xamlmcp`
  as the "alternative: global tool" fallback paragraph):

````markdown
## Connect an AI client

The one-shot runner [`dnx`](https://learn.microsoft.com/dotnet/core/tools/dnx) ships with
the .NET 10 SDK — no separate install step. Append `--enable-driver` for native dialog and
window management (Windows only).

**Claude Code**

```
claude mcp add xamlmcp -- dnx XamlMcp.Server@0.1.0-preview.2 --yes
```

**OpenAI Codex** (note: Codex TOML is snake_case `mcp_servers`, not `mcpServers`)

```
codex mcp add xamlmcp -- dnx XamlMcp.Server@0.1.0-preview.2 --yes
```

or in `~/.codex/config.toml`:

```toml
[mcp_servers.xamlmcp]
command = "dnx"
args = ["XamlMcp.Server@0.1.0-preview.2", "--yes"]
```

**VS Code** — `.vscode/mcp.json` (or click *Configure* on the
[nuget.org package page](https://www.nuget.org/packages/XamlMcp.Server)):

```json
{
  "servers": {
    "xamlmcp": {
      "type": "stdio",
      "command": "dnx",
      "args": ["XamlMcp.Server@0.1.0-preview.2", "--yes"]
    }
  }
}
```

**Visual Studio** — an `mcp.json` associated with the solution (place it next to the
`.sln`/`.slnx`; VS discovers it for Copilot agent mode), same `servers` shape as the VS
Code snippet above — or use the one-click *Configure* button on the nuget.org package
page from within VS.

**Cursor** — `~/.cursor/mcp.json` (or project `.cursor/mcp.json`):

```json
{
  "mcpServers": {
    "xamlmcp": {
      "command": "dnx",
      "args": ["XamlMcp.Server@0.1.0-preview.2", "--yes"]
    }
  }
}
```

**Gemini CLI** — `~/.gemini/settings.json`, same `mcpServers` shape as Cursor.

**JetBrains (Rider) AI Assistant** — Settings → Tools → MCP, add a stdio server with
command `dnx` and the args above.
````

- [ ] **Step 5: Version-pin note** — add an HTML comment next to the matrix:
  `<!-- release checklist: bump the @0.1.0-preview.2 pins in this section -->`
- [ ] **Step 6: Commit** — `git add README.md && git commit -m "docs: mcp-name comment, SEO tagline, dnx-first per-client install matrix"`

---

### Task 4: Release workflow `[inline]`

**Files:** Create `.github/workflows/release.yml`.

**Interfaces:** Consumes the git tag `v<version>`; produces five nupkgs on nuget.org.
Auth is **NuGet Trusted Publishing** (GitHub OIDC via `NuGet/login@v1`, one-hour
credential, no durable secret) — the trust policy + protected `release` environment are
Task 5 USER ACTIONs; a scoped `NUGET_API_KEY` secret is the documented fallback only.

- [ ] **Step 1: Write the workflow**

```yaml
name: Release
on:
  push:
    tags: ['v*']

jobs:
  publish:
    runs-on: windows-latest   # driver payload only packs on Windows
    environment: release      # protected environment (Task 5)
    permissions:
      id-token: write         # OIDC for NuGet Trusted Publishing
      contents: read
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: 10.0.x
      - name: Validate tag and derive version
        shell: pwsh
        run: |
          $tag = '${{ github.ref_name }}'
          if ($tag -notmatch '^v(\d+\.\d+\.\d+(-[0-9A-Za-z][0-9A-Za-z.-]*)?)$') {
            Write-Error "Tag '$tag' is not v<SemVer>"; exit 1
          }
          "VERSION=$($Matches[1])" >> $env:GITHUB_ENV
      - name: Verify README version pins match the tag
        shell: pwsh
        run: |
          $stale = Select-String -Path README.md -Pattern 'XamlMcp\.Server@(\S+?)[" \]]' -AllMatches |
            ForEach-Object { $_.Matches } | ForEach-Object { $_.Groups[1].Value } |
            Where-Object { $_ -ne $env:VERSION }
          if ($stale) { Write-Error "README pins [$($stale -join ', ')] != $env:VERSION - the packed README would tell users to run the wrong version"; exit 1 }
      - name: Stamp .mcp/server.json
        shell: pwsh
        run: |
          $p = 'src/XamlMcp.Server/.mcp/server.json'
          $j = Get-Content $p -Raw | ConvertFrom-Json
          $j.version = $env:VERSION
          $j.packages[0].version = $env:VERSION
          $j | ConvertTo-Json -Depth 10 | Set-Content $p
      - name: NuGet preflight - target version must be absent
        shell: pwsh
        run: |
          # Versions are immutable on nuget.org. Any package already at $VERSION that we
          # did not just push is an unrecoverable collision; a PARTIAL set from a failed
          # run of this same workflow is the one recoverable case (--skip-duplicate).
          $existing = @()
          foreach ($id in 'xamlmcp.protocol','xamlmcp.agent.hosting','xamlmcp.avalonia','xamlmcp.wpf','xamlmcp.server') {
            try {
              $idx = Invoke-RestMethod "https://api.nuget.org/v3-flatcontainer/$id/index.json"
              if ($idx.versions -contains $env:VERSION) { $existing += $id }
            } catch {}
          }
          if ($existing.Count -eq 5) { Write-Error "All five packages already exist at $env:VERSION - retag mistake, nothing to release"; exit 1 }
          if ($existing) { Write-Warning "Resuming partial release; already published: $($existing -join ', ')" }
      - name: Test - full suite, Avalonia 11.3.x leg
        run: dotnet test -c Release
      - name: Test - full suite, Avalonia 12.x leg
        run: dotnet test -c Release -p:AvaloniaTestVersion=12.1.0
      - name: Pack (per project - multi-project pack fails on this SDK)
        shell: pwsh
        run: |
          foreach ($p in 'XamlMcp.Protocol','XamlMcp.Agent.Hosting','XamlMcp.Avalonia','XamlMcp.Wpf','XamlMcp.Server') {
            dotnet pack "src/$p" -c Release -p:Version=$env:VERSION -o artifacts/packages
            if ($LASTEXITCODE -ne 0) { exit 1 }
          }
      - name: Assert exactly five packages at the tagged version
        shell: pwsh
        run: |
          $pkgs = Get-ChildItem artifacts/packages/*.nupkg
          if ($pkgs.Count -ne 5) { Write-Error "Expected 5 nupkgs, found $($pkgs.Count)"; exit 1 }
          $bad = $pkgs | Where-Object { $_.Name -notlike "*.$env:VERSION.nupkg" }
          if ($bad) { Write-Error "Version mismatch in: $($bad.Name -join ', ')"; exit 1 }
      - name: NuGet login (Trusted Publishing, OIDC)
        id: nuget-login
        uses: NuGet/login@v1
        with:
          user: trrahul
      - name: Push to nuget.org
        shell: pwsh
        run: |
          foreach ($f in Get-ChildItem artifacts/packages/*.nupkg) {
            dotnet nuget push $f.FullName --api-key ${{ steps.nuget-login.outputs.NUGET_API_KEY }} --source https://api.nuget.org/v3/index.json --skip-duplicate
            if ($LASTEXITCODE -ne 0) { exit 1 }
          }
```

  (`--skip-duplicate` exists **only** to resume a partial release the preflight step has
  already characterized — Protocol `0.1.0-preview.1` predating this workflow is that
  case; the preflight is what prevents it from masking an unrelated collision.)

- [ ] **Step 2: Commit** — `git add .github/workflows/release.yml && git commit -m "ci: tag-triggered nuget release workflow"`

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
  `MCP server for Avalonia and WPF — AI agents inspect and drive your running XAML app`,
  topics: `mcp`, `model-context-protocol`, `mcp-server`, `avalonia`, `wpf`, `xaml`,
  `devtools`, `dotnet`, `ai-agent`.
- [ ] **(USER)** After the first CI run completes (Task 6): create a **ruleset** on
  `master` requiring the **`test`** status check (that's the job name — GitHub identifies
  checks by job, not workflow, name). Creating the workflow alone protects nothing.
- [ ] **(USER)** nuget.org **Trusted Publishing**: create a trusted-publishing policy for
  `trrahul/xamlmcp` + workflow `release.yml`, and in GitHub create the protected
  `release` **environment** the workflow declares (restrict it to `v*` tags). Fallback
  only if Trusted Publishing is unavailable: repo secret `NUGET_API_KEY` scoped to push
  `XamlMcp.*`, and swap the workflow's login step for the secret.
- [ ] **(USER)** nuget.org: verify whether the M6 `XamlMcp.*` **prefix reservation**
  request went through; if not, re-request via the nuget.org prefix-reservation issue form.

---

### Task 6: CI green on the remote `[inline]`

- [ ] Watch the `CI` run for the Task 5 push (`gh run watch` or Actions tab). Expected:
  both legs pass, desktop-gated tests report skipped.
- [ ] If red: fix forward on master (runner-only issues like missing display or timing are
  the likely class), keeping every commit green locally first.

---

### Task 7: Cut `v0.1.0-preview.2` `[inline + USER gate]`

- [ ] **Pre-tag registry compatibility gate** — the nupkg (and its embedded
  `.mcp/server.json`) is **immutable** after push, so registry-schema problems must be
  found *before* tagging, not in Task 8:
  - Download `mcp-publisher` (windows_amd64) from the `modelcontextprotocol/registry`
    GitHub releases into the scratchpad and **verify its SHA-256 against the checksums
    file (or Sigstore bundle) on the same release page** — running `--version` proves
    nothing about integrity.
  - Run `mcp-publisher init` in a scratch directory and diff its emitted `$schema`/shape
    against `src/XamlMcp.Server/.mcp/server.json`; validate our file against its
    `$schema` (any JSON Schema validator). Fix + commit any drift **now**.
- [ ] **(USER)** approve cutting the release; then:
  `git tag v0.1.0-preview.2 && git push origin v0.1.0-preview.2`
- [ ] Watch the `Release` workflow to completion.
- [ ] Verify all five on nuget.org:
  `https://api.nuget.org/v3-flatcontainer/<id>/index.json` returns the new version for
  `xamlmcp.protocol`, `xamlmcp.agent.hosting`, `xamlmcp.avalonia`, `xamlmcp.wpf`,
  `xamlmcp.server`.
- [ ] Verify the `XamlMcp.Server` package page shows the **MCP Server** type/filter and the
  auto-generated VS Code `dnx` snippet.
- [ ] Poll until 200 (registry precondition):
  `https://api.nuget.org/v3-flatcontainer/xamlmcp.server/0.1.0-preview.2/readme`
- [ ] Fresh-machine smoke, **both driver states**, against the *published* package (not
  the local feed): using the M8 `McpClient`-over-stdio pattern from Task 3 Step 3,
  `tools/list` returns 15 tools without `--enable-driver` and 19 with it (the four driver
  tools present). Then the real loop, **once per shipped framework**, after
  `claude mcp add xamlmcp -- dnx XamlMcp.Server@0.1.0-preview.2 --yes`:
  - **Avalonia:** launch `samples/SampleApp` with `XAML_MCP=1`;
    `list-apps` → `attach` → `tree` works.
  - **WPF:** launch `samples/WpfSampleApp` (its Debug build attaches automatically:
    `dotnet run --project samples/WpfSampleApp`); `list-apps` reports it with the WPF
    framework tag, `attach` → `tree` works.

---

### Task 8: Official MCP Registry publish `[inline + USER gate]`

Prereq: the Task 7 pre-tag gate already downloaded, integrity-checked, and
schema-validated everything — this task is login + publish only. If publish still fails
on schema grounds, the embedded manifest in the shipped nupkg is already divergent: the
fix is a corrected `server.json` **and a new release tag**, never a repo-only edit.

- [ ] **(USER)** `mcp-publisher login github` — device-code flow grants the
  `io.github.trrahul/*` namespace.
- [ ] `mcp-publisher publish src/XamlMcp.Server/.mcp/server.json` (from repo root).
- [ ] Verify:
  `curl "https://registry.modelcontextprotocol.io/v0/servers?search=xamlmcp"` returns the
  server with the right version and nuget package reference.

---

### Task 9: Blog — hub landing page, per-framework SEO spokes, docs `[inline]` (repo `D:\workspace\repos\trrahul.github.io`)

**Sequencing:** this task runs **after M17 and M19–M21 close** — every framework page
describes shipped functionality with working commands; no promise-only pages (they bounce
visitors and rank poorly for exactly the phrases they target). The rest of M18 (NuGet
release, registry, README) may run earlier per the roadmap; publishing each spoke at its
framework's launch is itself a freshness signal.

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
| `/xamlmcp/maui/android/` | `xamlmcp/maui-android.md` | "maui android mcp" (iOS/Catalyst pages same pattern) |
| `/xamlmcp/docs/…` | `xamlmcp/docs/*.md` | reference, linked from everything |

- [ ] **Step 1: Check tab ordering** —
  `Select-String -Path _tabs/*.md -Pattern '^order:'` (PowerShell environment — no
  `grep`) and pick the next free `order:` value (nodify-avalonia is 6; assume 7, adjust
  to the first free slot).
- [ ] **Step 2: Hub page** — create `_tabs/xamlmcp.md`. Pragmatic layout, command-first:
  hero one-liner → the two-command quickstart **above the fold** → framework cards →
  compact tool overview → client links → docs links. Update the framework list to
  whatever has shipped at execution time:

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

    dotnet add package XamlMcp.<Framework> --prerelease
    claude mcp add xamlmcp -- dnx XamlMcp.Server@<version> --yes

## Your framework

- [Avalonia]({{ '/xamlmcp/avalonia/' | relative_url }})
- [WPF]({{ '/xamlmcp/wpf/' | relative_url }})
- [WinUI]({{ '/xamlmcp/winui/' | relative_url }})
- [.NET MAUI]({{ '/xamlmcp/maui/' | relative_url }}) — Windows, [Android]({{ '/xamlmcp/maui/android/' | relative_url }}), iOS, Mac Catalyst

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

  (Quickstart pins and the framework/tool lists are finalized at execution time from the
  then-current README; the hub keeps the exact quickstart commands, not paraphrases.)

- [ ] **Step 3: Spoke pages** — one per framework (+ per MAUI platform), all from this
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

<lede: two sentences, framework-specific>

## Attach the agent            <- framework attach snippet, from that framework's README section
## Connect your AI client      <- the dnx one-liner + link to /xamlmcp/docs/clients/
## What works on <framework>   <- capability summary derived from the feature matrix,
                                  including the honest degradations (WPF: no pseudo-classes,
                                  degraded styles, routed input) - limitations content answers
                                  real searches and builds trust
## FAQ                         <- 3-5 real questions (works with <framework version>? release
                                  builds? CI?)
<footer: links to hub, docs, GitHub>
```

  The MAUI hub spoke (`/xamlmcp/maui/`) additionally carries a per-platform status table
  linking to the platform spokes.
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

### Task 10: Directory submissions — USER ACTION

All scrape public GitHub, so Task 5 must be done and settled first:

- [ ] **(USER)** PulseMCP (pulsemcp.com — submit form), Glama (glama.ai/mcp/servers —
  auto-indexes public repos; claim the listing), mcp.so (submit form).
- [ ] **(USER)** GitHub MCP Registry (github.com/mcp): manual curation today via
  `partnerships@github.com`; the `io.github.trrahul/xamlmcp` registry entry from Task 8
  positions us for their announced self-serve ingestion — recheck whether that shipped
  before emailing.
- [ ] **(USER, optional)** Record a ~30s GIF of an agent driving SampleApp for the README
  and landing page — highest-leverage single asset for both conversion and directory cards.
- [ ] **Deferred by decision:** Claude Desktop `.mcpb` bundle (curated interest-form
  directory; low ROI pre-traction) and Anthropic Connectors Directory (remote-HTTP-only —
  structurally inapplicable to a local stdio server).

---

### Task 11: Closeout `[inline]`

- [ ] Roadmap row → `done (YYYY-MM-DD)` with a note recording: the released package set
  and version, registry name `io.github.trrahul/xamlmcp`, rename decision taken,
  directory submissions dispatched, landing pages live.
- [ ] Both test legs green (per-leg exit codes) on final HEAD.
- [ ] Tag `m18`; **(USER)** push master + tag.
