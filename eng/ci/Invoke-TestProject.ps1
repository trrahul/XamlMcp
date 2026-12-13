<#
.SYNOPSIS
Runs a full test project, validates its TRX results, and reports skipped tests.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string] $Project,
    [ValidateNotNullOrEmpty()][string] $Configuration = 'Release',
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string] $ResultsDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._-]*$')][string] $ResultName,
    [string] $Framework,
    [string[]] $Properties = @(),
    [string[]] $RequiredTestClasses = @()
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Inspect the native exit ourselves after reading any available test evidence.
$PSNativeCommandUseErrorActionPreference = $false

$projectPath = (Resolve-Path -LiteralPath $Project).ProviderPath
$resultsRoot = [IO.Path]::GetFullPath($ResultsDirectory, (Get-Location).ProviderPath)
[IO.Directory]::CreateDirectory($resultsRoot) | Out-Null
$trxName = if ($ResultName.EndsWith('.trx', [StringComparison]::OrdinalIgnoreCase)) {
    $ResultName
} else {
    "$ResultName.trx"
}
$trxPath = Join-Path $resultsRoot $trxName
if (Test-Path -LiteralPath $trxPath) {
    throw "Test output already contains $trxName; use a fresh result name or directory."
}

$arguments = @(
    'test', $projectPath, '-c', $Configuration,
    '--logger', "trx;LogFileName=$trxName", '--results-directory', $resultsRoot
)
if (-not [string]::IsNullOrWhiteSpace($Framework)) {
    $arguments += @('--framework', $Framework)
}
foreach ($property in $Properties) {
    if ($property -notmatch '^[A-Za-z_][A-Za-z0-9_.-]*=') {
        throw "Test properties must use Name=Value syntax: $property"
    }
    $arguments += "-p:$property"
}

& dotnet @arguments
$testExitCode = $LASTEXITCODE
$validationError = $null
try {
    if (-not (Test-Path -LiteralPath $trxPath -PathType Leaf)) {
        throw "The test command did not produce its TRX report: $trxPath"
    }
    [xml] $report = Get-Content -LiteralPath $trxPath -Raw
    $namespaces = [Xml.XmlNamespaceManager]::new($report.NameTable)
    $namespaces.AddNamespace('trx', 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010')
    $summaries = @($report.SelectNodes('/trx:TestRun/trx:ResultSummary', $namespaces))
    $counterNodes = @($report.SelectNodes('/trx:TestRun/trx:ResultSummary/trx:Counters', $namespaces))
    if ($summaries.Count -ne 1 -or $counterNodes.Count -ne 1) {
        throw 'The TRX report must contain one result summary and one set of counters.'
    }

    $counters = @{}
    foreach ($name in 'total', 'executed', 'passed', 'failed', 'error', 'aborted', 'timeout') {
        $number = 0
        if (-not [int]::TryParse(
            $counterNodes[0].GetAttribute($name),
            [Globalization.NumberStyles]::None,
            [Globalization.CultureInfo]::InvariantCulture,
            [ref] $number)) {
            throw "The TRX counter '$name' must be a non-negative integer."
        }
        $counters[$name] = $number
    }

    $results = @($report.SelectNodes('/trx:TestRun/trx:Results//trx:UnitTestResult', $namespaces))
    $skipped = @($results | Where-Object { $_.GetAttribute('outcome') -eq 'NotExecuted' })
    foreach ($test in $skipped) {
        Write-Host "Skipped: $($test.GetAttribute('testName'))"
    }
    Write-Host "${Project}: $($counters.passed) passed, $($skipped.Count) skipped, $($counters.total) total."

    if ($summaries[0].GetAttribute('outcome') -notin @('Completed', 'Passed')) {
        throw "The test run did not complete successfully: $($summaries[0].GetAttribute('outcome'))"
    }
    foreach ($name in 'failed', 'error', 'aborted', 'timeout') {
        if ($counters[$name] -ne 0) {
            throw "The TRX report contains $($counters[$name]) '$name' results."
        }
    }
    $passed = @($results | Where-Object { $_.GetAttribute('outcome') -eq 'Passed' })
    if ($counters.total -le 0 -or $counters.passed -le 0 -or
        $counters.executed -ne $counters.passed -or
        $results.Count -ne $counters.total -or $passed.Count -ne $counters.passed -or
        $passed.Count + $skipped.Count -ne $results.Count) {
        throw 'The TRX report must contain passing executed tests and identify every skipped test.'
    }

    foreach ($class in $RequiredTestClasses) {
        $classResults = @($results | Where-Object {
            $_.GetAttribute('testName').StartsWith("$class.", [StringComparison]::Ordinal)
        })
        if ($classResults.Count -eq 0 -or @($classResults | Where-Object outcome -ne 'Passed').Count -ne 0) {
            throw "Tests in $class must be discovered, executed and passed."
        }
    }
}
catch {
    $validationError = $_
}

if ($testExitCode -ne 0) {
    if ($null -ne $validationError) {
        Write-Host "TRX validation: $($validationError.Exception.Message)"
    }
    throw "dotnet test failed with exit code $testExitCode."
}
if ($null -ne $validationError) {
    throw $validationError
}
