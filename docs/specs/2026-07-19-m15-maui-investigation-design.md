# M15 — MAUI logical agent and Windows backend

- **Date:** 2026-07-19
- **Status:** Implemented; final gates in progress
- **Execution:** Windows-first production slice with direct executable evidence
- **Depends on:** M14 WinUI findings for the MAUI Windows backend

The landed architecture, final platform classifications, and transport decision are recorded in
the [agent design](2026-07-19-m15-maui-agent-design.md),
[platform matrix](2026-07-19-m15-maui-platform-matrix.md), and
[transport/security decision](2026-07-19-m15-maui-transport-security.md). Those documents replace
the unresolved `investigate` cells in this original charter.

## Amendment A1 — Direct Windows-first implementation

The user approved this amendment on 2026-07-19. It supersedes §§1, 11–14 where they restrict M15
to research and design. M15 now ships a production `XamlMcp.Maui` vertical slice for .NET MAUI
10.0.80 on Windows. Production unit, endpoint, attach, and live MCP tests replace the standalone
research spike; Android, iOS, and Mac Catalyst remain evidence-backed follow-on stages.

The first slice exposes MAUI logical objects only. It includes authenticated desktop discovery and
attach, logical tree/search/ancestors, bindable-property read/write/clear, resource inspection, and
command actions. It returns typed `unsupported-capability` for native-node inspection, styles,
pseudo-classes, screenshots, routed/raw input, non-command automation actions, assets, and
observation. The feature matrix cannot mark a capability shipped until its unit and live gate pass.

Protocol version 1 remains unchanged. `tree` requires `scope: "logical"`; search and node refs also
refer only to logical MAUI objects. Native `PlatformView` objects never enter the registry. A later
native-node surface requires a new exact-match protocol version with an explicit layer
discriminator.

`MauiAppBuilder.UseXamlMcp()` provides the attach seam. Consumers call it only in debug builds or
gate it with `XAML_MCP=1`. The agent reuses `XamlMcp.Agent.Hosting` named pipes, per-launch tokens,
discovery schema v1, and process cleanup. The first package targets
`net10.0-windows10.0.19041.0`; device transports and platform packages stay outside this milestone.

M15 closes when the package builds and packs, focused tests pass, a Windows MAUI sample completes a
real MCP inspect/mutate/command workflow, all unsupported methods fail with typed errors, the full
existing solution remains green, the platform matrix contains explicit later-stage classifications,
and the final architecture records Android and Apple transport/security gates.

## 1. Purpose

M15 designs a logical-tree-first `XamlMcp.Maui` agent for every platform that Microsoft supports
for .NET MAUI when the milestone begins. The investigation starts with MAUI's cross-platform object
model and treats native platform inspection as capability-gated backends.

M15 produces a staged implementation roadmap. It does not force Windows, Android, iOS, and Mac
Catalyst into one false parity claim.

M13's stability claim covers desktop in-process agents only. M15 may require a new protocol version
for logical/native node identity, multiple dispatchers or run loops, device transport, or an
observation model that cannot use one dispatcher settle window honestly.

## 2. Product model

The MAUI agent exposes two conceptual layers:

1. **MAUI logical layer:** `IVisualTreeElement`, elements, bindable properties, resources,
   commands, semantics, and handlers.
2. **Platform layer:** the handler's `PlatformView`, native rendering, input, automation, windows,
   popups, and platform assets.

The logical layer defines the baseline contract. A platform backend may add fidelity but cannot
change the meaning of a baseline response. Platform-specific features use capabilities and typed
errors.

## 3. Platform matrix

M15 covers all Microsoft-supported MAUI targets available when research starts, with at least
these columns when they remain supported:

| Area | Windows | Android | iOS | Mac Catalyst |
|---|---|---|---|---|
| application/window roots | investigate | investigate | investigate | investigate |
| MAUI visual tree | investigate | investigate | investigate | investigate |
| bindable properties | investigate | investigate | investigate | investigate |
| handler/platform view | WinUI | Android View | UIKit | UIKit/AppKit boundary |
| screenshot | investigate | investigate | investigate | investigate |
| input | investigate | investigate | investigate | investigate |
| automation/accessibility | investigate | investigate | investigate | investigate |
| assets | investigate | investigate | investigate | investigate |
| local/device transport | desktop | device/emulator | device/simulator | desktop/simulator |
| CI host | Windows | configured Android host | macOS | macOS |

The final document replaces every `investigate` cell with a supported, degraded, unsupported, or
deferred result backed by evidence. This charter uses the term only to define M15's work; the final
M15 design may contain no unresolved cells.

## 4. Logical contract investigation

The baseline study covers:

- roots from `Application`, `Window`, and page/navigation structures;
- children and parents through `IVisualTreeElement`;
- identity across handler creation, disconnection, and navigation;
- `BindableObject` properties, local values, bindings, defaults, and read-only keys;
- resources at element, page, window, and application scope;
- commands and `CanExecute`;
- semantic descriptions and automation identifiers;
- handler presence, `VirtualView`, and `PlatformView`;
- logical observation across navigation, collection changes, and property changes.

