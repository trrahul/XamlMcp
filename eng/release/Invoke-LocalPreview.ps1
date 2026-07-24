[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('1.0.0-preview.1')]
    [string] $Version,

    [Parameter(Mandatory)]
    [string] $MinimumAndroidDevice,

    [Parameter(Mandatory)]
    [string] $FullAndroidDevice
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath
Import-Module (Join-Path $PSScriptRoot 'Release.Common.psm1') -Force
. (Join-Path $PSScriptRoot 'Test-ReleasePreflight.ps1')
. (Join-Path $PSScriptRoot 'Invoke-ReleaseTests.ps1')
. (Join-Path $PSScriptRoot 'Invoke-ReleasePack.ps1')
. (Join-Path $PSScriptRoot 'Test-ReleasePackages.ps1')
. (Join-Path $PSScriptRoot 'Invoke-ReleaseConsumers.ps1')

$context = New-ReleaseRunContext -RepoRoot $repoRoot -Version $Version
$inventory = $null
$packages = @()
$status = 'failed'
$failure = $null

try {
    $inventory = Read-ReleaseInventory -Path (
        Join-Path $repoRoot 'eng\release-packages.json')
    $context.Preflight = Test-ReleasePreflight -Context $context -Inventory $inventory `
        -MinimumAndroidDevice $MinimumAndroidDevice -FullAndroidDevice $FullAndroidDevice
    $null = Invoke-ReleaseTestMatrix -Context $context `
        -MinimumAndroidDevice $MinimumAndroidDevice -FullAndroidDevice $FullAndroidDevice
    $packages = @(Invoke-ReleasePack -Context $context -Inventory $inventory)
    $context.PackageValidation = @(
        Test-ReleasePackages -Context $context -Inventory $inventory -PackagePaths $packages)
    $context.Consumers = @(
        Invoke-ReleaseConsumers -Context $context `
            -MinimumAndroidDevice $MinimumAndroidDevice -FullAndroidDevice $FullAndroidDevice)
    $status = 'accepted'
}
catch {
    $failure = $_.Exception
    Add-ReleaseFailure -Context $context -Exception $failure
}
finally {
    $null = @(Invoke-ReleaseCleanup -Context $context)
    if ($context.CleanupFailed -eq $true) {
        $status = 'failed'
        if ($null -eq $failure) {
            $failure = [InvalidOperationException]::new(
                'Local preview cleanup failed. See result.json for details.')
            Add-ReleaseFailure -Context $context -Exception $failure
        }
    }

    if ($status -eq 'accepted') {
        try {
            $context.ChecksumPath = Write-ReleaseChecksums `
                -Context $context -PackagePaths $packages
        }
        catch {
            $status = 'failed'
            $failure = $_.Exception
            Add-ReleaseFailure -Context $context -Exception $failure
        }
    }

    $evidence = Write-ReleaseEvidence -Context $context -Status $status
    Write-Host "Local preview: $status"
    Write-Host "Evidence: $($evidence.ResultPath)"
}

if ($null -ne $failure) {
    throw $failure
}
