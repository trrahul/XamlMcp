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
$resolvedOutput = [System.IO.Path]::GetFullPath((Join-Path $repoRoot $OutputDirectory))
$caseIds = $Cases |
    ForEach-Object { $_ -split ',' } |
    ForEach-Object { $_.Trim() } |
    Where-Object { $_ }

if ($caseIds -contains 'all') {
    $caseIds = @(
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
}

function Assert-ArtifactPath([string] $Path) {
    $resolved = [System.IO.Path]::GetFullPath($Path)
    $prefix = $artifactsRoot.TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
    if (!$resolved.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing generated-file operation outside $artifactsRoot`: $resolved"
    }
    return $resolved
}

if ($caseIds -contains 'assets') {
    $publishDirectory = Assert-ArtifactPath (Join-Path $artifactsRoot 'publish-unpackaged')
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
        $output = Join-Path $resolvedOutput "$caseId.jsonl"
        New-Item -ItemType Directory -Force -Path (Split-Path $output) | Out-Null
        $process = Start-Process `
            -FilePath (Join-Path $publishDirectory 'M14.WinUI.Spikes.exe') `
            -ArgumentList @($caseId, $output, 'unpackaged') `
            -WindowStyle Hidden `
            -Wait `
            -PassThru
        if ($process.ExitCode -ne 0) {
            throw "Spike case '$caseId' failed with exit code $($process.ExitCode)."
        }
    }
    exit 0
}

dotnet build $project -p:Platform=x64
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
foreach ($caseId in $caseIds) {
    $output = Join-Path $resolvedOutput "$caseId.jsonl"
    dotnet run --no-build --project $project -p:Platform=x64 -- $caseId $output unpackaged
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
