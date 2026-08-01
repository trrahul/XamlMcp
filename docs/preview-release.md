# XamlMcp preview release

The current release is `1.0.0-preview.2`. Pin the full preview version because APIs and package
contents may change before `1.0.0`.

## Choose a package

Applications reference one framework agent:

| Package | Application target |
|---|---|
| `XamlMcp.Avalonia` | Avalonia 11.3.18 and 12.x applications targeting .NET 8 or later |
| `XamlMcp.Wpf` | Modern .NET WPF applications |
| `XamlMcp.WinUI` | Self-contained unpackaged WinUI 3 applications using Windows App SDK 2.3.1 |
| `XamlMcp.Maui` | .NET MAUI 10.0.80 applications on Windows or Android API 24+ |

These supporting libraries install transitively where needed:

- `XamlMcp.Protocol` contains the framework-neutral wire contract.
- `XamlMcp.Agent.Hosting` provides desktop discovery, authentication, and named-pipe hosting.
- `XamlMcp.Windows.Input` provides guarded Windows raw-input support.

`XamlMcp.Server` is different: it is the executable MCP server tool that connects an AI client to
an instrumented application.

## Install an agent

Choose the command for your application:

```powershell
dotnet add package XamlMcp.Avalonia --version 1.0.0-preview.2
dotnet add package XamlMcp.Wpf --version 1.0.0-preview.2
dotnet add package XamlMcp.WinUI --version 1.0.0-preview.2
dotnet add package XamlMcp.Maui --version 1.0.0-preview.2
```

Follow the framework-specific attachment example in the [README](../README.md). Agent attachment
requires an explicit diagnostic build or launch opt-in.

## Install or run the MCP server

Install the server as a global .NET tool:

```powershell
dotnet tool install --global XamlMcp.Server --version 1.0.0-preview.2
```

Or run the package directly:

```powershell
dnx XamlMcp.Server@1.0.0-preview.2
```

Register the pinned package directly with Claude Code or Codex:

```powershell
claude mcp add --scope user xamlmcp -- dnx XamlMcp.Server@1.0.0-preview.2
codex mcp add xamlmcp -- dnx XamlMcp.Server@1.0.0-preview.2
```

If you installed the global tool, replace everything after `--` with `xamlmcp`. Each client starts
the stdio server when needed; no persistent server process is required. The server lists
instrumented applications, authenticates with their per-launch credentials, and exposes the
supported tools.

## Platform requirements

- The server tool requires the .NET 10 runtime.
- Avalonia applications require Avalonia 11.3.18 or 12.x.
- WinUI applications use the `net8.0-windows10.0.19041.0` compile target, Windows 10 1809 runtime
  floor, and an unpackaged self-contained x64 deployment.
- MAUI requires 10.0.80. Android applications require API 24+; screenshots require API 26+.
- iOS and Mac Catalyst are unsupported.
- Native dialogs and top-level window management require Windows and the server's
  `--enable-driver` option.

See the [framework feature matrix](framework-feature-matrix.md) for tool-level support.

## Verify an installation

Confirm that NuGet resolves the requested version:

```powershell
dotnet list package --include-transitive
dotnet tool list --global
```

Launch the instrumented application, then call `list-apps`, `attach`, and `tree` from the MCP
client. A successful `tree` response proves the package, server tool, discovery transport, and
authentication path work together.

## Package upload order

Maintainers publish dependencies before consumers:

1. `XamlMcp.Protocol`
2. `XamlMcp.Agent.Hosting`
3. `XamlMcp.Windows.Input`
4. `XamlMcp.Avalonia`, `XamlMcp.Wpf`, `XamlMcp.WinUI`, and `XamlMcp.Maui`
5. `XamlMcp.Server`

All eight packages use the same version.
