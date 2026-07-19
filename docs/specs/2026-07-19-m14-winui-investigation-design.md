# M14 — WinUI agent investigation and design

- **Date:** 2026-07-19
- **Status:** completed investigation; production implementation assigned to M17
- **Execution:** investigation and design; no production agent

## 1. Purpose

M14 determines whether a `XamlMcp.WinUI` agent can preserve the stable XamlMcp UI contract on
WinUI 3 and the Windows App SDK. It produces an evidence-backed design and implementation
milestone proposal. It does not ship an agent.

M14 begins after M13 establishes the protocol for desktop in-process agents. It treats that scope
as stable, not the wire contract as immutable across all future frameworks. M14 may recommend a new
version when WinUI cannot implement an existing common semantic honestly.

## 2. Scope

The investigation covers desktop WinUI 3 applications built with the Windows App SDK. It examines:

- application and window lifecycle;
- dispatcher queues and cancellation;
- visual and content tree traversal;
- dependency properties and value sources;
- styles, visual states, themes, and resources;
- rendering and screenshot capture;
- routed and lower-level input;
- automation peers and action providers;
- commands;
- opaque asset identifiers in self-contained unpackaged output;
- observation and popup/window journaling;
- attach API and unpackaged NuGet integration;
- compatibility with shared desktop hosting;
- STA and live test infrastructure.

## 3. Research method

Each contract member receives a ledger row matching M10's schema. Evidence comes from current
official Windows App SDK documentation, WinUI source, and minimal executable spikes.

Spikes must test the risky behaviors that paper mapping cannot prove:

- finding every application window without a WPF-style global collection;
- enumerating popup roots;
- distinguishing local, styled, inherited, and default dependency-property values;
- cancelling or timing out dispatcher-queue work;
- rendering detached, hidden, and popup content;
- injecting input that raises the same events as user input;
- obtaining automation providers in process;
- enumerating unpackaged published assets and round-tripping each emitted identifier;
- launching a fresh self-contained unpackaged publish outside the build directory.

The committed standalone spike project remains research evidence. It does not become a production
package during M14.

## 4. Contract decisions

M14 must decide:

- which stable capabilities WinUI implements fully;
- which capabilities return degraded results;
- which framework extensions remain false;
- whether `visual-state` merits a separate cross-framework feature design;
- whether WinUI requires additive capability flags;
- whether any failure requires a new `ProtocolVersion`;
- whether desktop discovery and `XamlMcp.Agent.Hosting` work unchanged.

M14 preserves the rule that similar concepts are not silently reinterpreted. WinUI visual states
do not become pseudo-classes.

## 5. Version and support policy

The selected floor is Windows App SDK 2.3.1, compile SDK `10.0.26100.0`, and runtime floor
`10.0.17763.0`. The initial implementation is self-contained unpackaged `win-x64`.

M17 targets Windows App SDK 2.3.1 only. Compatibility with older Windows App SDK lines is outside
the approved implementation milestone and requires a separate evidence-backed change.

## 6. Proposed package boundary

The investigation evaluates this starting shape:

```text
XamlMcp.WinUI
  -> XamlMcp.Agent.Hosting
  -> XamlMcp.Protocol
  -> Microsoft.WindowsAppSDK
```

The WinUI package owns all UI services. Hosting remains a desktop transport package. M14 rejects a
generic cross-framework UI object model unless evidence shows a concrete, smaller boundary that
already exists in Avalonia, WPF, and WinUI.

## 7. Testing design output

The final design specifies:

- a dispatcher-aware WinUI test fixture;
- unpackaged build and fresh-publish test coverage;
- a live WinUI test host;
- a public sample application;
- a real MCP workflow;
- a fresh-template NuGet-consumer and self-contained publish gate;
- supported Windows versions for CI and live verification.

Each proposed enabled capability must have a named unit or live verification path.

## 8. Deliverables

M14 produces:

1. a complete WinUI contract ledger;
2. spike findings with source and executable evidence;
3. an approved WinUI agent architecture;
4. a capability and degradation table;
5. a protocol-version recommendation;
6. a test and packaging strategy;
7. a scoped implementation milestone proposal;
8. framework feature-matrix investigation entries;
9. roadmap and authoritative-design amendments.

## 9. Exit criteria

M14 closes when:

- every stable contract member has a WinUI path or explicit capability classification;
- all high-risk mappings have executable evidence;
- unpackaged constraints and deferred distribution work are explicit;
- the support floor is explicit;
- the attach, hosting, test, and deployment designs contain no open choices;
- the implementation milestone has bounded scope and acceptance criteria;
- reviewers approve the design.

## 10. Non-goals

M14 excludes:

- production `XamlMcp.WinUI` code;
- UWP support;
- XAML Islands;
- MAUI-on-Windows implementation;
- mobile transport;
- visual-state tool implementation.

## 11. Completed outputs

- [support and source baseline](2026-07-19-m14-winui-support-baseline.md)
- [executable spike findings](2026-07-19-m14-winui-spike-findings.md)
- [complete contract ledger](2026-07-19-m14-winui-contract-ledger.md)
- [approved WinUI agent architecture](2026-07-19-m14-winui-agent-design.md)
