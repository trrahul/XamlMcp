# WinUI Windows SDK 19041 build spike

**Date:** 2026-07-23

**Repository commit:** `521c73e02956bcea36fa8f768d688bd1bb9ee369`

**Host SDK:** .NET SDK `10.0.302`

## Question

Can the `XamlMcp.WinUI` product project lower its compile target from
`net8.0-windows10.0.26100.0` to `net8.0-windows10.0.19041.0` without changing its source?

## Method

Temporarily change only the `TargetFramework` in
`src/XamlMcp.WinUI/XamlMcp.WinUI.csproj` to
`net8.0-windows10.0.19041.0`, then run:

```powershell
dotnet build src/XamlMcp.WinUI/XamlMcp.WinUI.csproj -c Release
```

Restore the tracked project file to its original 26100 target after the command. The M18
implementation task owns the permanent target change and package-consumer proof.

## Result

The project and its three dependencies restored and built successfully. The WinUI output was:

```text
src\XamlMcp.WinUI\bin\Release\net8.0-windows10.0.19041.0\XamlMcp.WinUI.dll

Build succeeded.
    0 Warning(s)
    0 Error(s)
```

This is compile evidence only. The M18 release gate must still restore, publish, launch, attach,
exercise, and clean up a fresh self-contained unpackaged consumer targeting exactly
`net8.0-windows10.0.19041.0`.
