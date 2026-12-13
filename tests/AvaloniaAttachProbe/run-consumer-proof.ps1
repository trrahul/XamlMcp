[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PackageFeed,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')][string]$PackageVersion,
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
$evidence = Join-Path $consumerRoot 'evidence'
$config = Join-Path $consumerRoot 'NuGet.Config'
$module = Join-Path $repoRoot 'eng\release\Release.Common.psm1'
Import-Module $module -Force

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

function Invoke-PackagedServerCommand {
    param(
        [Parameter(Mandatory)][string[]]$CommandArguments,
        [Parameter(Mandatory)][string]$OutputPath
    )

    $start = [Diagnostics.ProcessStartInfo]::new('dotnet')
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.Environment['XAML_MCP_DIR'] = $discovery
    [void]$start.ArgumentList.Add('dnx')
    [void]$start.ArgumentList.Add("XamlMcp.Server@$PackageVersion")
    [void]$start.ArgumentList.Add('--configfile')
    [void]$start.ArgumentList.Add($config)
    foreach ($argument in $CommandArguments) {
        [void]$start.ArgumentList.Add($argument)
    }

    $command = [Diagnostics.Process]::Start($start)
    if ($null -eq $command) { throw 'Failed to launch the packaged XamlMcp.Server command.' }
    $stdoutTask = $command.StandardOutput.ReadToEndAsync()
    $stderrTask = $command.StandardError.ReadToEndAsync()
    if (-not $command.WaitForExit(60000)) {
        $command.Kill($true)
        throw "Packaged XamlMcp.Server command timed out: $($CommandArguments[0])"
    }
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    if ($command.ExitCode -ne 0) {
        throw "Packaged XamlMcp.Server command failed ($($CommandArguments[0])): $stdout$stderr"
    }
    [IO.File]::WriteAllText($OutputPath, $stdout, [Text.UTF8Encoding]::new($false))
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
        if ([IO.Path]::GetFullPath($source).TrimEnd('\', '/') -cne
            $feed.TrimEnd('\', '/')) {
            throw "Package metadata source is not the current local feed: $($metadataFile.FullName)"
        }
    }
}

New-Item -ItemType Directory -Path `
    $consumerRoot, $packages, $output, $discovery, $results, $evidence -Force | Out-Null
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

    $discoveryDeadline = [DateTime]::UtcNow.AddSeconds(15)
    $instanceReady = $false
    while ([DateTime]::UtcNow -lt $discoveryDeadline) {
        if ($process.HasExited) {
            throw "The Avalonia package consumer exited before publishing discovery (exit code $($process.ExitCode))."
        }
        foreach ($instanceFile in @(Get-ChildItem -LiteralPath $discovery -Filter '*.json' -File)) {
            try {
                $instance = Get-Content -Raw -LiteralPath $instanceFile.FullName | ConvertFrom-Json
                if ($instance.pid -eq $process.Id) {
                    $instanceReady = $true
                    break
                }
            }
            catch { }
        }
        if ($instanceReady) { break }
        Start-Sleep -Milliseconds 100
    }
    if (-not $instanceReady) {
        throw 'The Avalonia package consumer did not publish discovery within 15 seconds.'
    }

    $checkPath = Join-Path $evidence 'check.json'
    Invoke-PackagedServerCommand -CommandArguments @(
        'check', '--pid', [string]$process.Id, '--source-name', 'runButton', '--json'
    ) -OutputPath $checkPath
    $check = Get-Content -Raw -LiteralPath $checkPath | ConvertFrom-Json
    if ($check.schemaVersion -ne 1 -or
        @($check.checks | Where-Object { $_.state -eq 'fail' }).Count -ne 0 -or
        @($check.checks | Where-Object {
            $_.id -eq 'source-location' -and $_.state -eq 'pass'
        }).Count -ne 1) {
        throw 'Packaged check evidence did not prove a healthy source-enabled attachment.'
    }

    $scenarioPath = Join-Path $repoRoot 'scenarios\avalonia-package-release.json'
    $scenarioReport = Join-Path $evidence 'scenario.json'
    $scenarioArtifacts = Join-Path $evidence 'scenario-artifacts'
    Invoke-PackagedServerCommand -CommandArguments @(
        'run', $scenarioPath, '--pid', [string]$process.Id,
        '--output', $scenarioReport, '--artifacts', $scenarioArtifacts
    ) -OutputPath (Join-Path $evidence 'scenario-command.txt')
    $scenario = Get-Content -Raw -LiteralPath $scenarioReport | ConvertFrom-Json
    if ($scenario.schemaVersion -ne 1 -or $scenario.succeeded -ne $true -or
        @($scenario.steps).Count -ne 6) {
        throw 'Packaged scenario evidence did not complete all six release steps.'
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

        # The launcher owns the consumer, so it can also check its exit code on Unix.
        # Check before cleanup, which could otherwise hide a failed shutdown.
        if (-not $process.HasExited) {
            throw 'The Avalonia package consumer remained running after the shutdown proof.'
        }
        if ($process.ExitCode -ne 0) {
            throw "The Avalonia package consumer exited with code $($process.ExitCode) after the shutdown proof."
        }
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
    Assert-ReleaseDiscoveryCleared -DiscoveryDirectory $discovery -Framework 'Avalonia'
}

Write-Host "Avalonia $AvaloniaVersion package consumer proof passed."
