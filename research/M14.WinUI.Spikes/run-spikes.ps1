param(
    [Parameter(Mandatory = $true)]
    [string[]] $Cases,

    [ValidateSet('unpackaged', 'packaged')]
    [string] $Deployment = 'unpackaged',

    [Parameter(Mandatory = $true)]
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'

if ($Deployment -ne 'unpackaged') {
    throw "Packaged execution is added by M14 Task 6."
}

$project = Join-Path $PSScriptRoot 'M14.WinUI.Spikes.csproj'
dotnet build $project -p:Platform=x64
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$caseIds = $Cases |
    ForEach-Object { $_ -split ',' } |
    ForEach-Object { $_.Trim() } |
    Where-Object { $_ }

foreach ($caseId in $caseIds) {
    $output = Join-Path $OutputDirectory "$caseId.jsonl"
    dotnet run --no-build --project $project -p:Platform=x64 -- $caseId $output
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}
