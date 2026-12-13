<#
.SYNOPSIS
Packs the selected framework's agent, shared packages, and server into a local test feed.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Avalonia', 'Wpf', 'WinUI', 'MauiWindows', 'MauiAndroid')]
    [string] $Framework,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')]
    [string] $PackageVersion,
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string] $OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).ProviderPath
$feedRoot = [IO.Path]::GetFullPath($OutputDirectory, (Get-Location).ProviderPath)
[IO.Directory]::CreateDirectory($feedRoot) | Out-Null
if (@(Get-ChildItem -LiteralPath $feedRoot -Force).Count -ne 0) {
    throw "The CI package feed must be a new or empty directory: $feedRoot"
}

function Invoke-DotNet {
    param([Parameter(Mandatory)][string[]] $Arguments)

    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments[0]) failed with exit code $LASTEXITCODE."
    }
}

$packageIds = @('XamlMcp.Protocol', 'XamlMcp.Agent.Hosting')
if ($Framework -in @('WinUI', 'MauiWindows')) {
    $packageIds += 'XamlMcp.Windows.Input'
}
$agentPackage = switch ($Framework) {
    'Avalonia' { 'XamlMcp.Avalonia' }
    'Wpf' { 'XamlMcp.Wpf' }
    'WinUI' { 'XamlMcp.WinUI' }
    default { 'XamlMcp.Maui' }
}
$packageIds += @($agentPackage, 'XamlMcp.Server')

if ($IsWindows) {
    # Server builds this payload through a separate MSBuild target, outside its restore graph.
    $driverProject = Join-Path $repoRoot 'src/XamlMcp.Driver/XamlMcp.Driver.csproj'
    Invoke-DotNet -Arguments @('restore', $driverProject, "-p:Version=$PackageVersion")
}

foreach ($packageId in $packageIds) {
    $project = Join-Path $repoRoot "src/$packageId/$packageId.csproj"
    $arguments = @('pack', $project, '-c', 'Release', "-p:Version=$PackageVersion", '-o', $feedRoot)
    if ($packageId -eq 'XamlMcp.Maui') {
        $targetFramework = if ($Framework -eq 'MauiWindows') {
            'net10.0-windows10.0.19041.0'
        } else {
            'net10.0-android'
        }
        # A global TargetFrameworks override would also retarget the net8.0 project references.
        $arguments += "-p:XamlMcpMauiTargetFrameworks=$targetFramework"
    }
    Invoke-DotNet -Arguments $arguments

    $packagePath = Join-Path $feedRoot "$packageId.$PackageVersion.nupkg"
    if (-not (Test-Path -LiteralPath $packagePath -PathType Leaf)) {
        throw "The pack command did not produce its expected package: $packagePath"
    }
}

Write-Host "Created $($packageIds.Count) local CI packages for $Framework in $feedRoot."