The design must distinguish the MAUI logical tree from each native visual tree. A client can tell
which layer produced a node; node ids never alias a logical element and its platform view.

## 5. Native backend investigation

For each platform, M15 maps:

- native roots and popup surfaces;
- property detail beyond MAUI bindable properties;
- screenshot and pixel-hash paths;
- routed, semantic, and raw input paths;
- automation or accessibility action providers;
- platform asset identifiers and resource URIs;
- native window and dialog boundaries;
- lifecycle and dispatcher behavior.

M15 decides whether native nodes belong in the initial MAUI implementation or later per-platform
milestones. The recommended default is logical nodes first, with native nodes deferred unless they
are required to implement a baseline tool honestly.

## 6. Transport and discovery investigation

Desktop discovery files and named pipes do not cover physical mobile devices. M15 separates the
UI RPC contract from connection discovery and evaluates:

- named pipes for Windows desktop;
- loopback or forwarded TCP for emulators and devices;
- `adb forward` on Android;
- simulator and device forwarding on Apple platforms;
- authentication, token provisioning, and certificate needs;
- device selection and process identity;
- app suspend, resume, termination, and reconnection;
- firewall and local-network permission effects;
- whether the MCP server launches or supervises a transport bridge.

The design chooses one transport for the first MAUI implementation stage. Other platforms receive
explicit later stages rather than an unbounded first milestone.

## 7. Security requirements

Any device transport must preserve or strengthen the desktop threat model:

- explicit developer opt-in;
- per-launch credentials;
- no unauthenticated UI methods;
- bounded pre-authentication frames;
- no credential material in tool output or logs;
- one clearly identified target app and device;
- encrypted transport whenever traffic can leave loopback or a trusted forwarding channel;
- cleanup or expiry for stale discovery data and credentials.

M15 includes a threat model for every proposed transport.

## 8. Attach and packaging investigation

M15 compares attach shapes through `MauiAppBuilder`, dependency injection, and application
lifecycle hooks. It selects an API that supports consumer debug gating and platform startup order.

The package study decides whether one multi-targeted `XamlMcp.Maui` package suffices or whether a
small common package plus platform packages gives clearer dependency and capability boundaries.
The decision must account for trimming, NativeAOT constraints where relevant, handler discovery,
and platform workload requirements.

## 9. Protocol decisions

M15 audits the stable protocol against MAUI and records:

- baseline logical capabilities;
- native backend capabilities per platform;
- degraded property, style, screenshot, input, and observation behavior;
- asset-identifier semantics, including logical names that are not absolute URIs;
- any new fields needed to distinguish logical and native layers;
- any required protocol-version bump;
- the relationship between desktop discovery schema and device discovery.

MAUI visual states do not become Avalonia pseudo-classes. A visual-state feature requires its own
cross-framework design.

## 10. Test strategy output

The final design defines:

- cross-platform logical service tests;
- handler lifecycle tests;
- one live host per first-stage platform;
- emulator/simulator and physical-device responsibilities;
- screenshot and input proof on each enabled backend;
- transport authentication and reconnection tests;
- a real MCP workflow;
- fresh-template package gates;
- a CI matrix with explicit host requirements.

An enabled capability requires a live proof on each platform that advertises it.

## 11. Staged implementation output

M15 produces ordered implementation milestones rather than one cross-platform mega-milestone.
The default staging recommendation is:

1. common MAUI logical tree, properties, resources, commands, and observation;
2. Windows backend and desktop transport;
3. Android transport and native capability backend;
4. iOS and Mac Catalyst transport and native capability backends.

Research may change the order when evidence shows another sequence reduces risk. The final design
must name the chosen order and the dependency between stages.

## 12. Deliverables

M15 produces:

1. a complete MAUI logical contract ledger;
2. a platform capability matrix with no unresolved cells;
3. handler and native-backend findings;
4. a transport and discovery design;
5. a threat model;
6. an attach and package design;
7. a protocol-version recommendation;
8. a test matrix;
9. bounded staged implementation milestones;
10. framework feature-matrix logical and platform entries;
11. roadmap and authoritative-design amendments.

## 13. Exit criteria

M15 closes when:

- every baseline contract member has a MAUI logical path or explicit classification;
- the platform matrix contains no unresolved cells;
- the first implementation platform and transport are explicit;
- logical and native node identity cannot be confused;
- the security model covers device discovery and transport;
- package and attach decisions are explicit;
- each enabled capability has a named live proof;
- implementation is decomposed into bounded stages;
- reviewers approve the design.

## 14. Non-goals

Subject to Amendment A1, M15 excludes:

- a promise of identical native fidelity across platforms;
- support for platforms no longer supported by Microsoft when M15 starts;
- third-party MAUI control suites;
- permanent dependence on Appium or another external automation product;
- silent fallback from logical nodes to unrelated native nodes.
