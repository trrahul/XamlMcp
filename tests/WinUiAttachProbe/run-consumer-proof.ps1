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
$name = 'winui-19041'
$consumerRoot = Join-Path $runRoot $name
$packages = Join-Path (Join-Path (Split-Path $runRoot -Parent) 'nuget-packages') $name
$publish = Join-Path $consumerRoot 'publish'
$discovery = Join-Path $consumerRoot 'discovery'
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

New-Item -ItemType Directory -Path $consumerRoot, $packages, $publish, `
    $discovery, $results -Force | Out-Null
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

$probe = Join-Path $PSScriptRoot 'WinUiAttachProbe.csproj'
$tests = Join-Path $repoRoot 'tests\XamlMcp.WinUI.Tests\XamlMcp.WinUI.Tests.csproj'
[xml]$probeXml = Get-Content -LiteralPath $probe
if (@($probeXml.SelectNodes('//ProjectReference') | Where-Object {
    $_.Include -match '[\\/]src[\\/]XamlMcp\.'
}).Count -ne 0) { throw 'WinUI package consumer contains a XamlMcp ProjectReference.' }
$properties = @(
    "-p:XamlMcpPackageVersion=$PackageVersion"
    "-p:RestorePackagesPath=$packages"
)
$priorNuGetPackages = $env:NUGET_PACKAGES
$process = $null
$cleanupContext = @{ RunRoot = $consumerRoot; Cleanup = [Collections.Generic.Stack[object]]::new() }
try {
    $env:NUGET_PACKAGES = $packages
    Invoke-DotNet restore $probe -r win-x64 --configfile $config --packages $packages @properties
    Assert-LocalPackageSources
    Invoke-DotNet publish $probe -c Release -r win-x64 --self-contained true `
        --no-restore -o $publish @properties
    Invoke-DotNet restore $tests -r win-x64 --configfile $config --packages $packages `
        "-p:RestorePackagesPath=$packages"
    $exe = Join-Path $publish 'WinUiAttachProbe.exe'
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf) -or
        -not (Get-ChildItem -LiteralPath $publish -Filter '*.xbf') -or
        -not (Get-ChildItem -LiteralPath $publish -Filter '*.pri')) {
        throw 'The self-contained unpackaged WinUI x64 publish is incomplete.'
    }
    $start = [Diagnostics.ProcessStartInfo]::new($exe)
    $start.UseShellExecute = $false
    $start.Environment['XAML_MCP_DIR'] = $discovery
    $process = [Diagnostics.Process]::Start($start)
    if ($null -eq $process) { throw 'Failed to launch the WinUI package consumer.' }
    Register-ReleaseOwnership -RunDirectory $consumerRoot -Kind Process -Identity @{
        processId = $process.Id
        startTimeUtcTicks = $process.StartTime.ToUniversalTime().Ticks
    }

    $prior = @{}
    foreach ($variable in @(
        'XAMLMCP_WINUI_CONSUMER_EXE', 'XAMLMCP_PACKAGE_CONSUMER_PID',
        'XAMLMCP_PACKAGE_DISCOVERY_DIR', 'XAMLMCP_PACKAGE_FEED',
        'XAMLMCP_PACKAGE_VERSION', 'XAMLMCP_PACKAGE_NUGET_CONFIG')) {
        $prior[$variable] = [Environment]::GetEnvironmentVariable($variable)
    }
    try {
        $env:XAMLMCP_WINUI_CONSUMER_EXE = $exe
        $env:XAMLMCP_PACKAGE_CONSUMER_PID = [string]$process.Id
        $env:XAMLMCP_PACKAGE_DISCOVERY_DIR = $discovery
        $env:XAMLMCP_PACKAGE_FEED = $feed
        $env:XAMLMCP_PACKAGE_VERSION = $PackageVersion
        $env:XAMLMCP_PACKAGE_NUGET_CONFIG = $config
        $trx = "$name.trx"
        Invoke-DotNet test $tests -c Release -r win-x64 --no-restore `
            "-p:RestorePackagesPath=$packages" `
            --filter 'FullyQualifiedName~WinUiPackageConsumerLiveTests' `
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
    Assert-ReleaseDiscoveryCleared -DiscoveryDirectory $discovery -Framework 'WinUI'
}

Write-Host 'WinUI 19041 self-contained unpackaged x64 package consumer proof passed.'
