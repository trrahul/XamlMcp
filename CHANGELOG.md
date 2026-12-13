# Changelog

This file records notable user-facing changes to XamlMcp.

## [Unreleased]

### Added

- Added Avalonia `pseudo-classes` discovery for declared, inherited, and currently active names,
  with activation/declaration flags and bounded results.
- Added effective Avalonia binding modes for recognized runtime expressions, including guarded
  `MultiBinding` behavior on Avalonia 11.3.18 and 12.1.0.
- Added ordered, bounded Avalonia `MultiBinding` child diagnostics, including nested inputs,
  individual values and errors, and the aggregate converter type. Inapplicable parent path/source
  fields no longer mark diagnostics as degraded.
- Added bounded, structured details for retained Avalonia binding exceptions, including aggregate
  branches and shallow typed `Exception.Data` entries. Missing or omitted details remain explicit
  diagnostic gaps.

See the [Avalonia constraints](docs/framework-feature-matrix.md#avalonia) for runtime guards,
binding tree limits, and exception capture bounds.

### Fixed

- Preserved queued Unix named-pipe connections when the active diagnostic session ends, allowing
  waiting clients to attach without losing their connection.
- Allowed Windows named-pipe clients to read an authentication rejection after another client
  attaches, preserving the final error response without blocking the next attachment.

## [1.0.0] - 2026-12-05

First stable release. It contains the same functionality as `1.0.0-preview.3`.

### Known limitations

- Framework capabilities still differ. WinUI and .NET MAUI do not yet provide binding or XAML
  failure diagnostics. iOS and Mac Catalyst remain unsupported. See the
  [framework feature matrix](docs/framework-feature-matrix.md) for details.

## [1.0.0-preview.3] - 2026-08-05

### Added

- Added durable element locators, explicit ambiguity errors, deterministic waiting, coordinate hit
  testing, compact semantic trees, XAML source locations, and screenshot node maps.
- Added binding diagnostics for Avalonia and WPF, plus bounded action-correlated XAML failure
  evidence for both frameworks.
- Added rebuild-aware attachment so clients can reconnect safely after an application restarts.
- Added `xamlmcp init`, `xamlmcp check`, and `xamlmcp run` for client setup, installation checks,
  and repeatable public-tool scenarios.

### Improved

- Improved cross-framework consistency, replacement attachment, wait and hit-test behavior,
  screenshot mapping, and WPF action completion.

### Known limitations

- Framework capabilities still differ. WinUI and .NET MAUI do not yet provide binding or XAML
  failure diagnostics. iOS and Mac Catalyst remain unsupported. See the
  [framework feature matrix](docs/framework-feature-matrix.md) for details.

## [1.0.0-preview.2] - 2026-08-01

### Added

- Added a shared MCP inspection and interaction surface for Avalonia, WPF, unpackaged WinUI 3,
  and .NET MAUI on Windows and Android.
- Added authenticated local discovery, property and resource inspection, screenshots, input,
  actions, assets, and bounded change observation.
- Added optional Windows driver tools for native dialogs and top-level window management.

### Known limitations

- This preview required framework-specific diagnostic opt-in and had different capability levels
  across supported frameworks.
