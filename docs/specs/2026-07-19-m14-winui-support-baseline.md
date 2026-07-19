# M14 WinUI support and source baseline

- **Date:** 2026-07-19
- **Status:** completed; selected production baseline for the future unpackaged WinUI agent
- **Repository baseline:** `718df44c7d40d39686ee4d5c77bb6f724897a6d1`
- **Purpose:** pin the supported Windows App SDK line, platform floor, deployment cells, source
  evidence, and machine facts used by the M14 investigation

## 1. Decision

M14 researches the current Windows App SDK 2.x line through `Microsoft.WindowsAppSDK` 2.3.1. The
line is Microsoft's Current release and is serviced through 2027-04-29. The previous 1.8 line is in
Maintenance through 2026-09-09. M14 will not choose 1.8 as a production floor because it will leave
support before the proposed WinUI implementation can reasonably ship.

The research executable compiles against Windows SDK `10.0.26100.0`:

```text
TargetFramework: net10.0-windows10.0.26100.0
SupportedOSPlatformVersion: 10.0.17763.0
TargetPlatformMinVersion: 10.0.17763.0
RuntimeIdentifier: win-x64
```

The proposed unpackaged agent starts from this candidate:

```text
TargetFramework: net8.0-windows10.0.26100.0
SupportedOSPlatformVersion: 10.0.17763.0
```

The newer target-platform suffix selects the compile-time SDK surface. The lower supported-platform
value defines the runtime floor. Every API above contract `10.0.17763.0` needs an availability guard
and a lower-platform verification cell.

## 2. Release and platform evidence

| Claim | Decision consequence | Official evidence, accessed 2026-07-19 |
|---|---|---|
| Windows App SDK 2.0 is the Current line; its latest patch is 2.3.1 and servicing ends 2027-04-29 | Use package 2.3.1 for all primary spikes | [Release channels](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/release-channels); [v2.3.1 release](https://github.com/microsoft/WindowsAppSDK/releases/tag/v2.3.1) |
| Windows App SDK 1.8 is in Maintenance; patch `1.8.260710003` ends servicing on 2026-09-09 | Do not select 1.8 as the future production floor | [Release channels](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/release-channels) |
| Windows App SDK supports Windows 10 version 1809, build 17763, and later | Set the candidate runtime floor to `10.0.17763.0` | [Windows versions and SDK overview](https://learn.microsoft.com/en-us/windows/apps/get-started/versioning-overview) |
| Microsoft recommends compiling against the latest stable Windows SDK independently of the minimum OS | Compile against installed SDK `10.0.26100.0`; use platform annotations and runtime guards | [Windows versions and SDK overview](https://learn.microsoft.com/en-us/windows/apps/get-started/versioning-overview) |
| Unpackaged WinUI apps set `WindowsPackageType=None`; the auto-initializer loads the runtime | Test a self-contained unpackaged cell without package identity | [Distribute an unpackaged WinUI 3 app](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/unpackage-winui-app) |
| Framework-dependent unpackaged apps need Windows App SDK runtime packages and bootstrap initialization | Record runtime-install/bootstrap assumptions separately from agent attachment | [Deployment guide for unpackaged apps](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/deploy-unpackaged-apps) |
| Packaged apps and unpackaged apps differ in identity, deployment, and asset behavior | Keep MSIX outside the initial implementation rather than making package identity a development prerequisite | [Packaging overview](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/packaging/) |

Only stable APIs may define the production design. Preview and experimental releases may explain a
rejected alternative but cannot raise the required consumer floor.

## 3. Deployment decision

| Cell | Package identity | Runtime layout | M14 purpose |
|---|---:|---|---|
| Unpackaged, self-contained | No | Windows App SDK binaries published with the app | Prove ordinary desktop attachment, automatic initialization, assets, discovery, rendering, and live test startup without MSIX |

This is the sole M14 development and M17 implementation cell. Development happens against normal
unpackaged output; a fresh publish verifies that all generated XBF/PRI resources and Windows App
SDK binaries are present. MSIX identity, signing certificates, framework-dependent package
installation, and store distribution are deferred. They are not required for attach, discovery,
inspection, or the opaque asset contract.

M14 excludes a single-file distribution gate. It does not change the agent's UI semantics and would
expand packaging scope without resolving a charter risk. A later implementation may add it after the
fresh-template gates pass.

## 4. Source pins

The following ignored clones provide source corroboration. Public API documentation and executable
package behavior remain authoritative when source and projections differ.

| Repository | Pin | Use |
|---|---|---|
| `microsoft/WindowsAppSDK` | tag `v2.3.1`, commit `c046292931f5c2cf38ff4362061bb46e6359acc0` | deployment, bootstrap, package, dispatcher, input, and release implementation evidence |
| `microsoft/microsoft-ui-xaml` | commit `3cae15f071f1ab8565f9a7592dbf27f04bafe651` | WinUI tree, property system, resources, visual states, rendering, controls, and automation implementation evidence |

Future source citations name the repository, this commit, the relative file, and line range. If a
later fetch is necessary, the finding records a new hash rather than silently moving the baseline.

## 5. Local verification machine

```text
Operating system: Windows x64, build 26200
.NET SDK: 10.0.301
.NET runtime: 10.0.9
Installed Windows SDK references: 10.0.19041.0, 10.0.26100.0
Windows App SDK CLI template at baseline: absent
```

The absent `dotnet new winui` template does not block the investigation. M14 uses a committed,
standalone research project so its inputs remain reviewable and do not depend on a machine-global
template installation.

## 6. Baseline test result

`dotnet test` passed before M14 research code was added:

```text
XamlMcp.Driver.Tests: 47 passed
XamlMcp.Wpf.Tests: 54 passed
XamlMcp.Tests: 408 passed, 2 skipped opt-in desktop choreography tests
```

An initial `dotnet test --no-restore` reused an Avalonia 12.1 asset graph and correctly failed the
11.3 matrix-pivot guard. A normal restored run passed; no source change was required. M14 gates must
therefore run `dotnet test` with restore when switching Avalonia matrix legs.
