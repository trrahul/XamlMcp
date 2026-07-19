# M15 .NET MAUI support baseline

- **Captured:** 2026-07-19
- **Framework line:** .NET MAUI 10 on .NET 10
- **Research patch:** 10.0.80
- **Pinned source:** `dotnet/maui` tag `10.0.80`, commit
  `f9b311be07682fbe1714a18eba44d85ef24180fe`
- **Repository start:** `bd3172d1d3952d271f7a49a71a56a2598b5cd834`
- **Research host:** Windows 10 Pro x64, build 26200; .NET SDK 10.0.301

## Decision

M15 uses .NET MAUI 10.0.80. Microsoft's support page lists 10.0.80 as the latest MAUI 10 patch,
released 2026-06-24, with support through 2027-05-11. Microsoft requires the latest servicing level
for support. The investigation therefore supersedes the 10.0.51 Context7 snapshot used during M10
and verifies each Context7 API claim against the pinned 10.0.80 source.

This milestone covers the four product platforms in the approved charter: Android, iOS, Mac
Catalyst, and Windows. MAUI's support policy also names the underlying .NET SDKs for macOS and tvOS,
but MAUI does not expose those as additional product targets in its supported-app platform list.
Tizen and community backends remain outside M15.

Sources, accessed 2026-07-19:

- [.NET MAUI support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/maui)
- [Supported platforms for .NET MAUI apps](https://learn.microsoft.com/en-us/dotnet/maui/supported-platforms?view=net-maui-10.0)
- [What's new in .NET MAUI for .NET 10](https://learn.microsoft.com/en-us/dotnet/maui/whats-new/dotnet-10?view=net-maui-10.0)
- [App lifecycle](https://learn.microsoft.com/en-us/dotnet/maui/fundamentals/app-lifecycle?view=net-maui-10.0)

## Platform and build matrix

| Platform | Research TFM | Supported deployment floor | M15 evidence host | Implementation live gate |
|---|---|---|---|---|
| Windows | `net10.0-windows10.0.19041.0` | Windows 10 1809, build 17763 | Local Windows x64 host | Local/CI unpackaged publish on a Microsoft-supported Windows release |
| Android | `net10.0-android` | Android 5.0, API 21; API 24 is the .NET 10 recommended floor | Pinned source and compile-time surface only | Configured Android emulator plus one physical device |
| iOS | `net10.0-ios` | iOS 11 framework floor; current template deployment floor 15.0 | Pinned source only; Windows requires a networked Mac to build/run | macOS-hosted simulator plus one physical device |
| Mac Catalyst | `net10.0-maccatalyst` | macOS 11 framework floor; current template deployment floor 15.0 | Pinned source only | macOS-hosted Catalyst build, publish, and live workflow |

The pinned template declares Android first, adds iOS and Mac Catalyst on non-Linux hosts, and adds
Windows on Windows (`src/Templates/src/templates/maui-mobile/MauiApp.1.csproj:4-6`). It uses
`WindowsPackageType=None` (`:44`), deployment versions 15.0 for iOS and Mac Catalyst, 21.0 for
Android, and 10.0.17763.0 for Windows (`:46-50`). These template values define the research project;
the official supported-platform page supplies the broader framework floors.

The template declares raw `MauiAsset` files by logical name (`:80`). It consumes
`Microsoft.Maui.Controls` through the workload's `MauiVersion` property (`:84`). M15 pins 10.0.80
explicitly so the local 10.0.20 workload manifest cannot silently select an older Controls package.

## Local workload inventory

The .NET 10.0.301 SDK reports these installed components:

| Workload/component | Installed manifest |
|---|---|
| `maui-windows` | 10.0.20/10.0.100 |
| `android` | 36.1.43/10.0.100 |
| `ios` | 26.5.10284/10.0.100 |
| `maccatalyst` | 26.5.10284/10.0.100 |

The Windows host can run the Windows research executable and inspect or compile compatible shared
source. It cannot supply iOS, physical-device, or Mac Catalyst runtime evidence. M15 classifies
those platform backends from pinned source and assigns live gates to their implementation stages.
No source-only claim becomes shipped or fully supported.

## Contract anchors

The pinned source confirms the two layers that drive the M15 design:

- `IVisualTreeElement.GetVisualChildren()` and `GetVisualParent()` define the logical traversal
  surface (`src/Core/src/Core/IVisualTreeElement.cs:7-16`).
- `IElementHandler.PlatformView` and `VirtualView` expose distinct native and logical objects
  (`src/Core/src/Handlers/IElementHandler.cs:7-47`).
- `ElementHandler` creates, connects, disconnects, and clears `PlatformView` independently from
  `VirtualView` (`src/Core/src/Handlers/Element/ElementHandler.cs:34-149`).

M15 starts with logical nodes only. A future native-node surface must add an explicit layer
discriminator in a new exact-match protocol version; it cannot alias a logical node id or encode a
layer into `Type` or `Name`.

## Evidence rules

Each official documentation claim records its URL and 2026-07-19 access date. Each source claim
records the `10.0.80` tag, commit, relative path, and line range. Each executable claim records the
case id, command, OS build, SDK/workload/package versions, configuration, and JSON result.

Windows cases can establish `full`, `degraded`, `conditional`, `unsupported`, or `not-applicable`
results. Source-only Android and Apple cells remain `deferred` or `unsupported` until their named
live gates pass. The final matrix contains no investigative placeholder cells.

## Preserved concurrent work

At capture time, the shared worktree contained uncommitted M14 plan, ledger, runner, and verifier
changes plus `.mcp.json`, the malformed scratchpad path, and `docs/plans/M18-packaging-release.md`.
M15 does not stage, edit, stash, or revert those paths. Every M15 commit stages exact paths.
