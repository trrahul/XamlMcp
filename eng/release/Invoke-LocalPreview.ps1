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
    $temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    $shortRootParent = Join-Path $temporaryRoot 'xamlmcp-release'
    New-Item -ItemType Directory -Path $shortRootParent -Force -ErrorAction Stop | Out-Null
    Assert-ReleasePathBelow -Path $shortRootParent -Root $temporaryRoot

    $shortRunRoot = Join-Path $shortRootParent $context.RunId
    if (Test-Path -LiteralPath $shortRunRoot) {
        throw [InvalidOperationException]::new(
            'The short release-run path already exists.'
        )
    }
    $shortRunItem = New-Item -ItemType Junction -Path $shortRunRoot `
        -Target $context.RunRoot -ErrorAction Stop
    $cleanupShortRunRoot = $shortRunRoot
    $cleanupRunRoot = $context.RunRoot
    Register-ReleaseCleanup -Context $context -Name 'short release-run junction' -Action ({
        $item = Get-Item -LiteralPath $cleanupShortRunRoot -Force -ErrorAction SilentlyContinue
        if ($null -eq $item) {
            return
        }
        if (-not ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw [InvalidOperationException]::new(
                'Refusing to remove a short release-run path that is not a junction.'
            )
        }
        $target = $item.ResolveLinkTarget($true)
        if ($null -eq $target -or
            -not $target.FullName.Equals($cleanupRunRoot, [StringComparison]::OrdinalIgnoreCase)) {
            throw [InvalidOperationException]::new(
                'Refusing to remove a short release-run junction whose target changed.'
            )
        }
        [IO.Directory]::Delete($item.FullName, $false)
    }.GetNewClosure())

    $resolvedShortTarget = $shortRunItem.ResolveLinkTarget($true)
    if ($null -eq $resolvedShortTarget -or
        -not $resolvedShortTarget.FullName.Equals(
            $context.RunRoot,
            [StringComparison]::OrdinalIgnoreCase)) {
        throw [InvalidOperationException]::new(
            'The short release-run junction does not target the current run.'
        )
    }
    $context['ShortRunRoot'] = $shortRunRoot

    $cleanupRepoRoot = $context.RepoRoot
    $cleanupRestoreAlias = $shortRunRoot
    Register-ReleaseCleanup -Context $context -Name 'short NuGet restore metadata' -Action ({
        foreach ($sourceRootName in 'src', 'tests', 'samples') {
            $sourceRoot = Join-Path $cleanupRepoRoot $sourceRootName
            if (-not (Test-Path -LiteralPath $sourceRoot -PathType Container)) {
                continue
            }
            foreach ($project in @(
                Get-ChildItem -LiteralPath $sourceRoot -Recurse -File `
                    -Filter '*.csproj' -ErrorAction Stop
            )) {
                $objDirectory = Join-Path $project.DirectoryName 'obj'
                if (-not (Test-Path -LiteralPath $objDirectory -PathType Container)) {
                    continue
                }
                foreach ($path in @(Get-ChildItem -LiteralPath $objDirectory -File)) {
                    if (
                        $path.Name -notin 'project.assets.json', 'project.nuget.cache' -and
                        $path.Name -notlike '*.nuget.g.props' -and
                        $path.Name -notlike '*.nuget.g.targets' -and
                        $path.Name -notlike '*.nuget.dgspec.json'
                    ) {
                        continue
                    }
                    if ([IO.File]::ReadAllText($path.FullName).Contains(
                        $cleanupRestoreAlias,
                        [StringComparison]::OrdinalIgnoreCase)) {
                        [IO.File]::Delete($path.FullName)
                    }
                }
                foreach ($path in @(
                    Get-ChildItem -LiteralPath $objDirectory -Recurse -File `
                        -Filter '*.AssemblyReference.cache' -ErrorAction Stop
                )) {
                    [IO.File]::Delete($path.FullName)
                }
            }
        }
    }.GetNewClosure())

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
