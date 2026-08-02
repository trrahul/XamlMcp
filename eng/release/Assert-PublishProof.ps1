[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $ProofDirectory,
    [Parameter(Mandatory)][ValidatePattern('^v\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')][string] $ExpectedTag,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{40}$')][string] $ExpectedCommit
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath
$proofRoot = (Resolve-Path -LiteralPath $ProofDirectory -ErrorAction Stop).ProviderPath
$inventory = Get-Content (Join-Path $repoRoot 'eng\release-packages.json') -Raw |
    ConvertFrom-Json -ErrorAction Stop
$version = [string] $inventory.candidateVersion
if ($ExpectedTag -cne "v$version") {
    throw "Tag '$ExpectedTag' does not match release inventory version '$version'."
}

$resultPath = Join-Path $proofRoot 'result.json'
$checksumsPath = Join-Path $proofRoot 'checksums.sha256'
$packagesRoot = Join-Path $proofRoot 'packages'
foreach ($path in $resultPath, $checksumsPath, $packagesRoot) {
    if (-not (Test-Path -LiteralPath $path)) {
        throw "Release proof is missing '$([IO.Path]::GetFileName($path))'."
    }
}

$result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json -ErrorAction Stop
if (
    [string] $result.status -cne 'accepted' -or
    [string] $result.version -cne $version -or
    [string] $result.gitCommit -cne $ExpectedCommit.ToLowerInvariant()
) {
    throw 'Release proof status, version, or commit does not match the selected tag.'
}
if (@($result.packages).Count -ne 8 -or @($result.consumers).Count -lt 7) {
    throw 'Release proof must contain eight validated packages and the full consumer matrix.'
}

$expectedNames = @(
    $inventory.packages | ForEach-Object { "$($_.id).$version.nupkg" }
)
$lines = @(Get-Content -LiteralPath $checksumsPath)
if ($lines.Count -ne 8) {
    throw 'Release proof checksum file must contain exactly eight entries.'
}
$actualNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($line in $lines) {
    $match = [regex]::Match($line, '^(?<hash>[0-9a-f]{64})  (?<name>[^\\/]+\.nupkg)$')
    if (-not $match.Success -or -not $actualNames.Add($match.Groups['name'].Value)) {
        throw 'Release proof contains an invalid or duplicate checksum entry.'
    }
    $packagePath = Join-Path $packagesRoot $match.Groups['name'].Value
    if (-not (Test-Path -LiteralPath $packagePath -PathType Leaf)) {
        throw "Release proof package '$($match.Groups['name'].Value)' is missing."
    }
    $actualHash = (Get-FileHash -LiteralPath $packagePath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -cne $match.Groups['hash'].Value) {
        throw "Release proof package '$($match.Groups['name'].Value)' failed SHA-256 validation."
    }
}
if ((@($actualNames | Sort-Object) -join "`0") -cne (($expectedNames | Sort-Object) -join "`0")) {
    throw 'Release proof package filenames do not match the release inventory.'
}

[pscustomobject][ordered]@{
    status = 'accepted'
    version = $version
    gitCommit = $ExpectedCommit.ToLowerInvariant()
    packageCount = 8
} | ConvertTo-Json -Compress
