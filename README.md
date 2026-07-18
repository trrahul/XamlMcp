# XamlMcp

An MCP-based AI inspection toolkit for XAML UI frameworks — let an AI assistant inspect and
drive a running app you build: walk the visual/logical tree, read and write properties, inspect
styles and resources, take screenshots, and toggle pseudo-classes, over a local named pipe.

**Status: early preview.** The wire protocol is provisional until the second framework agent
validates it. Supported matrix: **Avalonia today, WPF planned, WinUI/MAUI not planned.**

## Packages

| Package | What it is |
|---|---|
| `XamlMcp.Avalonia` | In-process agent for Avalonia apps (net8.0, Avalonia 11.3+ and 12.x) |
| `XamlMcp.Protocol` | Shared JSON-RPC contract — DTOs and framing; no UI-framework dependency |
| `XamlMcp.Server` | Stdio MCP server (`dotnet tool`, command `xamlmcp`) — in development |

## Quick start (preview)

Add the agent to your Avalonia app and attach it during startup:

```csharp
using XamlMcp.Avalonia;

public static AppBuilder BuildAvaloniaApp()
    => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .AttachXamlMcp();   // inert unless XAML_MCP=1 is set at launch
```

Launch the app with the environment variable `XAML_MCP=1`. The agent writes a discovery file
under `%LOCALAPPDATA%/XamlMcp/instances/` and serves JSON-RPC 2.0 on the named pipe
`xamlmcp.<pid>`, guarded by a per-launch token from the discovery file. The MCP server that
connects AI clients to running agents ships in an upcoming preview.

Security model in one line: dev-gated attach (compiled out of your Release builds via the
`[Conditional("DEBUG")]` overload, or env-gated for the builder overload), mandatory token
handshake before any other call, one authenticated session at a time.

## License

Apache-2.0 — see [LICENSE](LICENSE).
