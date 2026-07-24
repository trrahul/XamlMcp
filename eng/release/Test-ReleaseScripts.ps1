$ErrorActionPreference = 'Stop'
$module = Join-Path $PSScriptRoot 'Release.Common.psm1'
Import-Module $module -Force
. (Join-Path $PSScriptRoot 'Test-ReleasePreflight.ps1')
$packScript = Join-Path $PSScriptRoot 'Invoke-ReleasePack.ps1'
$packageTestScript = Join-Path $PSScriptRoot 'Test-ReleasePackages.ps1'
$testMatrixScript = Join-Path $PSScriptRoot 'Invoke-ReleaseTests.ps1'
if (Test-Path -LiteralPath $packScript -PathType Leaf) {
    . $packScript
}
if (Test-Path -LiteralPath $packageTestScript -PathType Leaf) {
    . $packageTestScript
}
if (-not (Test-Path -LiteralPath $testMatrixScript -PathType Leaf)) {
    throw 'The release test-matrix script is missing.'
}

$testMatrixTokens = $null
$testMatrixParseErrors = $null
$testMatrixAst = [Management.Automation.Language.Parser]::ParseFile(
    $testMatrixScript,
    [ref] $testMatrixTokens,
    [ref] $testMatrixParseErrors
)
if (@($testMatrixParseErrors).Count -ne 0) {
    throw "The release test-matrix script has parse errors: $testMatrixParseErrors"
}
. $testMatrixScript

$testMatrixCommand = Get-Command Invoke-ReleaseTestMatrix -CommandType Function
foreach ($parameterName in 'Context', 'MinimumAndroidDevice', 'FullAndroidDevice') {
    $parameter = $testMatrixCommand.Parameters[$parameterName]
    if (
        $null -eq $parameter -or
        -not @($parameter.Attributes).Where({
            $_ -is [Management.Automation.ParameterAttribute] -and $_.Mandatory
        })
    ) {
        throw "Invoke-ReleaseTestMatrix must require $parameterName."
    }
}
$testMatrixSource = [IO.File]::ReadAllText($testMatrixScript)
foreach ($requiredToken in @(
    'FullyQualifiedName!~AvaloniaPackageConsumerTests'
    'FullyQualifiedName!~WpfPackageConsumerTests'
    'ReleaseContract=true'
    'FullyQualifiedName!~WinUiPackageConsumerLiveTests'
    'FullyQualifiedName!~.Live.'
    'FullyQualifiedName!~LiveMauiWindowsPackageConsumerTests'
    'LiveMauiAndroidTransportTests'
    'LiveMauiAndroidCapabilityTests'
    'LiveMauiAndroidMcpTests'
    'XAMLMCP_ANDROID_DEVICE'
    'XAMLMCP_ANDROID_LIVE'
    'XAMLMCP_ANDROID_EXPECT_SCREENSHOT'
    'XAMLMCP_DESKTOP_TESTS'
    'XAMLMCP_MAUI_DESKTOP_TESTS'
    'optional'
    'out-of-scope'
)) {
    if (-not $testMatrixSource.Contains($requiredToken, [StringComparison]::Ordinal)) {
        throw "The release test matrix is missing '$requiredToken'."
    }
}
$cleanupFilter = (
    'FullyQualifiedName=XamlMcp.WinUI.Tests.Attach.WinUiXamlMcpSessionTests.' +
    'DisposeAsync_Should_Remove_Discovery_Before_Dispatcher_Cleanup_Completes'
)
if (-not $testMatrixSource.Contains($cleanupFilter, [StringComparison]::Ordinal)) {
    throw 'The release test matrix is missing the exact WinUI cleanup filter.'
}
if ($testMatrixSource -notmatch '(?s)foreach\s*\(\s*\$iteration\s+in\s+1\.\.20\s*\)') {
    throw 'The release test matrix must record exactly 20 cleanup iterations.'
}
foreach ($forbiddenToken in @(
    'LiveMauiAndroidPackageConsumerTests'
    'LiveMauiAndroidPhysicalTests'
    'Start-Process'
    'emulator -avd'
    'avdmanager'
)) {
    if ($testMatrixSource.Contains($forbiddenToken, [StringComparison]::OrdinalIgnoreCase)) {
        throw "The release test matrix contains forbidden execution token '$forbiddenToken'."
    }
}

$proofScriptCases = @(
    @{
        Name = 'Avalonia'
        Path = Join-Path $PSScriptRoot '..\..\tests\AvaloniaAttachProbe\run-consumer-proof.ps1'
        Android = $false
    }
    @{
        Name = 'WPF'
        Path = Join-Path $PSScriptRoot '..\..\tests\WpfAttachProbe\run-consumer-proof.ps1'
        Android = $false
    }
    @{
        Name = 'WinUI'
        Path = Join-Path $PSScriptRoot '..\..\tests\WinUiAttachProbe\run-consumer-proof.ps1'
        Android = $false
    }
    @{
        Name = 'MAUI Windows'
        Path = Join-Path $PSScriptRoot '..\..\tests\MauiWindowsAttachProbe\run-consumer-proof.ps1'
        Android = $false
    }
    @{
        Name = 'MAUI Android'
        Path = Join-Path $PSScriptRoot '..\..\tests\MauiAndroidAttachProbe\run-consumer-proof.ps1'
        Android = $true
    }
)
foreach ($proofScriptCase in $proofScriptCases) {
    $proofTokens = $null
    $proofParseErrors = $null
    $proofAst = [Management.Automation.Language.Parser]::ParseFile(
        $proofScriptCase.Path,
        [ref] $proofTokens,
        [ref] $proofParseErrors
    )
    if (@($proofParseErrors).Count -ne 0) {
        throw "$($proofScriptCase.Name) proof script has parse errors: $proofParseErrors"
    }

    $requiredProofParameters = @('PackageFeed', 'PackageVersion', 'RunDirectory')
    if ($proofScriptCase.Android) {
        $requiredProofParameters += @(
            'DeviceSerial'
            'ExpectedApiLevel'
            'ExpectScreenshot'
        )
    }
    foreach ($parameterName in $requiredProofParameters) {
        $parameterAst = @($proofAst.ParamBlock.Parameters | Where-Object {
            $_.Name.VariablePath.UserPath -ceq $parameterName
        })
        if ($parameterAst.Count -ne 1) {
            throw "$($proofScriptCase.Name) proof script must declare $parameterName exactly once."
        }
        $mandatoryAttribute = @($parameterAst[0].Attributes | Where-Object {
            $_.TypeName.FullName -ceq 'Parameter' -and
            @($_.NamedArguments | Where-Object {
                $_.ArgumentName -ceq 'Mandatory'
            }).Count -eq 1
        })
        if ($mandatoryAttribute.Count -ne 1) {
            throw "$($proofScriptCase.Name) proof script must require $parameterName."
        }
    }

    $proofSource = [IO.File]::ReadAllText($proofScriptCase.Path)
    foreach ($forbiddenProofToken in @(
        'dotnet pack'
        '0.1.0-dev'
        'artifacts\m17'
        'artifacts\m19'
    )) {
        if ($proofSource.Contains(
                $forbiddenProofToken,
                [StringComparison]::OrdinalIgnoreCase)) {
            throw (
                "$($proofScriptCase.Name) proof script contains forbidden token " +
                "'$forbiddenProofToken'."
            )
        }
    }
}

$releaseConsumersScript = Join-Path $PSScriptRoot 'Invoke-ReleaseConsumers.ps1'
if (-not (Test-Path -LiteralPath $releaseConsumersScript -PathType Leaf)) {
    throw 'The seven-row release-consumer orchestrator is missing.'
}
$releaseConsumerTokens = $null
$releaseConsumerParseErrors = $null
$releaseConsumerAst = [Management.Automation.Language.Parser]::ParseFile(
    $releaseConsumersScript,
    [ref] $releaseConsumerTokens,
    [ref] $releaseConsumerParseErrors
)
if (@($releaseConsumerParseErrors).Count -ne 0) {
    throw "The release-consumer orchestrator has parse errors: $releaseConsumerParseErrors"
}
. $releaseConsumersScript
$releaseConsumersCommand = Get-Command Invoke-ReleaseConsumers -CommandType Function
foreach ($parameterName in 'Context', 'MinimumAndroidDevice', 'FullAndroidDevice') {
    $parameter = $releaseConsumersCommand.Parameters[$parameterName]
    if (
        $null -eq $parameter -or
        -not @($parameter.Attributes).Where({
            $_ -is [Management.Automation.ParameterAttribute] -and $_.Mandatory
        })
    ) {
        throw "Invoke-ReleaseConsumers must require $parameterName."
    }
}
$releaseConsumerSource = [IO.File]::ReadAllText($releaseConsumersScript)
foreach ($requiredConsumerToken in @(
    'avalonia-11.3.18'
    'avalonia-12.1.0'
    'wpf-debug-release-package'
    'winui-19041'
    'maui-windows'
    'maui-android-api24'
    'maui-android-api26plus'
)) {
    if (-not $releaseConsumerSource.Contains(
            $requiredConsumerToken,
            [StringComparison]::Ordinal)) {
        throw "The release-consumer orchestrator is missing '$requiredConsumerToken'."
    }
}

Assert-ReleaseSdkVersion -Version '10.0.301'
Assert-ReleaseSdkVersion -Version '10.0.399'
try { Assert-ReleaseSdkVersion -Version '10.0.400'; throw '10.0.400 accepted.' }
catch [System.InvalidOperationException] {}
try { Assert-ReleaseSdkVersion -Version '11.0.100-preview.4'; throw 'preview accepted.' }
catch [System.InvalidOperationException] {}

