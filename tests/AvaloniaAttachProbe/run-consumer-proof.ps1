[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PackageFeed,
    [Parameter(Mandatory)][ValidatePattern('^1\.0\.0-preview\.1$')][string]$PackageVersion,
    [Parameter(Mandatory)][string]$AvaloniaVersion,
    [Parameter(Mandatory)][string]$RunDirectory
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).ProviderPath
$feed = (Resolve-Path -LiteralPath $PackageFeed -ErrorAction Stop).ProviderPath
New-Item -ItemType Directory -Path $RunDirectory -Force | Out-Null
$runRoot = (Resolve-Path -LiteralPath $RunDirectory).ProviderPath
$name = 'avalonia-' + $AvaloniaVersion
$consumerRoot = Join-Path $runRoot $name
$packages = Join-Path (Join-Path (Split-Path $runRoot -Parent) 'nuget-packages') $name
$output = Join-Path $consumerRoot 'build'
$discovery = Join-Path $consumerRoot 'discovery'
$results = Join-Path $consumerRoot 'test-results'
$config = Join-Path $consumerRoot 'NuGet.Config'
$module = Join-Path $repoRoot 'eng\release\Release.Common.psm1'
Import-Module $module -Force

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

function Assert-LocalPackageSources {
    $metadataFiles = @(Get-ChildItem -LiteralPath $packages -Recurse -Filter '.nupkg.metadata' |
        Where-Object { $_.FullName -match '[\\/]xamlmcp\.[^\\/]+[\\/]1\.0\.0-preview\.1[\\/]' })
    if ($metadataFiles.Count -eq 0) { throw 'No restored XamlMcp package metadata was found.' }
    foreach ($metadataFile in $metadataFiles) {
        $source = [string](Get-Content -Raw $metadataFile.FullName | ConvertFrom-Json).source
        if ([Uri]::IsWellFormedUriString($source, [UriKind]::Absolute) -and
            ([Uri]$source).IsFile) { $source = ([Uri]$source).LocalPath }
        if ([IO.Path]::GetFullPath($source).TrimEnd('\', '/') -cne
            $feed.TrimEnd('\', '/')) {
            throw "Package metadata source is not the current local feed: $($metadataFile.FullName)"
        }
    }
}

New-Item -ItemType Directory -Path `
    $consumerRoot, $packages, $output, $discovery, $results -Force | Out-Null
$escapedFeed = [Security.SecurityElement]::Escape($feed)
@"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="current-local-feed" value="$escapedFeed" />
    <add key="nuget.org-third-party" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="current-local-feed"><package pattern="XamlMcp.*" /></packageSource>
    <packageSource key="nuget.org-third-party"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath $config -Encoding utf8

$probe = Join-Path $PSScriptRoot 'AvaloniaAttachProbe.csproj'
$tests = Join-Path $repoRoot 'tests\XamlMcp.Tests\XamlMcp.Tests.csproj'
$properties = @(
    "-p:XamlMcpPackageVersion=$PackageVersion"
    "-p:AvaloniaVersion=$AvaloniaVersion"
    "-p:RestorePackagesPath=$packages"
)
$priorNuGetPackages = $env:NUGET_PACKAGES
$process = $null
$cleanupContext = @{ RunRoot = $consumerRoot; Cleanup = [Collections.Generic.Stack[object]]::new() }
try {
    $env:NUGET_PACKAGES = $packages
    Invoke-DotNet restore $probe --configfile $config --packages $packages @properties
    Assert-LocalPackageSources
    Invoke-DotNet build $probe -c Release --no-restore -o $output @properties
    Invoke-DotNet restore $tests --configfile $config --packages $packages `
        "-p:RestorePackagesPath=$packages"

    $dll = Join-Path $output 'AvaloniaAttachProbe.dll'
    if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
        throw "Missing Avalonia package consumer: $dll"
    }
    $start = [Diagnostics.ProcessStartInfo]::new('dotnet')
    $start.UseShellExecute = $false
    [void]$start.ArgumentList.Add($dll)
    $start.Environment['XAML_MCP'] = '1'
    $start.Environment['XAML_MCP_DIR'] = $discovery
    $process = [Diagnostics.Process]::Start($start)
    if ($null -eq $process) { throw 'Failed to launch the Avalonia package consumer.' }
    Register-ReleaseOwnership -RunDirectory $consumerRoot -Kind Process -Identity @{
        processId = $process.Id
        startTimeUtcTicks = $process.StartTime.ToUniversalTime().Ticks
    }

    $prior = @{}
    foreach ($variable in @(
        'XAML_MCP', 'XAMLMCP_AVALONIA_CONSUMER_DLL', 'XAMLMCP_PACKAGE_CONSUMER_PID',
        'XAMLMCP_PACKAGE_DISCOVERY_DIR', 'XAMLMCP_PACKAGE_FEED',
        'XAMLMCP_PACKAGE_VERSION', 'XAMLMCP_PACKAGE_NUGET_CONFIG')) {
        $prior[$variable] = [Environment]::GetEnvironmentVariable($variable)
    }
    try {
        $env:XAML_MCP = '1'
        $env:XAMLMCP_AVALONIA_CONSUMER_DLL = $dll
        $env:XAMLMCP_PACKAGE_CONSUMER_PID = [string]$process.Id
        $env:XAMLMCP_PACKAGE_DISCOVERY_DIR = $discovery
        $env:XAMLMCP_PACKAGE_FEED = $feed
        $env:XAMLMCP_PACKAGE_VERSION = $PackageVersion
        $env:XAMLMCP_PACKAGE_NUGET_CONFIG = $config
        $trx = "$name.trx"
        Invoke-DotNet test $tests -c Release --no-restore `
            "-p:RestorePackagesPath=$packages" `
            --filter 'FullyQualifiedName~AvaloniaPackageConsumerTests' `
            --logger "trx;LogFileName=$trx" --results-directory $results
        $gate = [pscustomobject]@{ status = 'passed' }
        $null = Assert-ReleaseTrxGate -Context @{
            RunRoot = $consumerRoot
            ConsumerResults = $results
        } `
            -Result $gate -Path (Join-Path $results $trx)
    }
    finally {
        foreach ($variable in $prior.Keys) {
            [Environment]::SetEnvironmentVariable($variable, $prior[$variable])
        }
    }
}
finally {
    $null = Invoke-ReleaseCleanup -Context $cleanupContext
    $env:NUGET_PACKAGES = $priorNuGetPackages
    if (Get-ChildItem -LiteralPath $discovery -Filter '*.json' -ErrorAction SilentlyContinue) {
        throw 'Avalonia package consumer left a discovery credential.'
    }
}

Write-Host "Avalonia $AvaloniaVersion package consumer proof passed."
