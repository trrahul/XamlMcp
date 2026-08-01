# M24 Durable Targeting Plan

**Goal:** Replace ephemeral flat tool references with protocol-v2 exact targets or live locators.

**Architecture:** `XamlMcp.Protocol` owns the target DTO and typed ambiguity payload.
`XamlMcp.Agent.Hosting` owns framework-neutral matching. Each framework supplies live roots,
children, text, names, automation ids, and style classes, then resolves inside its UI dispatch.

## Tasks

- [x] Close OPEN-1 with one structured `target` and OPEN-2 with protocol v2.
- [x] Add exact and locator target DTOs, bounded ambiguity details, and error transport.
- [x] Replace target parameters on tree, props, styles, resources, screenshot, ancestors, input,
  action, set-prop, and pseudo-class.
- [x] Add automation-id search and key properties to Avalonia, WPF, WinUI, and MAUI.
- [x] Cover unique, scoped, indexed, and ambiguous resolution plus framework automation ids.
- [x] Run live framework and real MCP-client release gates before closing M24.
- [x] Close review findings: snapshot-neutral resolution, bounded traversal and candidates, ancestor disambiguation, and real locator MCP coverage.
