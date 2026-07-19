# M15 MAUI agent architecture

## Shipped boundary

`XamlMcp.Maui` 0.1 targets .NET MAUI 10.0.80 and ships a Windows-first logical agent. The package
has a neutral `net10.0` target for logical services and tests, plus
`net10.0-windows10.0.19041.0` for lifecycle attachment. Consumer applications call
`MauiAppBuilder.UseXamlMcp()` inside their own `#if DEBUG` block.

The package keeps protocol version 1. Every node ref identifies an `IVisualTreeElement` in the
current logical snapshot. `IElementHandler.PlatformView` is never recorded, returned, or silently
substituted. Adding native nodes requires a future protocol with an explicit layer discriminator.

## Components

| Component | Responsibility |
|---|---|
| `MauiAgentBuilderExtensions` | Registers the Windows first-window lifecycle callback |
| `MauiAgentRuntime` / `MauiAgentLifetime` | Starts one desktop server, refreshes its title, and disposes it at process exit |
| `MauiDispatcher` | Serializes work on `IDispatcher` with timeout and outcome-indeterminate errors |
| `MauiNodeRegistry` | Issues weak, snapshot-scoped logical node identities |
| `MauiTreeService` | Walks `IVisualTreeElement`, searches type/name/text, and returns ancestors |
| `MauiPropertyService` | Enumerates public `BindableProperty` fields and performs bounded set/clear operations |
| `MauiResourceService` | Reads nearest-first element and application resource dictionaries |
| `MauiCommandService` | Discovers public `ICommand` slots, checks `CanExecute`, and invokes `command` |
| `MauiInspectorEndpoint` | Publishes capabilities and routes or rejects every protocol method |

Property enumeration is intentionally incomplete. MAUI has no public API for enumerating its full
private value store, so the service uses public static `BindableProperty` fields from the type
hierarchy and reports only `Local` or `Default` priority. Bindings, templates, controls,
collections, and other complex values are readable summaries but not writable values.

## Capability contract

Enabled capabilities are `tree` (logical scope only), `search` by type/name/text, `ancestors`,
`props`, `set-prop`, `resources`, `action`, and `action.command`. The action service accepts only
the `command` pattern.

Styles, style/pseudo-class search, pseudo-class mutation, screenshots, routed/raw input, assets,
open-asset, observation, and non-command action verbs return typed `unsupported-capability`
errors. Capability flags and executable routes are built from the same endpoint table.

## Evidence

| Behavior | Passing evidence |
|---|---|
| Registry, dispatch, logical traversal, search, ancestors | `MauiNodeRegistryTests`, `MauiDispatcherTests`, `MauiTreeServiceTests` |
| Values, public property catalog, resources, commands | `MauiValueCodecTests`, `MauiPropertyServiceTests`, `MauiResourceServiceTests`, `MauiCommandServiceTests` |
| Exact capabilities and route/error contract | `MauiInspectorEndpointTests` |
| Fluent attach, single start, title refresh, cleanup | `MauiAgentBuilderExtensionsTests`, `MauiAgentLifetimeTests` |
| Real Windows process and authenticated agent workflow | `LiveMauiAgentTests` |
| Public MCP list/attach/inspect/mutate/resource/command path | `LiveMauiMcpTests` |

The live fixture is an unpackaged Windows MAUI application. It contains named label, entry, and
button nodes, page and application resources, a bindable property, and a command whose result is
read back through `props`.

## Package and lifecycle limits

- Windows is the only attached and live-verified platform in M15.
- One MAUI `Application` dispatcher and its `Application.Windows` collection define the session.
- The package does not decide whether a consumer build is safe to expose; the consumer owns debug
  gating.
- Trimming and NativeAOT are not claimed by M15.
- Handler recreation does not change logical object identity, because handlers are outside the
  registry.
