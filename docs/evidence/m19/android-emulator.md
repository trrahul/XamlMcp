# M19 Android emulator evidence

Status: passed on 2026-07-19; reverified on packaged-runtime commit `569edc9` on 2026-07-20.

## Environment

- Android Emulator 36.6.11.0, AVD `XamlMcp_API_35`
- Device serial `emulator-5554`
- Android API 35, x86_64 ABI, model `sdk_gphone64_x86_64`
- `ro.kernel.qemu=1`
- Windows host with the .NET 10 Android workload and ADB

The emulator ran headlessly. A visible emulator window is not required by the test lane.

## Command

```powershell
$env:XAMLMCP_ANDROID_LIVE='1'
$env:XAMLMCP_ANDROID_DEVICE='emulator-5554'
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -c Debug --filter FullyQualifiedName~LiveMauiAndroid
Remove-Item Env:XAMLMCP_ANDROID_DEVICE
Remove-Item Env:XAMLMCP_ANDROID_LIVE
```

Result: 3 passed, 2 expected skips, 0 failures in one host lifecycle (2m09s). The skips were the
separately gated fresh-package-consumer and optional physical-device tests; the physical suite was
not run.

## Coverage

The transport test validated private-descriptor authentication, wrong-token rejection,
background/resume, force-stop/restart with new process identity and credentials, ADB reconnect,
reattach, and owned-forward cleanup.

The live-agent test validated logical tree/search/ancestors, properties and mutation, degraded
styles, resources and commands, root and node PNG screenshots, routed click/move/wheel/key/type,
all advertised actions, packaged assets, observation categories, scoped snapshots, pixel hashes,
and typed rejection of raw input, pseudo-classes, and native scope.

The real MCP test validated sanitized application listing, opaque instance attach, inspection,
mutation, rendering, interaction, observation, and asset access. Driver tools remained unavailable
for the Android instance.

No descriptor token, private path, or forwarded port was retained in this evidence.
