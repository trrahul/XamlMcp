# M19 fresh package-consumer evidence

## Windows package consumer

Status: passed on 2026-07-19 during Task 10.

Candidate `0.19.0-consumer.20260719152004` was packed into an isolated local feed. A package-only
Windows MAUI probe with no project references restored into an isolated cache, published, launched,
and completed PID and instance attach, tree inspection, property mutation, screenshot, raw input,
platform action, observed command, and packaged-asset access.

The current managed runner cannot repeat raw `SendInput` against a new candidate because it is not
attached to the interactive Windows input desktop: `SetCursorPos` returns false. This is an
environment restriction, not a replacement for the passing Task 10 proof.

## Android package consumer

Status: passed on 2026-07-20.

- Version: `0.19.0-consumer.20260720055313`
- Package: `XamlMcp.Maui.0.19.0-consumer.20260720055313.nupkg`
- SHA-256: `2EC149DFAC32AFFB2DBECF3A33CFCB7B391F01283EEAA988C3654590A3B1047B`
- Device: API 35 x86_64 emulator
- Package-only probe: `tests/MauiAndroidAttachProbe`
- Project references in probe: none

The package archive contained:

- neutral `XamlMcp.Maui.dll` and XML documentation;
- Windows DLL, PRI, and XML documentation;
- Android DLL, AAR, and XML documentation;
- `buildTransitive/XamlMcp.Maui.targets`;
- `README.md` and `XamlMcp.Maui.nuspec`.

The proof restored the probe from the isolated local feed and package cache. A build with
`SupportedOSPlatformVersion=25.0` failed with the documented requirement for version 26.0 or
later. The API-26 build succeeded with zero warnings and errors. The generated APK contained
`assets/xamlmcp/maui-assets.json`.

Before launch, the script cleared the probe package's app data so no descriptor from an earlier run
could survive. The package installed and completed capability discovery, logical tree inspection,
property mutation, node screenshot, routed click, value action, exact packaged-asset access, and
structural observation with a scoped snapshot.

The machine-readable run record is
`artifacts/m19-package/consumer-proof-0.19.0-consumer.20260720055313.json`. Build artifacts are local
and excluded from source control; this document retains the reviewable result and package hash.
