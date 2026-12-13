# CI tests

The [Tests workflow](../../.github/workflows/test.yml) runs on branch pushes,
pull requests, and manual dispatch. Its 18 jobs cover all five test projects, Windows desktop
integration, fresh package consumers, and Android emulators. Full-project runs have no test filter;
the additional consumer proofs select their dedicated tests after creating the required package
and application environment.

## Execution matrix

The test-project names below are directories under `tests/`. Linux uses `ubuntu-24.04`; Windows uses
`windows-2025`. CI pins .NET SDK 10.0.405 outside the checkout, leaving local release SDK
selection unchanged.

| Group | Jobs | Runner | Test project and target | Configuration and coverage |
|---|---:|---|---|---|
| Avalonia | 4 | Linux and Windows | `XamlMcp.Tests`, `net10.0` | Release; Avalonia 11.3.18 and 12.1.0 on each OS, with desktop tests enabled on Windows |
| WPF | 1 | Windows | `XamlMcp.Wpf.Tests`, `net10.0-windows` | Debug; full suite, including live samples and desktop tests |
| Driver | 1 | Windows | `XamlMcp.Driver.Tests`, `net10.0-windows` | Release; full suite with desktop tests enabled |
| WinUI | 2 | Windows | `XamlMcp.WinUI.Tests`, `net10.0-windows10.0.26100.0` | Separate Debug and Release full suites; desktop tests enabled |
| MAUI portable | 1 | Linux | `XamlMcp.Maui.Tests`, `net10.0` | Release; device-independent tests |
| MAUI Windows handlers | 1 | Windows | `XamlMcp.Maui.Tests`, `net10.0-windows10.0.26100.0` | Release; Windows-specific tests against the Windows MAUI agent |
| MAUI desktop | 1 | Windows | `XamlMcp.Maui.Tests`, `net10.0` | Debug; full portable target with both desktop flags enabled and a live Windows sample |
| Windows package consumers | 5 | Windows | Existing consumer proofs | Avalonia 11.3.18/12.1.0, WPF, WinUI, and MAUI Windows, each using a fresh local Release package feed |
| Android | 2 | Linux | `XamlMcp.Maui.Tests`, `net10.0`, driving `net10.0-android` apps | Debug; full portable target plus live and package-consumer proofs on API 24 and API 35 |

The two MAUI test targets contain different tests. The Windows target compiles the Windows handler
tests; live Windows process tests are in the portable target and therefore need the separate MAUI
desktop job. Scoped `XamlMcpMauiTargetFrameworks` and `XamlMcpMauiTestTargetFrameworks` properties select
the required MAUI target without retargeting the shared `net8.0` projects.

## Diagnostic attachment and consumers

WPF's attachment call is conditional on the consuming application's `DEBUG` symbol, so its live
sample suite runs in Debug. Its consumer proof separately builds Release and verifies that no
discovery credential is emitted, then exercises the Debug consumer against Release-built packages.
WinUI runs both complete configurations; its sample-dependent tests need Debug, while its package
proof exercises explicitly enabled diagnostics in a self-contained Release consumer.

Avalonia consumers run in Release with `XAML_MCP=1`. MAUI Windows and Android consumers use Debug
applications. All consumer feeds are packed in Release. The scripts verify restored package sources
and execute the existing consumer assertions, including lifecycle and cleanup checks.

## Failures and environment limits

`Invoke-TestProject.ps1` preserves a failing `dotnet test` exit as a script failure. It also requires a
fresh, nonempty TRX report with a normal successful outcome and zero failed, errored, aborted, or
timed-out results. Every result must be passed or explicitly skipped, and skipped test names are
printed. Missing evidence and a zero-test run fail validation.

An environment-dependent test can be skipped in a job that does not supply its prerequisites.
Desktop and package-consumer jobs provide those environments separately. The MAUI desktop job requires
live agent, MCP, Windows capability, and driver tests. Android jobs require live capability, MCP, and
transport tests. Each required class must appear in the report and all its tests must pass.
API 24 verifies the supported behavior without screenshots, while API
35 exercises screenshots, whose platform minimum is API 26.

The physical-device test needs authorized external hardware and `XAMLMCP_ANDROID_PHYSICAL=1`; it
remains an explicit skip on hosted emulators. BenchmarkDotNet measurements and calibrated performance
budgets remain in the [local performance harness](../performance/README.md).

Matrix jobs use `fail-fast: false`, so a failure does not cancel the other matrix entries. Within an
Android job, a failed full-suite run still allows the independent package-consumer proof to run;
both failures are retained and make the job fail. The emulator step also runs after a failed live
host prebuild, whose failure remains fatal. Failed prerequisites or cancellation can still prevent
later execution. Test and consumer evidence uploads run even after failures.

## Helpers and local reproduction

Run the helpers from the repository root with PowerShell 7 and the platform's prerequisites. On
Windows, first run `dotnet restore src/XamlMcp.Driver/XamlMcp.Driver.csproj` for suites that build the
server: its Driver payload is built outside the normal restore graph. For example, the full Avalonia
12 suite then uses the following. Windows desktop coverage requires an interactive session and the
explicit desktop-test flag:

```powershell
if ($IsWindows) {
    $env:XAMLMCP_DESKTOP_TESTS = '1'
}
./eng/ci/Invoke-TestProject.ps1 `
  -Project tests/XamlMcp.Tests/XamlMcp.Tests.csproj `
  -Configuration Release `
  -ResultsDirectory artifacts/tests `
  -ResultName avalonia12 `
  -Properties @('AvaloniaTestVersion=12.1.0')
```

Use a fresh result name or directory for each run. `-Framework` optionally selects a test target;
`-Properties` accepts `Name=Value` entries without a `-p:` prefix. The default configuration is Release.
`-RequiredTestClasses` accepts fully qualified class names for live suites that must run and pass.

`New-TestPackageFeed.ps1` accepts `-Framework Avalonia|Wpf|WinUI|MauiWindows|MauiAndroid`,
`-PackageVersion`, and a new or empty `-OutputDirectory`. It packs the selected agent and required
shared packages plus the server, restoring the separately built Driver on Windows. The workflow
then calls the existing `tests/*AttachProbe/run-consumer-proof.ps1` for that framework.
`Invoke-AndroidTests.ps1` combines the full portable suite and Android consumer proof inside an
already provisioned emulator environment.

CI feeds and artifacts do not replace the complete reviewed release proof, publish packages, or
approve a release. Follow the [release guide](../../docs/preview-release.md) for those steps.
