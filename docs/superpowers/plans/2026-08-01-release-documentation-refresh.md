# Release Documentation Refresh Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use
> checkbox (`- [ ]`) syntax for tracking.

**Goal:** Publish concise, current documentation for the `1.0.0-preview.1` NuGet release.

**Architecture:** `README.md` remains the main user entry point. It links to a release guide for
package details and a feature matrix for exact framework support. Historical plans and specs stay
in the repository but do not drive public-facing language.

**Tech Stack:** Markdown, NuGet CLI examples, PowerShell link and text checks.

## Global Constraints

- Document version `1.0.0-preview.1` and standard NuGet.org installation.
- Describe only shipped behavior and current limitations; omit milestone and roadmap language.
- Keep explicit diagnostic opt-in and authentication requirements.
- State that Android supports API 24+ and screenshots require API 26+.
- State that iOS and Mac Catalyst are unsupported without promising future delivery.
- Do not modify product code or run product test suites.

---

### Task 1: Replace development-era public documentation

**Files:**

- Modify: `README.md`
- Create: `docs/preview-release.md`
- Delete: `docs/local-preview-release.md`
- Modify: `docs/framework-feature-matrix.md`

**Interfaces:**

- `README.md` links to `docs/preview-release.md` and `docs/framework-feature-matrix.md`.
- Package IDs and version come from `eng/release-packages.json`.
- Supported frameworks and limitations match the shipping projects and current feature matrix.

- [x] **Step 1: Rewrite the README opening and installation path**

Lead with the product, supported frameworks, and `1.0.0-preview.1`. Replace local-feed commands
with standard NuGet.org commands. Distinguish the four agent packages, three supporting library
packages, and `XamlMcp.Server`, the executable MCP server tool.

- [x] **Step 2: Remove milestone and development-era wording from README usage sections**

Replace M13/M17 and "development gate/server/capability" wording with current platform facts and
"diagnostic opt-in" where the security boundary matters. Correct WinUI's compile target to
`net8.0-windows10.0.19041.0`, MAUI's Android floor to API 24, and keep the API 26 screenshot floor.

- [x] **Step 3: Replace the local release guide**

Create `docs/preview-release.md` with NuGet installation, package roles, server-tool execution,
dependency/upload order, preview expectations, and package verification commands. Remove
`docs/local-preview-release.md` and update its README link.

- [x] **Step 4: Rewrite the feature matrix as a shipping reference**

Remove planned/investigative tiers, milestone evidence, reviewer maintenance instructions, and
roadmap promises. Keep concise tables for framework support, tool availability, transport,
platform floors, and current limitations.

- [x] **Step 5: Verify documentation**

Run a PowerShell check that extracts relative Markdown links from the three public documents and
requires every target to exist. Run focused searches for `local and unpublished`, `not currently
published`, `milestone`, `planned`, `future backend`, `development-only`, the old GitHub URL, API
26 as the Android package floor, and WinUI target `26100`.

Expected: every link resolves and every stale phrase search returns no matches in the three public
documents. Preview-version references and explicit diagnostic security language remain.

- [x] **Step 6: Commit**

```powershell
git add README.md docs/preview-release.md docs/local-preview-release.md `
  docs/framework-feature-matrix.md docs/superpowers/plans/2026-08-01-release-documentation-refresh.md
git commit -m "docs: publish current XamlMcp preview guidance"
```
