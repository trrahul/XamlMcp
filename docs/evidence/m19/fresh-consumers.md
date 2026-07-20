# M19 fresh package-consumer evidence

## Same-package Windows and Android consumers

Status: passed on 2026-07-20.

- Version: `0.19.0-consumer.20260720123344`
- Package: `XamlMcp.Maui.0.19.0-consumer.20260720123344.nupkg`
- SHA-256: `5545BCF5C31A3BFA1B1CF7E1A73372505F9D24D85BA429692D710C2262F5A110`
- Device: API 35 x86_64 emulator
- Package-only probes: `tests/MauiWindowsAttachProbe` and `tests/MauiAndroidAttachProbe`
- Project references in either probe: none

The package archive contained:

- neutral `XamlMcp.Maui.dll` and XML documentation;
- Windows DLL, PRI, and XML documentation;
- Android DLL, AAR, and XML documentation;
- `buildTransitive/XamlMcp.Maui.targets`;
- `README.md` and `XamlMcp.Maui.nuspec`.

Both probes restored the exact package above from the isolated local feed and a per-run GUID
package cache rooted under the short OS-temp parent `xamlmcp-m19`. The Windows probe published,
launched, and completed PID and instance attach, tree inspection,
property mutation, screenshot, raw input, platform action, observed command, and packaged-asset
access.

The Android build with
`SupportedOSPlatformVersion=25.0` failed with the documented requirement for version 26.0 or
later. The API-26 build succeeded with zero warnings and errors. The generated APK contained
`assets/xamlmcp/maui-assets.json`.

Before launch, the script cleared the probe package's app data so no descriptor from an earlier run
could survive. The package installed and completed capability discovery, logical tree inspection,
property mutation, node screenshot, routed click, value action, exact packaged-asset access, and
structural observation with a scoped snapshot.

The machine-readable run record is
`artifacts/m19-package/consumer-proof-0.19.0-consumer.20260720123344.json`. Build artifacts are local
and excluded from source control; this document retains the reviewable result and package hash.
