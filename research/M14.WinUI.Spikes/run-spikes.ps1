param(
    [Parameter(Mandatory = $true)]
    [string[]] $Cases,

    [ValidateSet('unpackaged')]
    [string] $Deployment = 'unpackaged',

    [Parameter(Mandatory = $true)]
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'M14.WinUI.Spikes.csproj'
$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$artifactsRoot = [System.IO.Path]::GetFullPath((Join-Path $repoRoot 'artifacts\m14'))
$allCaseIds = @(
    'harness-smoke',
    'lifecycle-windows',
    'tree-popup',
    'dispatcher',
    'dependency-properties',
    'styles-resources-states',
    'rendering',
    'input',
    'automation-commands',
    'assets',
    'observation',
    'hosting-boundary'
)
$caseIds = $Cases |
    ForEach-Object { $_ -split ',' } |
    ForEach-Object { $_.Trim() } |
    Where-Object { $_ }

if ($caseIds -contains 'all') {
    $caseIds = @(
        $allCaseIds
        $caseIds | Where-Object { $_ -ne 'all' }
    ) | Select-Object -Unique
}

function Assert-ArtifactPath([string] $Path) {
    $resolved = [System.IO.Path]::GetFullPath($Path)
    $prefix = $artifactsRoot.TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
    if (!$resolved.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing generated-file operation outside $artifactsRoot`: $resolved"
    }
    return $resolved
}

if ($caseIds.Count -eq 0) {
    throw 'At least one spike case is required.'
}

$unknownCaseIds = @($caseIds | Where-Object { $_ -notin $allCaseIds })
if ($unknownCaseIds.Count -gt 0) {
    throw "Unknown spike case(s): $($unknownCaseIds -join ', ')"
}

$resolvedOutput = Assert-ArtifactPath ([System.IO.Path]::GetFullPath((Join-Path $repoRoot $OutputDirectory)))
$publishDirectory = Assert-ArtifactPath (Join-Path $artifactsRoot (Join-Path 'publish-unpackaged' ([Guid]::NewGuid().ToString('N'))))
if (Test-Path -LiteralPath $publishDirectory) {
    throw "Fresh publish directory already exists: $publishDirectory"
}

dotnet publish $project `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:Platform=x64 `
    -p:WindowsPackageType=None `
    -p:WindowsAppSDKSelfContained=true `
    -o $publishDirectory
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

foreach ($caseId in $caseIds) {
    $output = Assert-ArtifactPath (Join-Path $resolvedOutput "$caseId.jsonl")
    New-Item -ItemType Directory -Force -Path (Split-Path $output) | Out-Null
    $process = Start-Process `
        -FilePath (Join-Path $publishDirectory 'M14.WinUI.Spikes.exe') `
        -ArgumentList @($caseId, $output, 'unpackaged') `
        -WindowStyle Hidden `
        -PassThru

    if (!$process.WaitForExit(20000)) {
        try {
            $process.Kill($true)
            $process.WaitForExit()
        }
        finally {
            $process.Dispose()
        }
        throw "Spike case '$caseId' exceeded the 20-second process watchdog and was terminated."
    }

    try {
        if ($process.ExitCode -ne 0) {
            throw "Spike case '$caseId' failed with exit code $($process.ExitCode)."
        }
    }
    finally {
        $process.Dispose()
    }
}

# A failed publish or case exits before this point and deliberately keeps its payload for diagnosis.
Remove-Item -LiteralPath $publishDirectory -Recurse -Force
