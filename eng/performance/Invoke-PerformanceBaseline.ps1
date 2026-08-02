[CmdletBinding()]
param(
    [ValidateRange(5, 20)][int] $Runs = 5,
    [ValidateRange(0.1, 100.0)][double] $MaximumCvPercent = 10.0,
    [Parameter(Mandatory)][string] $OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath
$project = Join-Path $repoRoot 'tests\XamlMcp.Benchmarks\XamlMcp.Benchmarks.csproj'
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory)
[IO.Directory]::CreateDirectory($outputRoot) | Out-Null
$resultPath = Join-Path $outputRoot 'result.json'
if (Test-Path -LiteralPath $resultPath) {
    throw "Performance output already contains result.json: $outputRoot"
}

& dotnet build $project -c Release
if ($LASTEXITCODE -ne 0) { throw 'The benchmark project did not build.' }

$samples = [ordered]@{}
foreach ($run in 1..$Runs) {
    $runRoot = Join-Path $outputRoot ("run-{0:D2}" -f $run)
    [IO.Directory]::CreateDirectory($runRoot) | Out-Null
    & dotnet run --project $project -c Release --no-build -- `
        --filter '*TreeFingerprintBenchmarks.SharedBoundedCapture*' `
        --job short `
        --exporters json `
        --artifacts $runRoot
    if ($LASTEXITCODE -ne 0) { throw "Benchmark run $run failed." }

    $reports = @(Get-ChildItem -LiteralPath $runRoot -Recurse -File `
        -Filter '*-report-full*.json')
    if ($reports.Count -ne 1) {
        throw "Benchmark run $run produced $($reports.Count) full JSON reports."
    }
    $reportPath = $reports[0].FullName
    $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json -Depth 100
    foreach ($benchmark in @($report.Benchmarks)) {
        $key = [string] $benchmark.DisplayInfo
        if (-not $samples.Contains($key)) {
            $samples[$key] = [Collections.Generic.List[double]]::new()
        }
        $samples[$key].Add([double] $benchmark.Statistics.Mean)
    }
}

$measurements = @(
    foreach ($key in $samples.Keys) {
        $values = @($samples[$key])
        if ($values.Count -ne $Runs) {
            throw "Benchmark '$key' did not produce exactly $Runs samples."
        }
        $mean = ($values | Measure-Object -Average).Average
        $sumSquares = 0.0
        foreach ($value in $values) { $sumSquares += [Math]::Pow($value - $mean, 2) }
        $standardDeviation = [Math]::Sqrt($sumSquares / ($values.Count - 1))
        $cv = if ($mean -eq 0) { 0.0 } else { 100.0 * $standardDeviation / $mean }
        [pscustomobject][ordered]@{
            benchmark = $key
            samplesNanoseconds = $values
            meanNanoseconds = [Math]::Round($mean, 3)
            coefficientOfVariationPercent = [Math]::Round($cv, 3)
            stable = $cv -le $MaximumCvPercent
        }
    }
)

$result = [pscustomobject][ordered]@{
    schemaVersion = 1
    generatedUtc = [DateTime]::UtcNow
    gitCommit = (& git -C $repoRoot rev-parse HEAD).Trim()
    dotnetSdk = (& dotnet --version).Trim()
    runs = $Runs
    maximumCvPercent = $MaximumCvPercent
    measurements = $measurements
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $resultPath -Encoding utf8NoBOM

if (@($measurements | Where-Object { -not $_.stable }).Count -ne 0) {
    throw "Performance baseline was not stable at CV <= $MaximumCvPercent%. Evidence: $resultPath"
}

Write-Host "Stable performance baseline: $resultPath"
