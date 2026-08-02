[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param(
    [Parameter(Mandatory)][string] $ProofDirectory,
    [string] $Source = 'https://api.nuget.org/v3/index.json'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath
$proofRoot = (Resolve-Path -LiteralPath $ProofDirectory -ErrorAction Stop).ProviderPath
$inventory = Get-Content -LiteralPath (Join-Path $repoRoot 'eng\release-packages.json') -Raw |
    ConvertFrom-Json -ErrorAction Stop
$version = [string] $inventory.candidateVersion
$tag = "v$version"

$status = @(& git -C $repoRoot status --porcelain=v1 --untracked-files=all)
if ($LASTEXITCODE -ne 0 -or $status.Count -ne 0) {
    throw 'Local publishing requires a clean worktree.'
}
$commit = (& git -C $repoRoot rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $commit -cnotmatch '^[0-9a-f]{40}$') {
    throw 'Could not resolve the release commit.'
}
$tagCommit = (& git -C $repoRoot rev-list -n 1 $tag 2>$null).Trim()
if ($LASTEXITCODE -ne 0 -or $tagCommit -cne $commit) {
    throw "Tag '$tag' must point at the current release commit."
}

& (Join-Path $PSScriptRoot 'Assert-PublishProof.ps1') `
    -ProofDirectory $proofRoot -ExpectedTag $tag -ExpectedCommit $commit | Out-Host
if ($LASTEXITCODE -ne 0) {
    throw 'The local release proof was rejected.'
}

$apiKey = [Environment]::GetEnvironmentVariable('NUGET_API_KEY')
if (-not $WhatIfPreference -and [string]::IsNullOrWhiteSpace($apiKey)) {
    throw 'Set NUGET_API_KEY before publishing.'
}

foreach ($package in @($inventory.packages)) {
    $name = "$($package.id).$version.nupkg"
    $path = Join-Path (Join-Path $proofRoot 'packages') $name
    if ($PSCmdlet.ShouldProcess($name, "Publish to $Source")) {
        & dotnet nuget push $path --source $Source --api-key $apiKey
        if ($LASTEXITCODE -ne 0) {
            throw "Publishing stopped after '$name' failed."
        }
    }
}
