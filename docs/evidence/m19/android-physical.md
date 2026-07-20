# M19 Android physical-device evidence

Status: optional and unrun. This physical-device suite does not govern M19 closeout or tagging.

`LiveMauiAndroidPhysicalTests` is implemented and requires both opt-ins:

```powershell
$env:XAMLMCP_ANDROID_LIVE='1'
$env:XAMLMCP_ANDROID_PHYSICAL='1'
$env:XAMLMCP_ANDROID_DEVICE='<physical-device-serial>'
dotnet test tests/XamlMcp.Maui.Tests --filter FullyQualifiedName~LiveMauiAndroidPhysical
```

The selected device must be authorized, online, non-emulated, and API 26 or later. The test covers
transport, root and node screenshots, routed input, platform actions, packaged assets, structural
observation, ADB reconnect, process restart, and forwarded-port cleanup.

The current machine has only `emulator-5554`. With both opt-ins set to that serial, discovery skips
the test with `Physical-device tests reject emulator devices.` This verifies that the optional lane
cannot accept emulator evidence, but it does not constitute physical-device evidence. The rejection
was reverified on the review-fixed tree on 2026-07-20.

After an optional physical run, record the sanitized device API level, ABI, package version, command
summary, test result, and cleanup result here. Do not record the device serial, descriptor token,
private path, or forwarded ports.