$dotnetEnvironment = New-ReleaseDotnetEnvironment -CliHome 'isolated-cli-home'
$expectedDotnetEnvironment = [ordered]@{
    DOTNET_CLI_HOME = 'isolated-cli-home'
    DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
    DOTNET_CLI_TELEMETRY_OPTOUT = 'true'
    DOTNET_NOLOGO = 'true'
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
}
foreach ($name in $expectedDotnetEnvironment.Keys) {
    if ($dotnetEnvironment[$name] -cne $expectedDotnetEnvironment[$name]) {
        throw "The isolated dotnet environment did not set $name."
    }
}

$minimumSerial = 'minimum-sensitive-serial'
$fullSerial = 'full-sensitive-serial'
$protectedAndroidFact = Protect-ReleaseAndroidFact `
    -Value "abi-$minimumSerial-model-$fullSerial" `
    -SensitiveSerials @($minimumSerial, $fullSerial)
foreach ($serial in $minimumSerial, $fullSerial) {
    if ($protectedAndroidFact.Contains($serial, [StringComparison]::Ordinal)) {
        throw "Returned Android facts leaked $serial."
    }
}

$api24 = @{ Serial = 'legacy'; State = 'device'; IsEmulator = $true; Api = 24 }
$api26 = @{ Serial = 'full'; State = 'device'; IsEmulator = $true; Api = 35 }
Assert-ReleaseAndroidPair -Minimum $api24 -Full $api26
try { Assert-ReleaseAndroidPair -Minimum $api26 -Full $api24; throw 'Swapped devices accepted.' }
catch [System.InvalidOperationException] {}
try {
    Assert-ReleaseAndroidPair -Minimum $api24 `
        -Full @{ Serial = 'physical'; State = 'device'; IsEmulator = $false; Api = 35 }
    throw 'Physical device accepted.'
}
catch [System.InvalidOperationException] {}
try {
    Assert-ReleaseAndroidPair -Minimum $api24 `
        -Full @{ Serial = 'legacy'; State = 'device'; IsEmulator = $true; Api = 35 }
    throw 'Identical devices accepted.'
}
catch [System.InvalidOperationException] {}
try {
    Assert-ReleaseAndroidPair `
        -Minimum @{ Serial = 'legacy'; State = 'offline'; IsEmulator = $true; Api = 24 } `
        -Full $api26
    throw 'Offline device accepted.'
}
catch [System.InvalidOperationException] {}
try {
    Assert-ReleaseAndroidPair `
        -Minimum @{ Serial = 'legacy'; State = 'device'; IsEmulator = $true; Api = 23 } `
        -Full $api26
    throw 'API-23 minimum device accepted.'
}
catch [System.InvalidOperationException] {}
try {
    Assert-ReleaseAndroidPair -Minimum $api24 `
        -Full @{ Serial = 'full'; State = 'device'; IsEmulator = $true; Api = 25 }
    throw 'API-25 full device accepted.'
}
catch [System.InvalidOperationException] {}

$scratch = Join-Path ([IO.Path]::GetTempPath()) ("xamlmcp-release-test-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
try {
    $inventory = Read-ReleaseInventory (Join-Path $PSScriptRoot '..\release-packages.json')
    if ($inventory.packages.Count -ne 8) { throw 'Expected eight packages.' }
    $assetFrameworkCases = [ordered]@{
        'net8.0' = 'net8.0'
        'net10.0' = 'net10.0'
        'net8.0-windows' = 'net8.0-windows7.0'
        'net8.0-windows10.0.19041.0' = 'net8.0-windows10.0.19041'
        'net10.0-windows10.0.19041.0' = 'net10.0-windows10.0.19041'
        'net10.0-android' = 'net10.0-android36.0'
    }
    foreach ($declaredFramework in $assetFrameworkCases.Keys) {
        $assetFramework = ConvertTo-ReleasePackageAssetFramework -Framework $declaredFramework
        if ($assetFramework -cne $assetFrameworkCases[$declaredFramework]) {
            throw "Inventory framework '$declaredFramework' mapped to '$assetFramework'."
        }
    }
    $repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).ProviderPath
    Assert-ReleaseInventoryMatchesPackableProjects `
        -Context @{ RepoRoot = $repositoryRoot } -Inventory $inventory
    if (Test-Path (Join-Path (Split-Path $PSScriptRoot -Parent) '..\global.json')) {
        throw 'A tracked global.json is forbidden.'
    }
    $missingLockRepo = Join-Path $scratch 'missing-lock-parent'
    $missingLockRun = Join-Path $missingLockRepo 'run'
    $missingLockLogs = Join-Path $missingLockRun 'logs'
    $missingLockSdk = Join-Path $missingLockRun 'sdk'
    New-Item -ItemType Directory -Path $missingLockLogs -Force | Out-Null
    New-Item -ItemType Directory -Path $missingLockSdk -Force | Out-Null
    $missingLockContext = @{
        RepoRoot = $missingLockRepo
        RunRoot = $missingLockRun
        Logs = $missingLockLogs
        SdkRoot = $missingLockSdk
        Results = [Collections.Generic.List[object]]::new()
        Cleanup = [Collections.Generic.Stack[object]]::new()
    }
    try {
        Test-ReleasePreflight -Context $missingLockContext -Inventory ([pscustomobject]@{}) `
            -MinimumAndroidDevice 'minimum' -FullAndroidDevice 'full'
        throw 'A missing release lock parent was accepted.'
    }
    catch [System.InvalidOperationException] {}
    finally {
        $null = Invoke-ReleaseCleanup -Context $missingLockContext
    }
    if (Test-Path -LiteralPath (Join-Path $missingLockRepo 'artifacts\releases')) {
        throw 'Preflight created a missing release lock parent.'
    }
    $context = New-ReleaseRunContext -RepoRoot $scratch -Version '1.0.0-preview.1'
    if (-not $context.RunRoot.StartsWith($scratch, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Run root escaped the supplied root.'
    }
    $trxFixtureDirectory = Join-Path $context.ConsumerResults 'trx-fixtures'
    New-Item -ItemType Directory -Path $trxFixtureDirectory | Out-Null
    $passingTrxPath = Join-Path $trxFixtureDirectory 'passing.trx'
    $failedTrxPath = Join-Path $trxFixtureDirectory 'failed.trx'
    $notExecutedTrxPath = Join-Path $trxFixtureDirectory 'not-executed.trx'
    $emptyTrxPath = Join-Path $trxFixtureDirectory 'empty.trx'
    $wrongNamespaceTrxPath = Join-Path $trxFixtureDirectory 'wrong-namespace.trx'
    $missingCountersTrxPath = Join-Path $trxFixtureDirectory 'missing-counters.trx'
    $misplacedCountersTrxPath = Join-Path $trxFixtureDirectory 'misplaced-counters.trx'
    $multipleCountersTrxPath = Join-Path $trxFixtureDirectory 'multiple-counters.trx'
    $trxTemplate = @'
<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <ResultSummary>
    <Counters total="{0}" executed="{1}" passed="{2}" failed="{3}" notExecuted="{4}" />
  </ResultSummary>
</TestRun>
'@
    [IO.File]::WriteAllText(
        $passingTrxPath,
        ($trxTemplate -f 3, 3, 3, 0, 0),
        [Text.UTF8Encoding]::new($false)
    )
    [IO.File]::WriteAllText(
        $failedTrxPath,
        ($trxTemplate -f 3, 3, 2, 1, 0),
        [Text.UTF8Encoding]::new($false)
    )
    [IO.File]::WriteAllText(
        $notExecutedTrxPath,
        ($trxTemplate -f 3, 2, 2, 0, 1),
        [Text.UTF8Encoding]::new($false)
    )
    [IO.File]::WriteAllText(
        $emptyTrxPath,
        ($trxTemplate -f 0, 0, 0, 0, 0),
        [Text.UTF8Encoding]::new($false)
    )
    [IO.File]::WriteAllText(
        $wrongNamespaceTrxPath,
        (($trxTemplate -f 3, 3, 3, 0, 0).Replace(
            'http://microsoft.com/schemas/VisualStudio/TeamTest/2010',
            'https://example.invalid/not-trx'
        )),
        [Text.UTF8Encoding]::new($false)
    )
    $missingCountersTrx = @'
<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <ResultSummary />
</TestRun>
'@
    [IO.File]::WriteAllText(
        $missingCountersTrxPath,
        $missingCountersTrx,
        [Text.UTF8Encoding]::new($false)
    )
    $misplacedCountersTrx = @'
<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Counters total="3" executed="3" passed="3" failed="0" notExecuted="0" />
  <ResultSummary />
</TestRun>
'@
    [IO.File]::WriteAllText(
        $misplacedCountersTrxPath,
        $misplacedCountersTrx,
        [Text.UTF8Encoding]::new($false)
    )
    $multipleCountersTrx = @'
<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <ResultSummary>
    <Counters total="3" executed="3" passed="3" failed="0" notExecuted="0" />
    <Counters total="3" executed="3" passed="3" failed="0" notExecuted="0" />
  </ResultSummary>
</TestRun>
'@
    [IO.File]::WriteAllText(
        $multipleCountersTrxPath,
        $multipleCountersTrx,
        [Text.UTF8Encoding]::new($false)
    )

    $passingTrxResult = [pscustomobject]@{ status = 'passed' }
    $null = Assert-ReleaseTrxGate -Context $context -Result $passingTrxResult `
        -Path $passingTrxPath
    if (
        $passingTrxResult.status -cne 'passed' -or
        $passingTrxResult.testCounters.total -ne 3 -or
        $passingTrxResult.testCounters.executed -ne 3 -or
        $passingTrxResult.testCounters.passed -ne 3 -or
        $passingTrxResult.testCounters.failed -ne 0 -or
        $passingTrxResult.testCounters.notExecuted -ne 0 -or
        $passingTrxResult.trxPath -cne (
            [IO.Path]::GetRelativePath($context.RunRoot, $passingTrxPath)
        )
    ) {
        throw 'A passing TRX gate did not record exact counters and its run-relative path.'
    }

    foreach ($rejectedTrxPath in @(
        $failedTrxPath
        $notExecutedTrxPath
        $emptyTrxPath
        $wrongNamespaceTrxPath
        $missingCountersTrxPath
        $misplacedCountersTrxPath
        $multipleCountersTrxPath
    )) {
        $rejectedTrxResult = [pscustomobject]@{ status = 'passed' }
        try {
            Assert-ReleaseTrxGate -Context $context -Result $rejectedTrxResult `
                -Path $rejectedTrxPath
            throw "A mandatory failing TRX gate was accepted: $rejectedTrxPath"
        }
        catch [System.IO.InvalidDataException] {}
        if ($rejectedTrxResult.status -cne 'failed') {
            throw 'A rejected TRX gate was not marked failed before throwing.'
        }
    }

    $consumerHook = Get-Variable -Name ReleaseConsumerProcessInvoker -Scope Script `
        -ErrorAction SilentlyContinue
    if ($null -eq $consumerHook) {
        throw 'The release-consumer orchestrator does not expose its scoped child-run hook.'
    }
    $newConsumerContext = {
        param([string]$Name)

        $consumerRunRoot = Join-Path $scratch $Name
        $consumerContext = @{
            RepoRoot = $repositoryRoot
            Version = '1.0.0-preview.1'
            RunRoot = $consumerRunRoot
            Packages = Join-Path $consumerRunRoot 'packages'
            Logs = Join-Path $consumerRunRoot 'logs'
            ConsumerResults = Join-Path $consumerRunRoot 'consumer-results'
            NuGetPackages = Join-Path $consumerRunRoot 'nuget-packages'
            SdkRoot = Join-Path $consumerRunRoot 'sdk'
            Results = [Collections.Generic.List[object]]::new()
        }
        foreach ($directory in @(
            $consumerContext.RunRoot
            $consumerContext.Packages
            $consumerContext.Logs
            $consumerContext.ConsumerResults
            $consumerContext.NuGetPackages
            $consumerContext.SdkRoot
        )) {
            [IO.Directory]::CreateDirectory($directory) | Out-Null
        }
        return $consumerContext
    }.GetNewClosure()
    $consumerState = [pscustomobject]@{
        Calls = [Collections.Generic.List[object]]::new()
        FailureName = $null
    }
    $script:ReleaseConsumerProcessInvoker = {
        param(
            [hashtable]$Context,
            [string]$Name,
            [string]$FilePath,
            [string[]]$ArgumentList,
            [Collections.IDictionary]$Environment,
            [string]$WorkingDirectory
        )

        $consumerState.Calls.Add([pscustomobject]@{
            Name = $Name
            FilePath = $FilePath
            ArgumentList = @($ArgumentList)
            Environment = $Environment
            WorkingDirectory = $WorkingDirectory
        })
        $failed = $Name -ceq [string]$consumerState.FailureName
        $result = [pscustomobject]@{
            name = $Name
            status = $(if ($failed) { 'failed' } else { 'passed' })
            exitCode = $(if ($failed) { 1 } else { 0 })
            durationMs = 1L
            logPath = "logs/$Name.log"
        }
        $Context.Results.Add($result)
        if ($failed) {
            throw [InvalidOperationException]::new("Injected consumer failure at $Name.")
        }
        return $result
    }.GetNewClosure()

    try {
        $minimumConsumerDevice = 'consumer-api24-device'
        $fullConsumerDevice = 'consumer-api35-device'
        $consumerContext = & $newConsumerContext 'consumer-orchestrator-success'
        $consumerResults = @(
            Invoke-ReleaseConsumers -Context $consumerContext `
                -MinimumAndroidDevice $minimumConsumerDevice `
                -FullAndroidDevice $fullConsumerDevice
        )
        $expectedConsumerNames = @(
            'avalonia-11.3.18'
            'avalonia-12.1.0'
            'wpf-debug-release-package'
            'winui-19041'
            'maui-windows'
            'maui-android-api24'
            'maui-android-api26plus'
        )
        if (
            $consumerResults.Count -ne 7 -or
            ($consumerState.Calls.Name -join "`0") -cne ($expectedConsumerNames -join "`0") -or
            @($consumerResults | Where-Object { $_.status -cne 'passed' }).Count -ne 0
        ) {
            throw 'The mocked release-consumer matrix did not return seven ordered passes.'
        }
        foreach ($call in $consumerState.Calls) {
            if (
                $call.FilePath -cne 'pwsh' -or
                $call.ArgumentList[0] -cne '-NoProfile' -or
                $call.ArgumentList[1] -cne '-File' -or
                $call.WorkingDirectory -cne $consumerContext.SdkRoot -or
                [Array]::IndexOf($call.ArgumentList, '-PackageFeed') -lt 0 -or
                [Array]::IndexOf($call.ArgumentList, '-PackageVersion') -lt 0 -or
                [Array]::IndexOf($call.ArgumentList, '-RunDirectory') -lt 0
            ) {
                throw "Consumer child-run contract changed for $($call.Name)."
            }
        }
        $minimumCall = $consumerState.Calls[5]
        $fullCall = $consumerState.Calls[6]
        if (
            ($minimumCall.ArgumentList -join "`0") -cnotmatch
                'consumer-api24-device.*-ExpectedApiLevel.*24.*-ExpectScreenshot:\$false' -or
            ($fullCall.ArgumentList -join "`0") -cnotmatch
                'consumer-api35-device.*-ExpectedApiLevel.*26.*-ExpectScreenshot:\$true'
        ) {
            throw 'The two Android consumer rows changed serial/API/screenshot semantics.'
        }

        $consumerState.Calls = [Collections.Generic.List[object]]::new()
        $consumerState.FailureName = 'winui-19041'
        $failureConsumerContext = & $newConsumerContext 'consumer-orchestrator-failure'
        try {
            Invoke-ReleaseConsumers -Context $failureConsumerContext `
                -MinimumAndroidDevice $minimumConsumerDevice `
                -FullAndroidDevice $fullConsumerDevice
            throw 'The injected consumer failure was accepted.'
        }
        catch [InvalidOperationException] {
            if (-not $_.Exception.Message.Contains(
                    'Injected consumer failure', [StringComparison]::Ordinal)) {
                throw
            }
        }
        if (
            ($consumerState.Calls.Name -join "`0") -cne
                (($expectedConsumerNames | Select-Object -First 4) -join "`0")
        ) {
            throw 'The consumer orchestrator continued or retried after child failure.'
        }
    }
    finally {
        $script:ReleaseConsumerProcessInvoker = $null
    }

    $matrixHook = Get-Variable -Name ReleaseTestProcessInvoker -Scope Script `
        -ErrorAction SilentlyContinue
    if ($null -eq $matrixHook) {
        throw 'The release test matrix does not expose its scoped process-invocation hook.'
    }

    $newMatrixContext = {
        param([string] $Name)

        $runRoot = Join-Path $scratch $Name
        $logs = Join-Path $runRoot 'logs'
        $consumerResults = Join-Path $runRoot 'consumer-results'
        $sdkRoot = Join-Path $runRoot 'sdk'
        foreach ($directory in $runRoot, $logs, $consumerResults, $sdkRoot) {
            [IO.Directory]::CreateDirectory($directory) | Out-Null
        }
        return @{
            RepoRoot = $repositoryRoot
            Version = '1.0.0-preview.1'
            RunRoot = $runRoot
            Logs = $logs
            ConsumerResults = $consumerResults
            SdkRoot = $sdkRoot
            Results = [Collections.Generic.List[object]]::new()
        }
    }.GetNewClosure()

    $matrixState = [pscustomobject]@{
        Calls = [Collections.Generic.List[object]]::new()
        FailureName = $null
    }
    $script:ReleaseTestProcessInvoker = {
        param(
            [hashtable] $Context,
            [string] $Name,
            [string] $FilePath,
            [string[]] $ArgumentList,
            [Collections.IDictionary] $Environment,
            [string] $WorkingDirectory
        )

        $environmentCopy = [ordered]@{}
        foreach ($environmentName in $Environment.Keys) {
            $environmentCopy[[string] $environmentName] = $Environment[$environmentName]
        }
        $matrixState.Calls.Add([pscustomobject]@{
            Name = $Name
            FilePath = $FilePath
            ArgumentList = @($ArgumentList)
            Environment = $environmentCopy
            EnvironmentReference = $Environment
            WorkingDirectory = $WorkingDirectory
        })

        $ordinal = $Context.Results.Count + 1
        $safeName = ($Name -replace '[^A-Za-z0-9._-]+', '-').Trim('-')
        $logPath = Join-Path $Context.Logs ('{0:D3}-{1}.log' -f $ordinal, $safeName)
        [IO.File]::WriteAllText(
            $logPath,
            "Build succeeded.`n    0 Warning(s)`n    0 Error(s)",
            [Text.UTF8Encoding]::new($false)
        )
        $failed = $Name -ceq [string] $matrixState.FailureName
        $result = [pscustomobject][ordered]@{
            name = $Name
            status = $(if ($failed) { 'failed' } else { 'passed' })
            exitCode = $(if ($failed) { 1 } else { 0 })
            durationMs = 1L
            logPath = [IO.Path]::GetRelativePath($Context.RunRoot, $logPath)
        }
        $Context.Results.Add($result)
        if ($failed) {
            throw [InvalidOperationException]::new("Injected matrix failure at $Name.")
        }

        if ($ArgumentList[0] -ceq 'test') {
            $loggerIndex = [Array]::IndexOf($ArgumentList, '--logger')
            $resultsIndex = [Array]::IndexOf($ArgumentList, '--results-directory')
            if (
                $loggerIndex -lt 0 -or
                $resultsIndex -lt 0 -or
                $ArgumentList[$loggerIndex + 1] -cnotmatch '^trx;LogFileName=.+\.trx$'
            ) {
                throw 'Mocked test invocation did not declare a TRX logger and results directory.'
            }
            $trxName = $ArgumentList[$loggerIndex + 1].Substring(
                'trx;LogFileName='.Length
            )
            $syntheticTrxPath = Join-Path $ArgumentList[$resultsIndex + 1] $trxName
            $syntheticTrx = @'
<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <ResultSummary>
    <Counters total="1" executed="1" passed="1" failed="0" notExecuted="0" />
  </ResultSummary>
</TestRun>
'@
            [IO.File]::WriteAllText(
                $syntheticTrxPath,
                $syntheticTrx,
                [Text.UTF8Encoding]::new($false)
            )
        }
        return $result
    }.GetNewClosure()

    try {
        $minimumMatrixDevice = 'explicit-api24-device'
        $fullMatrixDevice = 'explicit-api35-device'
        $matrixContext = & $newMatrixContext 'matrix-success'
        Invoke-ReleaseTestMatrix -Context $matrixContext `
            -MinimumAndroidDevice $minimumMatrixDevice `
            -FullAndroidDevice $fullMatrixDevice

        $expectedGateNames = @(
            'build-release'
            'shared-avalonia-11.3.18'
            'shared-avalonia-12.1.0'
            'driver-release'
            'wpf-debug'
            'wpf-release-contract'
            'winui-release'
            'maui-net10'
            'maui-windows'
        ) + @(
            1..20 | ForEach-Object { 'winui-cleanup-{0:D2}' -f $_ }
        ) + @(
            'maui-android-api24'
            'maui-android-api26plus'
        )
        $actualGateNames = @($matrixState.Calls | ForEach-Object Name)
        if (
            $actualGateNames.Count -ne 31 -or
            ($actualGateNames -join "`0") -cne ($expectedGateNames -join "`0")
        ) {
            throw 'The executable release matrix did not invoke the exact ordered 31 gates.'
        }
        if (
            @($actualGateNames | Sort-Object -Unique).Count -ne 31 -or
            $matrixState.Calls[0].ArgumentList[0] -cne 'build' -or
            @($matrixState.Calls | Select-Object -Skip 1 |
                Where-Object { $_.ArgumentList[0] -cne 'test' }).Count -ne 0 -or
            @($matrixState.Calls | Where-Object {
                $_.FilePath -cne 'dotnet' -or
                $_.WorkingDirectory -cne $matrixContext.SdkRoot
            }).Count -ne 0
        ) {
            throw (
                'The executable release matrix did not record one run-local dotnet build and ' +
                '30 unique run-local dotnet tests.'
            )
        }

        $solutionPath = Join-Path $repositoryRoot 'XamlMcp.slnx'
        $sharedTestPath = Join-Path $repositoryRoot `
            'tests/XamlMcp.Tests/XamlMcp.Tests.csproj'
        $driverTestPath = Join-Path $repositoryRoot `
            'tests/XamlMcp.Driver.Tests/XamlMcp.Driver.Tests.csproj'
        $wpfTestPath = Join-Path $repositoryRoot `
            'tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj'
        $winUiTestPath = Join-Path $repositoryRoot `
            'tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj'
        $mauiTestPath = Join-Path $repositoryRoot `
            'tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj'
        $trxMatrixDirectory = Join-Path $matrixContext.ConsumerResults 'trx'
        $expectedArgumentPrefixes = [ordered]@{
            'shared-avalonia-11.3.18' = @(
                'test', $sharedTestPath, '-c', 'Release',
                '-p:AvaloniaTestVersion=11.3.18', '--filter',
                'FullyQualifiedName!~AvaloniaPackageConsumerTests'
            )
            'shared-avalonia-12.1.0' = @(
                'test', $sharedTestPath, '-c', 'Release',
                '-p:AvaloniaTestVersion=12.1.0', '--filter',
                'FullyQualifiedName!~AvaloniaPackageConsumerTests'
            )
            'driver-release' = @('test', $driverTestPath, '-c', 'Release')
            'wpf-debug' = @(
                'test', $wpfTestPath, '-c', 'Debug', '--filter',
                'FullyQualifiedName!~WpfPackageConsumerTests'
            )
            'wpf-release-contract' = @(
                'test', $wpfTestPath, '-c', 'Release', '--filter',
                'ReleaseContract=true'
            )
            'winui-release' = @(
                'test', $winUiTestPath, '-c', 'Release', '--filter',
                'FullyQualifiedName!~WinUiPackageConsumerLiveTests'
            )
            'maui-net10' = @(
                'test', $mauiTestPath, '-c', 'Release', '-f', 'net10.0', '--filter',
                'FullyQualifiedName!~.Live.'
            )
            'maui-windows' = @(
                'test', $mauiTestPath, '-c', 'Release', '-f',
                'net10.0-windows10.0.26100.0', '--filter',
                'FullyQualifiedName!~LiveMauiWindowsPackageConsumerTests'
            )
            'maui-android-api24' = @(
                'test', $mauiTestPath, '-c', 'Release', '-f', 'net10.0', '--filter',
                'FullyQualifiedName~LiveMauiAndroidTransportTests|' +
                'FullyQualifiedName~LiveMauiAndroidCapabilityTests|' +
                'FullyQualifiedName~LiveMauiAndroidMcpTests'
            )
            'maui-android-api26plus' = @(
                'test', $mauiTestPath, '-c', 'Release', '-f', 'net10.0', '--filter',
                'FullyQualifiedName~LiveMauiAndroidTransportTests|' +
                'FullyQualifiedName~LiveMauiAndroidCapabilityTests|' +
                'FullyQualifiedName~LiveMauiAndroidMcpTests'
            )
        }
        $cleanupMatrixFilter = (
            'FullyQualifiedName=XamlMcp.WinUI.Tests.Attach.WinUiXamlMcpSessionTests.' +
            'DisposeAsync_Should_Remove_Discovery_Before_Dispatcher_Cleanup_Completes'
        )
        foreach ($iteration in 1..20) {
            $expectedArgumentPrefixes['winui-cleanup-{0:D2}' -f $iteration] = @(
                'test', $winUiTestPath, '-c', 'Release', '--filter', $cleanupMatrixFilter
            )
        }
        if (
            ($matrixState.Calls[0].ArgumentList -join "`0") -cne (
                @(
                    'build'
                    $solutionPath
                    '-c'
                    'Release'
                    '-p:Version=1.0.0-preview.1'
                ) -join "`0"
            )
        ) {
            throw 'The executable matrix Release build arguments changed.'
        }

        $testLoggerNames = [Collections.Generic.List[string]]::new()
        foreach ($call in @($matrixState.Calls | Select-Object -Skip 1)) {
            $expectedArguments = @(
                $expectedArgumentPrefixes[$call.Name]
                '--logger'
                "trx;LogFileName=$($call.Name).trx"
                '--results-directory'
                $trxMatrixDirectory
            )
            if (
                $null -eq $expectedArgumentPrefixes[$call.Name] -or
                ($call.ArgumentList -join "`0") -cne ($expectedArguments -join "`0")
            ) {
                throw "Executable matrix arguments changed for $($call.Name)."
            }
            $testLoggerNames.Add("$($call.Name).trx")
            if (-not (Test-Path -LiteralPath (
                Join-Path $trxMatrixDirectory "$($call.Name).trx"
            ) -PathType Leaf)) {
                throw "Executable matrix did not create the unique TRX for $($call.Name)."
            }
        }
        if (@($testLoggerNames | Sort-Object -Unique).Count -ne 30) {
            throw 'The executable matrix did not use 30 unique gate/TRX names.'
        }

        $relevantEnvironmentNames = @(
            'XAMLMCP_DESKTOP_TESTS'
            'XAMLMCP_MAUI_DESKTOP_TESTS'
            'XAMLMCP_ANDROID_DEVICE'
            'XAMLMCP_ANDROID_LIVE'
            'XAMLMCP_ANDROID_EXPECT_SCREENSHOT'
            'XAMLMCP_ANDROID_PHYSICAL'
            'XAMLMCP_MAUI_ANDROID_CONSUMER_PACKAGE'
        )
        foreach ($call in $matrixState.Calls) {
            $expectedEnvironment = [ordered]@{}
            foreach ($environmentName in $relevantEnvironmentNames) {
                $expectedEnvironment[$environmentName] = $null
            }
            if (
                $call.Name -like 'shared-*' -or
                $call.Name -like 'wpf-*' -or
                $call.Name -like 'winui-*'
            ) {
                $expectedEnvironment.XAMLMCP_DESKTOP_TESTS = '1'
            }
            elseif ($call.Name -ceq 'maui-windows') {
                $expectedEnvironment.XAMLMCP_MAUI_DESKTOP_TESTS = '1'
            }
            elseif ($call.Name -ceq 'maui-android-api24') {
                $expectedEnvironment.XAMLMCP_ANDROID_DEVICE = $minimumMatrixDevice
                $expectedEnvironment.XAMLMCP_ANDROID_LIVE = '1'
                $expectedEnvironment.XAMLMCP_ANDROID_EXPECT_SCREENSHOT = '0'
            }
            elseif ($call.Name -ceq 'maui-android-api26plus') {
                $expectedEnvironment.XAMLMCP_ANDROID_DEVICE = $fullMatrixDevice
                $expectedEnvironment.XAMLMCP_ANDROID_LIVE = '1'
                $expectedEnvironment.XAMLMCP_ANDROID_EXPECT_SCREENSHOT = '1'
            }
            foreach ($environmentName in $relevantEnvironmentNames) {
                if (
                    -not $call.Environment.Contains($environmentName) -or
                    $call.Environment[$environmentName] -cne
                        $expectedEnvironment[$environmentName]
                ) {
                    throw "Environment isolation failed for $($call.Name): $environmentName."
                }
            }
        }
        $minimumAndroidCall = $matrixState.Calls.Where({
            $_.Name -ceq 'maui-android-api24'
        })[0]
        $fullAndroidCall = $matrixState.Calls.Where({
            $_.Name -ceq 'maui-android-api26plus'
        })[0]
        if ([object]::ReferenceEquals(
            $minimumAndroidCall.EnvironmentReference,
            $fullAndroidCall.EnvironmentReference
        )) {
            throw 'The two Android gates reused one environment dictionary.'
        }
        foreach ($androidCall in $minimumAndroidCall, $fullAndroidCall) {
            $androidArguments = $androidCall.ArgumentList -join ' '
            if (
                $androidArguments.Contains('PackageConsumer', [StringComparison]::Ordinal) -or
                $androidArguments.Contains('PhysicalTests', [StringComparison]::Ordinal)
            ) {
                throw 'An Android source-live gate included a deferred or optional class.'
            }
        }
        $physicalResults = @(
            $matrixContext.Results |
                Where-Object { $_.name -ceq 'maui-android-physical' }
        )
        if (
            $physicalResults.Count -ne 1 -or
            $physicalResults[0].status -cne 'optional' -or
            $physicalResults[0].disposition -cne 'out-of-scope' -or
            @($matrixState.Calls |
                Where-Object { $_.Name -like '*physical*' }).Count -ne 0
        ) {
            throw 'The physical Android lane was not recorded exactly once without invocation.'
        }

        $matrixState.Calls = [Collections.Generic.List[object]]::new()
        $matrixState.FailureName = 'winui-cleanup-07'
        $failureMatrixContext = & $newMatrixContext 'matrix-failure'
        try {
            Invoke-ReleaseTestMatrix -Context $failureMatrixContext `
                -MinimumAndroidDevice $minimumMatrixDevice `
                -FullAndroidDevice $fullMatrixDevice
            throw 'The injected matrix failure was accepted.'
        }
        catch [InvalidOperationException] {
            if (
                -not $_.Exception.Message.Contains(
                    'Injected matrix failure',
                    [StringComparison]::Ordinal
                )
            ) {
                throw
            }
        }
        $expectedFailureGateNames = @(
            $expectedGateNames |
                Select-Object -First (
                    [Array]::IndexOf($expectedGateNames, 'winui-cleanup-07') + 1
                )
        )
        $actualFailureGateNames = @($matrixState.Calls | ForEach-Object Name)
        if (
            ($actualFailureGateNames -join "`0") -cne
                ($expectedFailureGateNames -join "`0") -or
            @($actualFailureGateNames |
                Where-Object { $_ -ceq 'winui-cleanup-07' }).Count -ne 1 -or
            @($actualFailureGateNames |
                Where-Object {
                    $_ -ceq 'winui-cleanup-08' -or $_ -like 'maui-android-*'
                }).Count -ne 0
        ) {
            throw 'The executable matrix continued or retried after an injected failure.'
        }
    }
    finally {
        $script:ReleaseTestProcessInvoker = $null
    }

    $logCountBeforeProbe = @(Get-ChildItem -LiteralPath $context.Logs -File).Count
    $probeOutput = Invoke-ReleasePreflightCommand -Context $context -Name 'no-log probe' `
        -FilePath 'pwsh' -ArgumentList @('-NoProfile', '-Command', '[Console]::Write("clean")') `
        -WorkingDirectory $context.SdkRoot -WriteLog $false
    if (
        $probeOutput -cne 'clean' -or
        $context.Results[-1].logPath -ne $null -or
        @(Get-ChildItem -LiteralPath $context.Logs -File).Count -ne $logCountBeforeProbe
    ) {
        throw 'The no-log preflight probe wrote run-local output.'
    }
    $log = Protect-ReleaseText "token=secret serial=emulator-5554 port=43123 C:\private\dir"
    foreach ($secret in 'secret','emulator-5554','43123','C:\private\dir') {
        if ($log.Contains($secret, [StringComparison]::Ordinal)) { throw "Redaction leaked $secret" }
    }
    $jsonLog = Protect-ReleaseText (
        '{"token":"quoted-secret","serial": "emulator-5556","port":43124,' +
        '"message":"token remains benign"}'
    )
    foreach ($secret in 'quoted-secret', 'emulator-5556', '43124') {
        if ($jsonLog.Contains($secret, [StringComparison]::Ordinal)) {
            throw "JSON redaction leaked $secret"
        }
    }
    $parsedLog = $jsonLog | ConvertFrom-Json
    if ($parsedLog.message -cne 'token remains benign') {
        throw 'Redaction corrupted benign JSON text.'
    }
    if ((Protect-ReleaseText 'token remains benign') -cne 'token remains benign') {
        throw 'Redaction corrupted benign unstructured text.'
    }
    $singleQuotedLog = Protect-ReleaseText "password='abc''def'"
    if (
        $singleQuotedLog.Contains('abc', [StringComparison]::Ordinal) -or
        $singleQuotedLog.Contains('def', [StringComparison]::Ordinal) -or
        $singleQuotedLog -cne "password='[REDACTED]'"
    ) {
        throw 'Doubled-single-quoted secret was not fully redacted.'
    }
    $backslashEscapedLog = Protect-ReleaseText '{"token":"abc\"def"}'
    if (
        $backslashEscapedLog.Contains('abc', [StringComparison]::Ordinal) -or
        $backslashEscapedLog.Contains('def', [StringComparison]::Ordinal)
    ) {
        throw 'Backslash-escaped JSON secret was not fully redacted.'
    }
    $null = $backslashEscapedLog | ConvertFrom-Json
    $structuredLog = Protect-ReleaseText (
        '{"token":{"nested":"object-raw-secret"},' +
        '"serial":["array-raw-secret","second-array-secret"],' +
        '"safe":{"nested":"benign-value"}}'
    )
    foreach ($secret in 'object-raw-secret', 'array-raw-secret', 'second-array-secret') {
        if ($structuredLog.Contains($secret, [StringComparison]::Ordinal)) {
            throw "Structured raw redaction leaked $secret"
        }
    }
    $parsedStructuredLog = $structuredLog | ConvertFrom-Json
    if (
        $parsedStructuredLog.token -cne '[REDACTED]' -or
        $parsedStructuredLog.serial -cne '[REDACTED]' -or
        $parsedStructuredLog.safe.nested -cne 'benign-value'
    ) {
        throw 'Structured raw redaction corrupted JSON shape or benign values.'
    }
    Assert-ReleasePathBelow -Path (Join-Path $context.RunRoot 'logs') -Root $context.RunRoot
    try { Assert-ReleasePathBelow -Path $scratch -Root $context.RunRoot; throw 'Escape accepted.' }
    catch [System.ArgumentException] {}
    if ($IsWindows) {
        $outsideTarget = Join-Path $scratch 'junction-target'
        $nestedTarget = Join-Path $outsideTarget 'nested'
        New-Item -ItemType Directory -Path $nestedTarget | Out-Null
        $escapedFile = Join-Path $nestedTarget 'escaped.nupkg'
        Set-Content -LiteralPath $escapedFile -Value 'outside'
        $junctionPath = Join-Path $context.Packages 'nested-junction'
        New-Item -ItemType Junction -Path $junctionPath -Target $outsideTarget | Out-Null
        try {
            Assert-ReleasePathBelow -Path (Join-Path $junctionPath 'nested/escaped.nupkg') `
                -Root $context.Packages
            throw 'An existing child routed through a junction escaped containment.'
        }
        catch [System.ArgumentException] {}
    }
    else {
        Write-Host 'Skipping junction containment test: Windows reparse points are unavailable.'
    }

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
    if (($processResult.PSObject.Properties.Name -join ',') -cne 'name,status,exitCode,durationMs,logPath') {
        throw 'Process result schema or property order changed.'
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

    $beforeStartFailure = $context.Results.Count
    try {
        Invoke-ReleaseProcess -Context $context -Name 'start failure' `
            -FilePath ('missing-release-executable-' + [guid]::NewGuid().ToString('N')) `
            -ArgumentList @()
        throw 'A process start failure was accepted.'
    }
    catch [System.ComponentModel.Win32Exception] {}
    if ($context.Results.Count -ne ($beforeStartFailure + 1)) {
        throw 'Process start failure was not recorded.'
    }
    $startFailure = $context.Results[-1]
    if ($startFailure.status -ne 'failed' -or $null -ne $startFailure.exitCode) {
        throw 'Process start failure result was invalid.'
    }
    if (-not (Test-Path -LiteralPath (Join-Path $context.RunRoot $startFailure.logPath))) {
        throw 'Process start failure log was not written.'
    }

    $volumeCommand = @'
for ($i = 0; $i -lt 512; $i++) {
    [Console]::Out.WriteLine(('out-{0:D4} ' -f $i) + ('o' * 2048))
    [Console]::Error.WriteLine(('err-{0:D4} ' -f $i) + ('e' * 2048))
}
'@
    $volumeResult = Invoke-ReleaseProcess -Context $context -Name 'dual stream volume' -FilePath 'pwsh' `
        -ArgumentList @('-NoProfile', '-Command', $volumeCommand)
    $volumeLog = Get-Content -LiteralPath (Join-Path $context.RunRoot $volumeResult.logPath) -Raw
    if (
        -not $volumeLog.Contains('out-0511', [StringComparison]::Ordinal) -or
        -not $volumeLog.Contains('err-0511', [StringComparison]::Ordinal)
    ) {
        throw 'High-volume stdout/stderr capture was incomplete.'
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
    if ($context.CleanupResults.Count -ne 2 -or $context.CleanupFailed) {
        throw 'An empty cleanup call erased prior cleanup state.'
    }

    $cleanupAttempts = [Collections.Generic.List[int]]::new()
    Register-ReleaseCleanup -Context $context -Name 'retry-once' -Action {
        $cleanupAttempts.Add($cleanupAttempts.Count + 1)
        if ($cleanupAttempts.Count -eq 1) { throw 'first cleanup attempt fails' }
    }
    $failedCleanup = @(Invoke-ReleaseCleanup -Context $context)
    if (
        $failedCleanup.Count -ne 1 -or
        $failedCleanup[0].status -ne 'failed' -or
        $context.Cleanup.Count -ne 1 -or
        -not $context.CleanupFailed
    ) {
        throw 'Failed cleanup registration was not retained.'
    }
    $retriedCleanup = @(Invoke-ReleaseCleanup -Context $context)
    if (
        $retriedCleanup.Count -ne 1 -or
        $retriedCleanup[0].status -ne 'passed' -or
        $context.Cleanup.Count -ne 0
    ) {
        throw 'Retained cleanup registration did not retry exactly once.'
    }
    if (@(Invoke-ReleaseCleanup -Context $context).Count -ne 0) {
        throw 'Successful cleanup retry was run again.'
    }
    if (-not $context.CleanupFailed -or $context.CleanupResults.Count -ne 4) {
        throw 'Cleanup retry erased cumulative failure evidence.'
    }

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
        try {
            Register-ReleaseOwnership -RunDirectory $context.RunRoot -Kind Process `
                -Identity ([pscustomobject]@{ processId = $ownedProcess.Id })
            throw 'A process object without start identity was accepted.'
        }
        catch [System.ArgumentException] {}
        try {
            Register-ReleaseOwnership -RunDirectory $context.RunRoot -Kind Process `
                -Identity ([pscustomobject]@{
                    processId = $ownedProcess.Id
                    startTimeUtcTicks = 0
                })
            throw 'A mismatched process start identity was accepted.'
        }
        catch [System.ArgumentException] {}
        try {
            Register-ReleaseOwnership -RunDirectory $context.RunRoot -Kind Process -Identity 'not-a-pid'
            throw 'An invalid string process identity was accepted.'
        }
        catch [System.ArgumentException] {}

        $ownershipPath = Join-Path $context.RunRoot 'ownership.jsonl'
        $mismatchedRecord = [ordered]@{
            kind = 'Process'
            identity = [ordered]@{
                processId = $ownedProcess.Id
                startTimeUtcTicks = 1
            }
        } | ConvertTo-Json -Compress
        [IO.File]::WriteAllText($ownershipPath, $mismatchedRecord, [Text.UTF8Encoding]::new($false))
        $mismatchedCleanup = @(Invoke-ReleaseCleanup -Context $context)
        if (
            $mismatchedCleanup.Count -ne 1 -or
            $mismatchedCleanup[0].status -ne 'failed' -or
            $ownedProcess.HasExited
        ) {
            throw 'Mismatched process ownership was not refused safely.'
        }
        if (-not (Test-Path -LiteralPath $ownershipPath)) {
            throw 'Failed mismatched ownership record was discarded.'
        }
        Remove-Item -LiteralPath $ownershipPath -Force

        Register-ReleaseOwnership -RunDirectory $context.RunRoot -Kind Process `
            -Identity $ownedProcess.Id.ToString([Globalization.CultureInfo]::InvariantCulture)
        $ownershipRecord = Get-Content -LiteralPath $ownershipPath -Raw | ConvertFrom-Json
        if (
            $ownershipRecord.identity.processId -ne $ownedProcess.Id -or
            $ownershipRecord.identity.startTimeUtcTicks -ne $ownedProcess.StartTime.ToUniversalTime().Ticks
        ) {
            throw 'String PID was not normalized to PID plus exact start identity.'
        }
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

    if ($IsWindows) {
        $fakeAdbDirectory = Join-Path $context.Staging 'fake-adb'
        New-Item -ItemType Directory -Path $fakeAdbDirectory | Out-Null
        $fakeAdbPath = Join-Path $fakeAdbDirectory 'adb.exe'
        $fakeAdbArguments = Join-Path $context.Staging 'fake-adb-arguments.txt'
        $fakeAdbProjectDirectory = Join-Path $context.Staging 'fake-adb-project'
        New-Item -ItemType Directory -Path $fakeAdbProjectDirectory | Out-Null
        $fakeAdbProject = Join-Path $fakeAdbProjectDirectory 'FakeAdb.csproj'
        $fakeAdbNuGetConfig = Join-Path $fakeAdbProjectDirectory 'NuGet.Config'
        [IO.File]::WriteAllText(
            $fakeAdbProject,
            @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <AssemblyName>adb</AssemblyName>
    <UseAppHost>true</UseAppHost>
  </PropertyGroup>
</Project>
'@,
            [Text.UTF8Encoding]::new($false)
        )
        [IO.File]::WriteAllText(
            $fakeAdbNuGetConfig,
            @'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
  </packageSources>
  <auditSources>
    <clear />
  </auditSources>
</configuration>
'@,
            [Text.UTF8Encoding]::new($false)
        )
        $fakeAdbSource = @'
using System;
using System.IO;

public static class FakeAdbProgram
{
    public static int Main(string[] args)
    {
        File.WriteAllLines(
            Environment.GetEnvironmentVariable("XAMLMCP_FAKE_ADB_ARGUMENTS")
                ?? throw new InvalidOperationException("Missing argument capture path."),
            args);
        return 0;
    }
}
'@
        [IO.File]::WriteAllText(
            (Join-Path $fakeAdbProjectDirectory 'Program.cs'),
            $fakeAdbSource,
            [Text.UTF8Encoding]::new($false)
        )
        & dotnet restore $fakeAdbProject --configfile $fakeAdbNuGetConfig `
            -p:NuGetAudit=false --nologo --verbosity quiet
        if ($LASTEXITCODE -ne 0) {
            throw 'Unable to restore the local fake ADB project from cleared package sources.'
        }
        & dotnet build $fakeAdbProject -c Release -o $fakeAdbDirectory --no-restore `
            --nologo --verbosity quiet
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $fakeAdbPath)) {
            throw 'Unable to build the local fake ADB executable.'
        }
        $priorPath = $env:PATH
        $priorCapturePath = $env:XAMLMCP_FAKE_ADB_ARGUMENTS
        try {
            $env:PATH = $fakeAdbDirectory + [IO.Path]::PathSeparator + $priorPath
            $env:XAMLMCP_FAKE_ADB_ARGUMENTS = $fakeAdbArguments
            Register-ReleaseOwnership -RunDirectory $context.RunRoot -Kind AdbForward `
                -Identity ([ordered]@{
                    deviceSerial = 'emulator-5560'
                    local = 'tcp:43126'
                })
            $adbCleanup = @(Invoke-ReleaseCleanup -Context $context)
            if ($adbCleanup.Count -ne 1 -or $adbCleanup[0].status -ne 'passed') {
                throw "Fake ADB cleanup failed: $($adbCleanup | ConvertTo-Json -Compress)"
            }
            $actualAdbArguments = @(Get-Content -LiteralPath $fakeAdbArguments)
            $expectedAdbArguments = @('-s', 'emulator-5560', 'forward', '--remove', 'tcp:43126')
            if (($actualAdbArguments -join ',') -cne ($expectedAdbArguments -join ',')) {
                throw "ADB cleanup arguments were not exactly scoped: $($actualAdbArguments -join ',')"
            }
        }
        finally {
            $env:PATH = $priorPath
            if ($null -eq $priorCapturePath) {
                Remove-Item Env:XAMLMCP_FAKE_ADB_ARGUMENTS -ErrorAction SilentlyContinue
            }
            else {
                $env:XAMLMCP_FAKE_ADB_ARGUMENTS = $priorCapturePath
            }
        }
    }
    else {
        Write-Host 'Skipping fake ADB executable test: Windows executable output is unavailable.'
    }

    Add-ReleaseFailure -Context $context -Exception ([InvalidOperationException]::new(
        'token=evidence-secret C:\private\evidence'
    ))
    Add-Type -TypeDefinition @'
public struct ReleaseRedactionStruct
{
    public string Token { get; set; }
    public string Safe { get; set; }
}
'@
    $customValue = [ReleaseRedactionStruct]::new()
    $customValue.Token = 'custom-struct-secret'
    $customValue.Safe = 'custom-struct-benign'
    $boundaryValue = 'depth-boundary-leaf'
    for ($depthIndex = 0; $depthIndex -lt 8; $depthIndex++) {
        $boundaryValue = [pscustomobject][ordered]@{ child = $boundaryValue }
    }
    $context.Results.Add([pscustomobject][ordered]@{
        name = 'structured-evidence'
        status = 'failed'
        exitCode = $null
        durationMs = 0L
        logPath = $null
        details = '{"token":"escaped-evidence-secret"}'
        metadata = [pscustomobject][ordered]@{
            token = [pscustomobject]@{ nested = 'object-evidence-secret' }
            serial = @('array-evidence-secret', 'second-evidence-secret')
            safe = [pscustomobject]@{ nested = 'benign-evidence-value' }
            safeArray = @('first-benign-value', 'second-benign-value')
            uri = [Uri] 'https://uri-user-secret:uri-password-secret@example.invalid/path?token=uri-query-secret&safe=retained'
            customValue = $customValue
            depthBoundary = $boundaryValue
        }
    })
    $evidenceWarnings = @()
    $evidence = Write-ReleaseEvidence -Context $context -Status failed `
        -WarningVariable +evidenceWarnings
    if ($evidenceWarnings.Count -ne 0) {
        throw "Accepted evidence emitted a serialization warning: $($evidenceWarnings -join '; ')"
    }
    if (-not (Test-Path -LiteralPath $evidence.ResultPath)) { throw 'Result evidence was not written.' }
    if (-not (Test-Path -LiteralPath $evidence.SummaryPath)) { throw 'Summary evidence was not written.' }
    $resultEvidence = Get-Content -LiteralPath $evidence.ResultPath -Raw
    if ($resultEvidence.Contains('evidence-secret', [StringComparison]::Ordinal)) {
        throw 'Result evidence leaked a token.'
    }
    if ($resultEvidence.Contains('C:\\private\\evidence', [StringComparison]::Ordinal)) {
        throw 'Result evidence leaked a private path.'
    }
    foreach (
        $secret in
            'escaped-evidence-secret',
            'object-evidence-secret',
            'array-evidence-secret',
            'second-evidence-secret',
            'uri-user-secret',
            'uri-password-secret',
            'uri-query-secret',
            'custom-struct-secret'
    ) {
        if ($resultEvidence.Contains($secret, [StringComparison]::Ordinal)) {
            throw "Result evidence leaked $secret"
        }
    }
    $parsedEvidence = $resultEvidence | ConvertFrom-Json
    if (
        ($parsedEvidence.PSObject.Properties.Name -join ',') -cne
            'version,gitCommit,sdkVersion,status,results,cleanup' -or
        $parsedEvidence.status -cne 'failed' -or
        $parsedEvidence.results.Count -ne $context.Results.Count -or
        $parsedEvidence.cleanup.Count -ne $context.CleanupResults.Count -or
        ($parsedEvidence.results.name -join ',') -cne ($context.Results.name -join ',')
    ) {
        throw 'Result evidence schema, status, cardinality, or order changed.'
    }
    $structuredEvidence = $parsedEvidence.results[-1]
    if (
        $structuredEvidence.metadata.token -cne '[REDACTED]' -or
        $structuredEvidence.metadata.serial -cne '[REDACTED]' -or
        $structuredEvidence.metadata.safe.nested -cne 'benign-evidence-value' -or
        ($structuredEvidence.metadata.safeArray -join ',') -cne
            'first-benign-value,second-benign-value' -or
        $structuredEvidence.metadata.customValue.Token -cne '[REDACTED]' -or
        $structuredEvidence.metadata.customValue.Safe -cne 'custom-struct-benign' -or
        -not $structuredEvidence.details.Contains('[REDACTED]', [StringComparison]::Ordinal)
    ) {
        throw 'Structure-aware evidence redaction changed schema or retained sensitive values.'
    }
    if (-not ([string] $structuredEvidence.metadata.uri).Contains('safe=retained')) {
        throw 'URI sanitization discarded a benign query value.'
    }
    $boundaryCursor = $structuredEvidence.metadata.depthBoundary
    for ($depthIndex = 0; $depthIndex -lt 8; $depthIndex++) {
        $boundaryCursor = $boundaryCursor.child
    }
    if ($boundaryCursor -cne 'depth-boundary-leaf') {
        throw 'Evidence at the supported depth boundary lost schema.'
    }

    $tooDeepValue = 'too-deep-leaf'
    for ($depthIndex = 0; $depthIndex -lt 9; $depthIndex++) {
        $tooDeepValue = [pscustomobject]@{ child = $tooDeepValue }
    }
    $context.Results.Add([pscustomobject]@{
        name = 'too-deep'
        metadata = [pscustomobject]@{ depthBoundary = $tooDeepValue }
    })
    try {
        Write-ReleaseEvidence -Context $context -Status failed
        throw 'Evidence beyond the shared depth bound was accepted.'
    }
    catch [System.IO.InvalidDataException] {
        if (-not $_.Exception.Message.Contains('maximum depth 12', [StringComparison]::Ordinal)) {
            throw 'Depth rejection did not report the shared maximum.'
        }
    }
    finally {
        $context.Results.RemoveAt($context.Results.Count - 1)
    }

    $cycle = [pscustomobject]@{}
    Add-Member -InputObject $cycle -MemberType NoteProperty -Name self -Value $cycle
    $context.Results.Add([pscustomobject]@{ name = 'cycle'; metadata = $cycle })
    try {
        Write-ReleaseEvidence -Context $context -Status failed
        throw 'Cyclic evidence was accepted.'
    }
    catch [System.IO.InvalidDataException] {
        if (-not $_.Exception.Message.Contains('cycle', [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Cycle rejection did not identify the cycle.'
        }
    }
    finally {
        $context.Results.RemoveAt($context.Results.Count - 1)
    }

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

    $context.GitCommit = '0123456789012345678901234567890123456789'
    $packResultFixtureDirectory = Join-Path $context.Logs 'package-result-fixtures'
    New-Item -ItemType Directory -Path $packResultFixtureDirectory -Force | Out-Null
    $packResultIndex = 0
    $packResults = @(
        foreach ($package in $inventory.packages) {
            $packResultIndex++
            $logPath = Join-Path $packResultFixtureDirectory (
                '{0:D3}-pack-{1}.log' -f $packResultIndex, $package.id
            )
            [IO.File]::WriteAllText(
                $logPath,
                'pack completed without diagnostics',
                [Text.UTF8Encoding]::new($false)
            )
            [pscustomobject]@{
                name = "pack $($package.id)"
                status = 'passed'
                exitCode = 0
                durationMs = 1
                logPath = [IO.Path]::GetRelativePath($context.RunRoot, $logPath)
            }
        }
    )
    $packResultContext = @{
        RunRoot = $context.RunRoot
        Logs = $context.Logs
        Results = @()
    }
    try {
        Assert-ReleasePackageResults -Context $packResultContext -Inventory $inventory
        throw 'An absent package-result set was accepted.'
    }
    catch [System.IO.InvalidDataException] {}

    $packResultContext.Results = @($packResults + $packResults[0])
    try {
        Assert-ReleasePackageResults -Context $packResultContext -Inventory $inventory
        throw 'A duplicate package result was accepted.'
    }
    catch [System.IO.InvalidDataException] {}

    $missingLogResults = @($packResults | ForEach-Object { $_.PSObject.Copy() })
    $missingLogResults[0].logPath = (
        'logs/package-result-fixtures/999-pack-XamlMcp.Protocol.log'
    )
    $packResultContext.Results = $missingLogResults
    try {
        Assert-ReleasePackageResults -Context $packResultContext -Inventory $inventory
        throw 'A package result with an absent log was accepted.'
    }
    catch [System.IO.InvalidDataException] {}

    $mismatchedLogResults = @($packResults | ForEach-Object { $_.PSObject.Copy() })
    $firstLogPath = $mismatchedLogResults[0].logPath
    $mismatchedLogResults[0].logPath = $mismatchedLogResults[1].logPath
    $mismatchedLogResults[1].logPath = $firstLogPath
    $packResultContext.Results = $mismatchedLogResults
    try {
        Assert-ReleasePackageResults -Context $packResultContext -Inventory $inventory
        throw 'Package results that referenced mismatched logs were accepted.'
    }
    catch [System.IO.InvalidDataException] {}

    $packResultContext.Results = $packResults
    Assert-ReleasePackageResults -Context $packResultContext -Inventory $inventory

    $fixtureRoot = Join-Path $context.Staging 'archive-fixtures'
    $wrongFixtureRoot = Join-Path $fixtureRoot 'wrong'
    $validFixtureRoot = Join-Path $fixtureRoot 'valid'
    foreach ($fixtureDirectory in $wrongFixtureRoot, $validFixtureRoot) {
        New-Item -ItemType Directory -Path (Join-Path $fixtureDirectory 'lib/net8.0') -Force |
            Out-Null
    }

    $wrongNuspec = @'
<?xml version="1.0" encoding="utf-8"?>
<package>
  <metadata>
    <id>Wrong.Package</id>
    <version>9.9.9</version>
  </metadata>
</package>
'@
    [IO.File]::WriteAllText(
        (Join-Path $wrongFixtureRoot 'Wrong.Package.nuspec'),
        $wrongNuspec,
        [Text.UTF8Encoding]::new($false)
    )
    $wrongPackageDirectory = Join-Path $context.Packages 'wrong'
    New-Item -ItemType Directory -Path $wrongPackageDirectory -Force | Out-Null
    $wrongPackagePath = Join-Path $wrongPackageDirectory 'XamlMcp.Protocol.1.0.0-preview.1.nupkg'
    [IO.Compression.ZipFile]::CreateFromDirectory($wrongFixtureRoot, $wrongPackagePath)
    try {
        Test-ReleasePackageArchive -PackagePath $wrongPackagePath `
            -Expected $inventory.packages[0] -Context $context
        throw 'An archive with the wrong package ID and version was accepted.'
    }
    catch [System.IO.InvalidDataException] {}

    $validNuspec = @'
<?xml version="1.0" encoding="utf-8"?>
<package>
  <metadata>
    <id>XamlMcp.Protocol</id>
    <version>1.0.0-preview.1</version>
    <authors>Rahul TR</authors>
    <description>Synthetic archive used to verify release package shape.</description>
    <license type="expression">Apache-2.0</license>
    <readme>README.md</readme>
    <repository type="git"
                url="https://github.com/trrahul/AvaloniaAiInspector"
                commit="0123456789012345678901234567890123456789" />
  </metadata>
</package>
'@
    [IO.File]::WriteAllText(
        (Join-Path $validFixtureRoot 'XamlMcp.Protocol.nuspec'),
        $validNuspec,
        [Text.UTF8Encoding]::new($false)
    )
    [IO.File]::WriteAllText(
        (Join-Path $validFixtureRoot 'README.md'),
        'synthetic readme',
        [Text.UTF8Encoding]::new($false)
    )
    [IO.File]::WriteAllBytes(
        (Join-Path $validFixtureRoot 'lib/net8.0/XamlMcp.Protocol.dll'),
        [byte[]]@(1, 2, 3, 4)
    )
    [IO.File]::WriteAllBytes(
        (Join-Path $validFixtureRoot 'lib/net8.0/XamlMcp.Protocol.xml'),
        [byte[]]@(5, 6, 7, 8)
    )
    $validPackageDirectory = Join-Path $context.Packages 'valid'
    New-Item -ItemType Directory -Path $validPackageDirectory -Force | Out-Null
    $validPackagePath = Join-Path $validPackageDirectory 'XamlMcp.Protocol.1.0.0-preview.1.nupkg'
    [IO.Compression.ZipFile]::CreateFromDirectory($validFixtureRoot, $validPackagePath)
    $validResults = @(
        Test-ReleasePackageArchive -PackagePath $validPackagePath `
            -Expected $inventory.packages[0] -Context $context
    )
    $expectedPackageHash = (
        Get-FileHash -LiteralPath $validPackagePath -Algorithm SHA256
    ).Hash.ToLowerInvariant()
    if ($validResults.Count -ne 1 -or $validResults[0].sha256 -cne $expectedPackageHash) {
        throw 'A structurally valid archive did not return its expected SHA-256.'
    }

    $serverPackage = @(
        $inventory.packages | Where-Object { $_.id -ceq 'XamlMcp.Server' }
    )[0]
    $validServerFixtureRoot = Join-Path $fixtureRoot 'server-valid'
    $spoofedServerFixtureRoot = Join-Path $fixtureRoot 'server-spoofed'
    foreach ($serverDirectory in @(
        $validServerFixtureRoot
        (Join-Path $validServerFixtureRoot '.mcp')
        (Join-Path $validServerFixtureRoot 'tools/net10.0/any')
        (Join-Path $validServerFixtureRoot 'tools/net10.0/any/driver')
    )) {
        New-Item -ItemType Directory -Path $serverDirectory -Force | Out-Null
    }
    $validServerNuspec = @'
<?xml version="1.0" encoding="utf-8"?>
<package>
  <metadata>
    <id>XamlMcp.Server</id>
    <version>1.0.0-preview.1</version>
    <authors>Rahul TR</authors>
    <description>Synthetic Server archive used to verify package types.</description>
    <license type="expression">Apache-2.0</license>
    <readme>README.md</readme>
    <repository type="git"
                url="https://github.com/trrahul/AvaloniaAiInspector"
                commit="0123456789012345678901234567890123456789" />
    <packageTypes>
      <packageType name="DotnetTool" />
      <packageType name="McpServer" />
    </packageTypes>
  </metadata>
</package>
'@
    $spoofedServerNuspec = @'
<?xml version="1.0" encoding="utf-8"?>
<package>
  <metadata>
    <id>XamlMcp.Server</id>
    <version>1.0.0-preview.1</version>
    <authors>Rahul TR</authors>
    <description>Synthetic Server archive with a nested package-type spoof.</description>
    <license type="expression">Apache-2.0</license>
    <readme>README.md</readme>
    <repository type="git"
                url="https://github.com/trrahul/AvaloniaAiInspector"
                commit="0123456789012345678901234567890123456789" />
    <packageTypes>
      <packageType name="DotnetTool" />
    </packageTypes>
    <unrelated>
      <packageType name="McpServer" />
    </unrelated>
  </metadata>
</package>
'@
    [IO.File]::WriteAllText(
        (Join-Path $validServerFixtureRoot 'XamlMcp.Server.nuspec'),
        $validServerNuspec,
        [Text.UTF8Encoding]::new($false)
    )
    [IO.File]::WriteAllText(
        (Join-Path $validServerFixtureRoot 'README.md'),
        'synthetic server readme',
        [Text.UTF8Encoding]::new($false)
    )
    $serverManifest = @'
{
  "version": "1.0.0-preview.1",
  "packages": [
    {
      "identifier": "XamlMcp.Server",
      "version": "1.0.0-preview.1"
    }
  ]
}
'@
    [IO.File]::WriteAllText(
        (Join-Path $validServerFixtureRoot '.mcp/server.json'),
        $serverManifest,
        [Text.UTF8Encoding]::new($false)
    )
    foreach ($serverEntryName in @(
        'tools/net10.0/any/XamlMcp.Server.dll'
        'tools/net10.0/any/XamlMcp.Server.xml'
        'tools/net10.0/any/driver/XamlMcp.Driver.dll'
        'tools/net10.0/any/driver/FlaUI.Core.dll'
        'tools/net10.0/any/driver/FlaUI.UIA3.dll'
        'tools/net10.0/any/driver/Interop.UIAutomationClient.dll'
        'tools/net10.0/any/driver/System.Management.dll'
    )) {
        [IO.File]::WriteAllBytes(
            (Join-Path $validServerFixtureRoot $serverEntryName),
            [byte[]]@(9, 10, 11, 12)
        )
    }
    Copy-Item -LiteralPath $validServerFixtureRoot -Destination $spoofedServerFixtureRoot -Recurse
    [IO.File]::WriteAllText(
        (Join-Path $spoofedServerFixtureRoot 'XamlMcp.Server.nuspec'),
        $spoofedServerNuspec,
        [Text.UTF8Encoding]::new($false)
    )

    $validServerPackageDirectory = Join-Path $context.Packages 'server-valid'
    $spoofedServerPackageDirectory = Join-Path $context.Packages 'server-spoofed'
    foreach ($serverPackageDirectory in $validServerPackageDirectory, $spoofedServerPackageDirectory) {
        New-Item -ItemType Directory -Path $serverPackageDirectory -Force | Out-Null
    }
    $validServerPackagePath = Join-Path $validServerPackageDirectory `
        'XamlMcp.Server.1.0.0-preview.1.nupkg'
    $spoofedServerPackagePath = Join-Path $spoofedServerPackageDirectory `
        'XamlMcp.Server.1.0.0-preview.1.nupkg'
    [IO.Compression.ZipFile]::CreateFromDirectory(
        $validServerFixtureRoot,
        $validServerPackagePath
    )
    [IO.Compression.ZipFile]::CreateFromDirectory(
        $spoofedServerFixtureRoot,
        $spoofedServerPackagePath
    )
    $validServerResults = @(
        Test-ReleasePackageArchive -PackagePath $validServerPackagePath `
            -Expected $serverPackage -Context $context
    )
    if ($validServerResults.Count -ne 1) {
        throw 'A Server archive with direct package types was not accepted exactly once.'
    }
    try {
        Test-ReleasePackageArchive -PackagePath $spoofedServerPackagePath `
            -Expected $serverPackage -Context $context
        throw 'An unrelated nested packageType spoof was accepted.'
    }
    catch [System.IO.InvalidDataException] {}

    $nineUnreadablePackages = @(
        1..9 | ForEach-Object {
            Join-Path $context.Packages ('unreadable-{0}.nupkg' -f $_)
        }
    )
    try {
        Test-ReleasePackages -Context $context -Inventory $inventory `
            -PackagePaths $nineUnreadablePackages
        throw 'A nine-package archive set was accepted.'
    }
    catch [System.ArgumentException] {}
}
finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force
}

Write-Host 'Release script tests passed.'
