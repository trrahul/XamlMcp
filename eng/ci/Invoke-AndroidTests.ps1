<#
.SYNOPSIS
Runs MAUI tests and package consumer checks against a prepared Android emulator.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet(24, 35)][int]$ApiLevel,
    [Parameter(Mandatory)][string]$PackageVersion
)

$ErrorActionPreference = 'Stop'
$failures = [Collections.Generic.List[string]]::new()
$results = '../artifacts/tests'
try {
    & "$PSScriptRoot/Invoke-TestProject.ps1" `
        -Project tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj `
        -Configuration Debug -Framework net10.0 `
        -Properties @('XamlMcpMauiTargetFrameworks=net10.0', 'XamlMcpMauiTestTargetFrameworks=net10.0') `
        -ResultsDirectory $results -ResultName android

    [xml]$report = Get-Content (Join-Path $results 'android.trx') -Raw
    $liveResults = @($report.TestRun.Results.UnitTestResult | Where-Object {
        $_.testName -match 'LiveMauiAndroid(Capability|Mcp|Transport)Tests\.'
    })
    if ($liveResults.Count -eq 0 -or @($liveResults | Where-Object outcome -ne 'Passed').Count -ne 0) {
        throw 'The Android emulator tests must execute and pass; an environment skip is not sufficient.'
    }
}
catch {
    $failures.Add("Full MAUI/Android suite: $_")
    Write-Host "::error::$($failures[-1])"
}

# Exercise the independently packaged consumer even when another test has failed.
try {
    & ./tests/MauiAndroidAttachProbe/run-consumer-proof.ps1 `
        -PackageFeed ../artifacts/packages -PackageVersion $PackageVersion `
        -RunDirectory ../artifacts/consumers -DeviceSerial $env:XAMLMCP_ANDROID_DEVICE `
        -ExpectedApiLevel $ApiLevel -ExpectScreenshot:($ApiLevel -ge 26)
}
catch {
    $failures.Add("Android package consumer: $_")
    Write-Host "::error::$($failures[-1])"
}

if ($failures.Count -ne 0) {
    throw ($failures -join [Environment]::NewLine)
}
