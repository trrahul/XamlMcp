# Release documentation refresh

**Date:** 2026-08-01  
**Status:** Approved

## Goal

Present XamlMcp as the current `1.0.0-preview.1` release instead of an unpublished development
candidate. A package user should be able to install an agent, install the MCP server, attach an
application, and understand supported platforms without reading milestone history.

## Public documentation

- `README.md` is the main product page. It leads with NuGet installation, a short setup path,
  supported frameworks, tools, security boundaries, samples, and source-build instructions.
- `docs/preview-release.md` describes the eight NuGet artifacts, distinguishes the four app-agent
  packages from supporting libraries and the executable MCP server tool, and documents preview
  installation and verification.
- `docs/framework-feature-matrix.md` lists shipped behavior and current limitations. It omits
  milestone numbers, implementation evidence, planned states, and reviewer instructions.

`docs/local-preview-release.md` is replaced by `docs/preview-release.md`. README links point only
to current user guidance.

## Editorial rules

- Use version `1.0.0-preview.1` and standard NuGet.org commands.
- Remove claims that packages are local, unpublished, planned, or awaiting milestone work.
- Remove milestone labels such as M13 and M17 from public guidance.
- Describe unsupported platforms as unsupported, without roadmap promises.
- Keep security facts. Rephrase "development gate" as explicit diagnostic opt-in; do not imply
  that an enabled inspection endpoint is suitable for ordinary production use.
- Keep current limitations: Android supports API 24+, screenshots require API 26+, Apple targets
  are unsupported, and the Driver remains Windows-only and opt-in.
- Preserve implementation plans and specifications as historical records, but do not rewrite or
  promote them as current user documentation.

## Verification

- Check every relative Markdown link in the three public documents.
- Search those documents for stale local/unpublished, milestone, planned, and old repository-name
  language.
- Confirm package names, target floors, and commands against the package projects and release
  inventory.
- No product build or test suite is required because this change affects documentation only.
