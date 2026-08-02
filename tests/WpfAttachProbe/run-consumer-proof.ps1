[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PackageFeed,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')][string]$PackageVersion,
    [Parameter(Mandatory)][string]$RunDirectory
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).ProviderPath
$feed = (Resolve-Path -LiteralPath $PackageFeed -ErrorAction Stop).ProviderPath
New-Item -ItemType Directory -Path $RunDirectory -Force | Out-Null
$runRoot = (Resolve-Path -LiteralPath $RunDirectory).ProviderPath
$name = 'wpf-debug-release-package'
$consumerRoot = Join-Path $runRoot $name
$packages = Join-Path (Join-Path (Split-Path $runRoot -Parent) 'nuget-packages') $name
$releaseOutput = Join-Path $consumerRoot 'release'
$debugOutput = Join-Path $consumerRoot 'debug'
$discovery = Join-Path $consumerRoot 'discovery'
$releaseDiscovery = Join-Path $consumerRoot 'release-discovery'
$results = Join-Path $consumerRoot 'test-results'
$config = Join-Path $consumerRoot 'NuGet.Config'
Import-Module (Join-Path $repoRoot 'eng\release\Release.Common.psm1') -Force

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

function Assert-LocalPackageSources {
    $versionPattern = [regex]::Escape($PackageVersion)
    $metadataFiles = @(Get-ChildItem -LiteralPath $packages -Recurse -Filter '.nupkg.metadata' |
        Where-Object { $_.FullName -match "[\\/]xamlmcp\.[^\\/]+[\\/]$versionPattern[\\/]" })
    if ($metadataFiles.Count -eq 0) { throw 'No restored XamlMcp package metadata was found.' }
    foreach ($metadataFile in $metadataFiles) {
        $source = [string](Get-Content -Raw $metadataFile.FullName | ConvertFrom-Json).source
        if ([Uri]::IsWellFormedUriString($source, [UriKind]::Absolute) -and
            ([Uri]$source).IsFile) { $source = ([Uri]$source).LocalPath }
        if ([IO.Path]::GetFullPath($source).TrimEnd('\', '/') -cne $feed.TrimEnd('\', '/')) {
            throw "Package metadata source is not the current local feed: $($metadataFile.FullName)"
        }
    }
}

New-Item -ItemType Directory -Path $consumerRoot, $packages, $releaseOutput, `
    $debugOutput, $discovery, $releaseDiscovery, $results -Force | Out-Null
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

$probe = Join-Path $PSScriptRoot 'WpfAttachProbe.csproj'
$tests = Join-Path $repoRoot 'tests\XamlMcp.Wpf.Tests\XamlMcp.Wpf.Tests.csproj'
$properties = @(
    '-p:XamlMcpUseProjectReference=false'
    "-p:XamlMcpPackageVersion=$PackageVersion"
    "-p:RestorePackagesPath=$packages"
)
$priorNuGetPackages = $env:NUGET_PACKAGES
$process = $null
$cleanupContext = @{ RunRoot = $consumerRoot; Cleanup = [Collections.Generic.Stack[object]]::new() }
try {
    $env:NUGET_PACKAGES = $packages
    $evaluationText = & dotnet msbuild $probe '-p:XamlMcpUseProjectReference=false' `
        "-p:XamlMcpPackageVersion=$PackageVersion" `
        '-getItem:ProjectReference' '-getItem:PackageReference'
    if ($LASTEXITCODE -ne 0) { throw 'WPF package-consumer project evaluation failed.' }
    $evaluation = $evaluationText -join [Environment]::NewLine | ConvertFrom-Json
    $xamlProjectReferences = @($evaluation.Items.ProjectReference | Where-Object {
        $_.Identity -match '[\\/]src[\\/]XamlMcp\.'
    })
    $xamlPackageReferences = @($evaluation.Items.PackageReference | Where-Object {
        $_.Identity -like 'XamlMcp.*'
    })
    if ($xamlProjectReferences.Count -ne 0 -or
        $xamlPackageReferences.Count -ne 1 -or
        $xamlPackageReferences[0].Identity -cne 'XamlMcp.Wpf' -or
        $xamlPackageReferences[0].Version -cne $PackageVersion) {
        throw 'WPF package evaluation did not resolve exactly one local XamlMcp.Wpf package.'
    }

    Invoke-DotNet restore $probe --configfile $config --packages $packages @properties
    Assert-LocalPackageSources
    Invoke-DotNet build $probe -c Release --no-restore -o $releaseOutput @properties
    $releaseDll = Join-Path $releaseOutput 'WpfAttachProbe.dll'
    $priorDiscovery = $env:XAML_MCP_DIR
    $priorKeepAlive = $env:XAMLMCP_PACKAGE_CONSUMER
    try {
        $env:XAML_MCP_DIR = $releaseDiscovery
        $env:XAMLMCP_PACKAGE_CONSUMER = $null
        Invoke-DotNet $releaseDll
    }
    finally {
        $env:XAML_MCP_DIR = $priorDiscovery
        $env:XAMLMCP_PACKAGE_CONSUMER = $priorKeepAlive
    }
    if (Get-ChildItem -LiteralPath $releaseDiscovery -Filter '*.json') {
        throw 'The WPF Release package consumer emitted a discovery credential.'
    }

    Invoke-DotNet build $probe -c Debug --no-restore -o $debugOutput @properties
    Invoke-DotNet restore $tests --configfile $config --packages $packages `
        "-p:RestorePackagesPath=$packages"
    $dll = Join-Path $debugOutput 'WpfAttachProbe.dll'
    $start = [Diagnostics.ProcessStartInfo]::new('dotnet')
    $start.UseShellExecute = $false
    [void]$start.ArgumentList.Add($dll)
    $start.Environment['XAML_MCP_DIR'] = $discovery
    $start.Environment['XAMLMCP_PACKAGE_CONSUMER'] = '1'
    $process = [Diagnostics.Process]::Start($start)
    if ($null -eq $process) { throw 'Failed to launch the WPF package consumer.' }
    Register-ReleaseOwnership -RunDirectory $consumerRoot -Kind Process -Identity @{
        processId = $process.Id
        startTimeUtcTicks = $process.StartTime.ToUniversalTime().Ticks
    }

    $prior = @{}
    foreach ($variable in @(
        'XAMLMCP_WPF_CONSUMER_DLL', 'XAMLMCP_PACKAGE_CONSUMER_PID',
        'XAMLMCP_PACKAGE_DISCOVERY_DIR', 'XAMLMCP_PACKAGE_FEED',
        'XAMLMCP_PACKAGE_VERSION', 'XAMLMCP_PACKAGE_NUGET_CONFIG')) {
        $prior[$variable] = [Environment]::GetEnvironmentVariable($variable)
    }
    try {
        $env:XAMLMCP_WPF_CONSUMER_DLL = $dll
        $env:XAMLMCP_PACKAGE_CONSUMER_PID = [string]$process.Id
        $env:XAMLMCP_PACKAGE_DISCOVERY_DIR = $discovery
        $env:XAMLMCP_PACKAGE_FEED = $feed
        $env:XAMLMCP_PACKAGE_VERSION = $PackageVersion
        $env:XAMLMCP_PACKAGE_NUGET_CONFIG = $config
        $trx = "$name.trx"
        Invoke-DotNet test $tests -c Debug --no-restore `
            "-p:RestorePackagesPath=$packages" `
            --filter 'FullyQualifiedName~WpfPackageConsumerTests' `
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
    Stop-ReleaseConsumerProcess -Process $process
    $null = Invoke-ReleaseCleanup -Context $cleanupContext
    $env:NUGET_PACKAGES = $priorNuGetPackages
    Assert-ReleaseDiscoveryCleared -DiscoveryDirectory $discovery -Framework 'WPF'
}

Write-Host 'WPF Debug package consumer proof passed against the Release local feed.'
