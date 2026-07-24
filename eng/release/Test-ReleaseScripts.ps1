$ErrorActionPreference = 'Stop'
$module = Join-Path $PSScriptRoot 'Release.Common.psm1'
Import-Module $module -Force

$scratch = Join-Path ([IO.Path]::GetTempPath()) ("xamlmcp-release-test-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
try {
    $inventory = Read-ReleaseInventory (Join-Path $PSScriptRoot '..\release-packages.json')
    if ($inventory.packages.Count -ne 8) { throw 'Expected eight packages.' }
    if (Test-Path (Join-Path (Split-Path $PSScriptRoot -Parent) '..\global.json')) {
        throw 'A tracked global.json is forbidden.'
    }
    $context = New-ReleaseRunContext -RepoRoot $scratch -Version '1.0.0-preview.1'
    if (-not $context.RunRoot.StartsWith($scratch, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Run root escaped the supplied root.'
    }
    $log = Protect-ReleaseText "token=secret serial=emulator-5554 port=43123 C:\private\dir"
    foreach ($secret in 'secret','emulator-5554','43123','C:\private\dir') {
        if ($log.Contains($secret, [StringComparison]::Ordinal)) { throw "Redaction leaked $secret" }
    }
    Assert-ReleasePathBelow -Path (Join-Path $context.RunRoot 'logs') -Root $context.RunRoot
    try { Assert-ReleasePathBelow -Path $scratch -Root $context.RunRoot; throw 'Escape accepted.' }
    catch [System.ArgumentException] {}

    $sdkPin = New-ReleaseSdkPin -Context $context -Inventory $inventory
    $pinnedSdk = Get-Content -LiteralPath $sdkPin -Raw | ConvertFrom-Json
    if ($pinnedSdk.sdk.version -ne $inventory.sdk.version) { throw 'SDK version did not round-trip.' }
    if ($pinnedSdk.sdk.rollForward -ne $inventory.sdk.rollForward) { throw 'SDK roll-forward did not round-trip.' }
    if ([bool] $pinnedSdk.sdk.allowPrerelease -ne [bool] $inventory.sdk.allowPrerelease) {
        throw 'SDK prerelease setting did not round-trip.'
    }

    $processResult = Invoke-ReleaseProcess -Context $context -Name 'argument capture' -FilePath 'pwsh' `
        -ArgumentList @('-NoProfile', '-Command', '[Console]::Write("token=secret arg with spaces")')
    if ($processResult.status -ne 'passed' -or $processResult.exitCode -ne 0) {
        throw 'Successful process result was not recorded.'
    }
    $processLog = Get-Content -LiteralPath (Join-Path $context.RunRoot $processResult.logPath) -Raw
    if ($processLog.Contains('secret', [StringComparison]::Ordinal)) {
        throw 'Captured process log leaked a token.'
    }

    try {
        Invoke-ReleaseProcess -Context $context -Name 'failure capture' -FilePath 'pwsh' `
            -ArgumentList @('-NoProfile', '-Command', 'exit 7')
        throw 'A nonzero process exit was accepted.'
    }
    catch [System.InvalidOperationException] {}
    if ($context.Results[-1].status -ne 'failed' -or $context.Results[-1].exitCode -ne 7) {
        throw 'Nonzero process exit was not recorded before throwing.'
    }

    $cleanupOrder = [Collections.Generic.List[string]]::new()
    Register-ReleaseCleanup -Context $context -Name 'first' -Action {
        [void] $cleanupOrder.Add('first')
        Write-Output 'cleanup action output must not escape'
    }
    Register-ReleaseCleanup -Context $context -Name 'second' -Action {
        [void] $cleanupOrder.Add('second')
    }
    $cleanupResults = @(Invoke-ReleaseCleanup -Context $context)
    if (($cleanupOrder -join ',') -ne 'second,first') { throw 'Cleanup was not LIFO.' }
    if ($cleanupResults.Count -ne 2) { throw 'Cleanup results did not match registrations.' }
    if (@(Invoke-ReleaseCleanup -Context $context).Count -ne 0) { throw 'Cleanup was not idempotent.' }

    $ownedStartInfo = [Diagnostics.ProcessStartInfo]::new()
    $ownedStartInfo.FileName = 'pwsh'
    $ownedStartInfo.UseShellExecute = $false
    foreach ($argument in @('-NoProfile', '-Command', '[Threading.Thread]::Sleep(30000)')) {
        [void] $ownedStartInfo.ArgumentList.Add($argument)
    }
    $ownedProcess = [Diagnostics.Process]::new()
    $ownedProcess.StartInfo = $ownedStartInfo
    try {
        if (-not $ownedProcess.Start()) { throw 'Owned test process did not start.' }
        Register-ReleaseOwnership -RunDirectory $context.RunRoot -Kind Process -Identity $ownedProcess.Id
        $ownershipCleanup = @(Invoke-ReleaseCleanup -Context $context)
        if ($ownershipCleanup.Count -ne 1 -or $ownershipCleanup[0].status -ne 'passed') {
            throw "Owned process cleanup was not recorded: $($ownershipCleanup | ConvertTo-Json -Compress)"
        }
        if (-not $ownedProcess.WaitForExit(5000)) { throw 'Recorded owned process was not stopped.' }
        if (Test-Path -LiteralPath (Join-Path $context.RunRoot 'ownership.jsonl')) {
            throw 'Completed ownership records were retained.'
        }
    }
    finally {
        if (-not $ownedProcess.HasExited) { $ownedProcess.Kill($true) }
        $ownedProcess.Dispose()
    }

    Add-ReleaseFailure -Context $context -Exception ([InvalidOperationException]::new(
        'token=evidence-secret C:\private\evidence'
    ))
    $evidence = Write-ReleaseEvidence -Context $context -Status failed
    if (-not (Test-Path -LiteralPath $evidence.ResultPath)) { throw 'Result evidence was not written.' }
    if (-not (Test-Path -LiteralPath $evidence.SummaryPath)) { throw 'Summary evidence was not written.' }
    $resultEvidence = Get-Content -LiteralPath $evidence.ResultPath -Raw
    if ($resultEvidence.Contains('evidence-secret', [StringComparison]::Ordinal)) {
        throw 'Result evidence leaked a token.'
    }
    if ($resultEvidence.Contains('C:\\private\\evidence', [StringComparison]::Ordinal)) {
        throw 'Result evidence leaked a private path.'
    }
    $null = $resultEvidence | ConvertFrom-Json

    $packagePaths = @(
        1..8 | ForEach-Object {
            $packagePath = Join-Path $context.Packages ('package-{0}.nupkg' -f (9 - $_))
            Set-Content -LiteralPath $packagePath -Value $_
            $packagePath
        }
    )
    $checksumPath = Write-ReleaseChecksums -Context $context -PackagePaths $packagePaths
    $checksumNames = @(
        Get-Content -LiteralPath $checksumPath |
            ForEach-Object { ($_ -split '  ', 2)[1] }
    )
    if (($checksumNames -join ',') -ne (($checksumNames | Sort-Object) -join ',')) {
        throw 'Checksums were not sorted by package filename.'
    }
    try {
        Write-ReleaseChecksums -Context $context -PackagePaths $packagePaths[0..6]
        throw 'A checksum set with seven packages was accepted.'
    }
    catch [System.ArgumentException] {}
    $outsidePackage = Join-Path $scratch 'outside.nupkg'
    Set-Content -LiteralPath $outsidePackage -Value 'outside'
    try {
        Write-ReleaseChecksums -Context $context -PackagePaths @($packagePaths[0..6] + $outsidePackage)
        throw 'A package outside the run package directory was accepted.'
    }
    catch [System.ArgumentException] {}
}
finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force
}

Write-Host 'Release script tests passed.'
