# M15 MAUI platform matrix

This matrix separates the shipped common logical implementation from an enabled platform attach.
Code reuse alone is not a support claim. A platform becomes shipped only after its transport,
lifecycle, package, and live MCP gates pass on an emulator or simulator and a physical device where
one exists.

| Area | Windows | Android | iOS | Mac Catalyst |
|---|---|---|---|---|
| Application/window roots | Shipped: `Application.Windows` | Planned M19 | Planned M20 | Planned M21 |
| Logical tree/search/ancestors | Shipped | Planned M19 reuse | Planned M20 reuse | Planned M21 reuse |
| Bindable properties | Shipped, public-field inventory is incomplete | Planned M19 reuse | Planned M20 reuse | Planned M21 reuse |
| Resources | Shipped | Planned M19 reuse | Planned M20 reuse | Planned M21 reuse |
| Command actions | Shipped, `ICommand` only | Planned M19 reuse | Planned M20 reuse | Planned M21 reuse |
| Native `PlatformView` nodes | Deferred; requires protocol v2 design | Deferred; requires protocol v2 design | Deferred; requires protocol v2 design | Deferred; requires protocol v2 design |
| Styles / visual states | Unsupported in v1 slice | Deferred | Deferred | Deferred |
| Screenshot / pixel hash | Unsupported in v1 slice | Deferred | Deferred | Deferred |
| Input / native automation | Unsupported in v1 slice | Deferred | Deferred | Deferred |
| Assets | Unsupported in v1 slice | Deferred | Deferred | Deferred |
| Observation | Unsupported in v1 slice | Deferred | Deferred | Deferred |
| Transport | Shipped named pipe | Candidate: authenticated loopback behind `adb forward` | Deferred pending trusted encrypted forwarding | Deferred pending trusted encrypted forwarding |
| Required live hosts | Windows interactive desktop | Android emulator and physical device | iOS simulator and physical device on macOS | Mac Catalyst app on macOS |

## Promotion gates

M19 Android must prove debug opt-in, device/app selection, per-launch authentication, suspend and
reconnect behavior, emulator and physical-device workflows, and a fresh package install before it
can advertise logical capabilities.

M20 iOS must first establish an encrypted trusted forwarding path that works on simulator and
physical hardware without exposing credentials in logs, discovery, or MCP output. M21 applies the
same security rule to Mac Catalyst and must also prove desktop lifecycle and packaging.

Native nodes remain separate work on every platform. No later backend may alias a logical MAUI
element and its native view under the same protocol-v1 node identity.
