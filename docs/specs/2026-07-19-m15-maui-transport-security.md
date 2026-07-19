# M15 MAUI transport and security decision

## Windows decision

M15 reuses `XamlMcp.Agent.Hosting`: a per-process named pipe, a per-launch 256-bit random token,
mandatory token-first authentication, current-user pipe protection, bounded frames, owner-local
discovery files, one authenticated session, and cleanup on process exit. `UseXamlMcp()` starts the
host only after MAUI creates its first Windows window.

The consumer must place `UseXamlMcp()` inside `#if DEBUG` or an equivalent explicit development
gate. The package cannot infer the consuming application's build configuration.

## Threats and controls

| Threat | M15 control |
|---|---|
| Another local user connects | `PipeOptions.CurrentUserOnly` plus the launch token |
| A client calls methods before authentication | Token-first handshake rejects and closes the session |
| Credentials leak through MCP | `list-apps`, errors, and logs omit pipe names and tokens |
| Stale discovery points at a reused PID | Discovery includes process start time and is pruned by the server |
| A request consumes unbounded memory or UI time | Framing, tree/result caps, and dispatcher deadlines |
| Release builds expose the inspector accidentally | Consumer-owned compile-time debug gate |
| Native objects escape the declared trust boundary | The registry accepts logical MAUI objects only |

The inspector remains a privileged developer surface: an authenticated client can read UI values,
mutate bindable properties, and execute exposed commands. Authentication limits who can connect; it
does not sandbox command effects.

## Android candidate

M19 should bind an authenticated TCP listener to device loopback only and reach it through an
explicit `adb forward` mapping. The MCP side must select one device and app instance, receive a
fresh per-launch credential through a trusted setup step, retain the current pre-auth frame limits,
and remove forwarding and discovery state on detach. Binding to all interfaces or relying on the
forwarding channel without application authentication is forbidden.

## Apple deferral

iOS and Mac Catalyst transport is deferred until a trusted forwarding mechanism is proven on both
simulator and physical hardware. Any path that can leave loopback must be encrypted and authenticate
the app endpoint. Tokens may not appear in command lines, normal logs, crash reports, or MCP tool
output. Bonjour or local-network discovery alone is insufficient because discovery is not trust.

Each later platform must test credential expiry, stale process/device selection, reconnect after
suspend, cleanup after termination, malicious pre-auth frames, and refusal of unauthenticated UI
methods before support is enabled.
