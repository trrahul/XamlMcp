[CmdletBinding()]
param(
    [string] $SdkBaseline = '10.0.301',
    [switch] $WhatIf
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'Test-ReleasePreflight.ps1')

if (
    -not $IsWindows -or
    [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne
        [Runtime.InteropServices.Architecture]::X64 -or
    [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture -ne
        [Runtime.InteropServices.Architecture]::X64
) {
    throw [PlatformNotSupportedException]::new(
        'Release environment bootstrap requires a Windows x64 host and process.'
    )
}
Assert-ReleaseSdkVersion -Version $SdkBaseline

$temporaryDirectory = Join-Path (
    [IO.Path]::GetTempPath()
) ("xamlmcp-release-bootstrap-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temporaryDirectory -ErrorAction Stop | Out-Null
try {
    $pin = [ordered]@{
        sdk = [ordered]@{
            version = $SdkBaseline
            rollForward = 'latestPatch'
            allowPrerelease = $false
        }
    }
    $pinPath = Join-Path $temporaryDirectory 'global.json'
    [IO.File]::WriteAllText(
        $pinPath,
        ($pin | ConvertTo-Json -Depth 3),
        [Text.UTF8Encoding]::new($false)
    )

    $dotnetCliHome = Join-Path $temporaryDirectory 'dotnet-cli-home'
    [IO.Directory]::CreateDirectory($dotnetCliHome) | Out-Null
    $dotnetEnvironment = New-ReleaseDotnetEnvironment -CliHome $dotnetCliHome
    $priorDotnetEnvironment = @{}
    foreach ($name in $dotnetEnvironment.Keys) {
        $priorDotnetEnvironment[$name] = [Environment]::GetEnvironmentVariable(
            $name,
            [EnvironmentVariableTarget]::Process
        )
        [Environment]::SetEnvironmentVariable(
            $name,
            [string] $dotnetEnvironment[$name],
            [EnvironmentVariableTarget]::Process
        )
    }
    try {
        Push-Location $temporaryDirectory
        try {
            $sdkOutput = & dotnet --version 2>&1
            $sdkExitCode = $LASTEXITCODE
            if ($sdkExitCode -ne 0) {
                throw [InvalidOperationException]::new(
                    "dotnet --version exited with code $sdkExitCode."
                )
            }
            $sdkVersion = ($sdkOutput | Out-String).Trim()
            Assert-ReleaseSdkVersion -Version $sdkVersion
            Write-Host "Resolved release SDK $sdkVersion."

            $commands = @(
                @('workload', 'install', 'android', 'maui-windows', '--skip-manifest-update'),
                @('workload', 'list')
            )
            foreach ($arguments in $commands) {
                $display = 'dotnet ' + ($arguments -join ' ')
                if ($WhatIf) {
                    Write-Host $display
                    continue
                }

                & dotnet @arguments
                $commandExitCode = $LASTEXITCODE
                if ($commandExitCode -ne 0) {
                    throw [InvalidOperationException]::new(
                        "'$display' exited with code $commandExitCode."
                    )
                }
            }
        }
        finally {
            Pop-Location
        }
    }
    finally {
        foreach ($name in $priorDotnetEnvironment.Keys) {
            [Environment]::SetEnvironmentVariable(
                [string] $name,
                $priorDotnetEnvironment[$name],
                [EnvironmentVariableTarget]::Process
            )
        }
    }
}
finally {
    if (Test-Path -LiteralPath $temporaryDirectory) {
        Remove-Item -LiteralPath $temporaryDirectory -Recurse -Force
    }
}
