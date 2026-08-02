Set-StrictMode -Version Latest

$script:ReleaseTestVersion = '1.0.0-preview.2'

function Copy-ReleaseTestEnvironment {
    param(
        [Parameter(Mandatory)]
        [Collections.IDictionary] $Source,

        [Collections.IDictionary] $Overrides
    )

    $copy = [ordered]@{}
    foreach ($name in $Source.Keys) {
        $copy[[string] $name] = $Source[$name]
    }
    if ($null -ne $Overrides) {
        foreach ($name in $Overrides.Keys) {
            $copy[[string] $name] = $Overrides[$name]
        }
    }
    return $copy
}

function Invoke-ReleaseDotnetTestGate {
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [ValidatePattern('^[A-Za-z0-9._-]+$')]
        [string] $Name,

        [Parameter(Mandatory)]
        [string[]] $ArgumentList,

        [Parameter(Mandatory)]
        [Collections.IDictionary] $Environment,

        [Parameter(Mandatory)]
        [string] $TrxDirectory
    )

    $trxPath = Join-Path $TrxDirectory "$Name.trx"
    Assert-ReleasePathBelow -Path $trxPath -Root $Context.ConsumerResults
    if (Test-Path -LiteralPath $trxPath) {
        throw [InvalidOperationException]::new(
            "The mandatory test gate TRX path already exists: $Name"
        )
    }

    $arguments = @(
        'test'
        $ArgumentList
        '--logger'
        "trx;LogFileName=$Name.trx"
        '--results-directory'
        $TrxDirectory
    )
    $result = Invoke-ReleaseProcess -Context $Context -Name $Name -FilePath 'dotnet' `
        -ArgumentList $arguments -Environment $Environment `
        -WorkingDirectory $Context.SdkRoot
    $null = Assert-ReleaseTrxGate -Context $Context -Result $result -Path $trxPath
    return $result
}

function Invoke-ReleaseTestMatrix {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [string] $MinimumAndroidDevice,

        [Parameter(Mandatory)]
        [string] $FullAndroidDevice
    )

    if ([string] $Context.Version -cne $script:ReleaseTestVersion) {
        throw [InvalidOperationException]::new(
            "The release test matrix is restricted to $script:ReleaseTestVersion."
        )
    }
    if (
        [string]::IsNullOrWhiteSpace($MinimumAndroidDevice) -or
        [string]::IsNullOrWhiteSpace($FullAndroidDevice) -or
        $MinimumAndroidDevice.Equals($FullAndroidDevice, [StringComparison]::Ordinal)
    ) {
        throw [ArgumentException]::new(
            'The API-24 and API-26+ Android device serials must be distinct and explicit.'
        )
    }
    foreach ($requiredDirectory in @(
        'RepoRoot', 'RunRoot', 'ShortRunRoot', 'SdkRoot', 'Logs', 'ConsumerResults')) {
        $path = [string] $Context[$requiredDirectory]
        if (
            [string]::IsNullOrWhiteSpace($path) -or
            -not (Test-Path -LiteralPath $path -PathType Container)
        ) {
            throw [ArgumentException]::new(
                "Context.$requiredDirectory must be an existing directory.",
                'Context'
            )
        }
    }
    foreach ($runDirectory in 'SdkRoot', 'Logs', 'ConsumerResults') {
        Assert-ReleasePathBelow -Path $Context[$runDirectory] -Root $Context.RunRoot
    }

    $trxDirectory = Join-Path $Context.ConsumerResults 'trx'
    Assert-ReleasePathBelow -Path $trxDirectory -Root $Context.RunRoot
    [IO.Directory]::CreateDirectory($trxDirectory) | Out-Null
    if (@(Get-ChildItem -LiteralPath $trxDirectory -Force).Count -ne 0) {
        throw [InvalidOperationException]::new(
            'The mandatory test TRX directory must be empty before the matrix starts.'
        )
    }

    $dotnetCliHome = Join-Path $Context.SdkRoot 'dotnet-cli-home'
    $baseEnvironment = New-ReleaseDotnetEnvironment -CliHome $dotnetCliHome
    $baseEnvironment['NUGET_PACKAGES'] = Join-Path $Context.ShortRunRoot `
        'nuget-packages\build-tests'
    foreach ($name in @(
        'XAMLMCP_DESKTOP_TESTS'
        'XAMLMCP_MAUI_DESKTOP_TESTS'
        'XAMLMCP_ANDROID_DEVICE'
        'XAMLMCP_ANDROID_LIVE'
        'XAMLMCP_ANDROID_EXPECT_SCREENSHOT'
        'XAMLMCP_ANDROID_PHYSICAL'
        'XAMLMCP_MAUI_ANDROID_CONSUMER_PACKAGE'
    )) {
        $baseEnvironment[$name] = $null
    }
    $desktopEnvironment = Copy-ReleaseTestEnvironment -Source $baseEnvironment `
        -Overrides @{ XAMLMCP_DESKTOP_TESTS = '1' }
    $mauiWindowsEnvironment = Copy-ReleaseTestEnvironment -Source $baseEnvironment `
        -Overrides @{ XAMLMCP_MAUI_DESKTOP_TESTS = '1' }

    $solution = Join-Path $Context.RepoRoot 'XamlMcp.slnx'
    $sharedTests = Join-Path $Context.RepoRoot 'tests/XamlMcp.Tests/XamlMcp.Tests.csproj'
    $driverTests = Join-Path $Context.RepoRoot `
        'tests/XamlMcp.Driver.Tests/XamlMcp.Driver.Tests.csproj'
    $wpfTests = Join-Path $Context.RepoRoot 'tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj'
    $winUiTests = Join-Path $Context.RepoRoot `
        'tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj'
    $mauiTests = Join-Path $Context.RepoRoot `
        'tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj'
    foreach ($sourcePath in $solution, $sharedTests, $driverTests, $wpfTests, $winUiTests, $mauiTests) {
        $resolvedSourcePath = (Resolve-Path -LiteralPath $sourcePath -ErrorAction Stop).ProviderPath
        Assert-ReleasePathBelow -Path $resolvedSourcePath -Root $Context.RepoRoot
    }

    $buildResult = Invoke-ReleaseProcess -Context $Context -Name 'build-release' `
        -FilePath 'dotnet' -ArgumentList @(
            'build'
            $solution
            '-c'
            'Release'
            '--force'
            "-p:Version=$script:ReleaseTestVersion"
        ) -Environment $baseEnvironment -WorkingDirectory $Context.SdkRoot
    $buildLogPath = Join-Path $Context.RunRoot $buildResult.logPath
    $buildLog = [IO.File]::ReadAllText($buildLogPath)
    if ($buildLog -cmatch '(?im)^\s*(?:.+:\s*)?warning\b') {
        $buildResult.status = 'failed'
        throw [InvalidOperationException]::new(
            'The mandatory Release build emitted a warning.'
        )
    }

    $null = Invoke-ReleaseDotnetTestGate -Context $Context `
        -Name 'shared-avalonia-11.3.18' -ArgumentList @(
            $sharedTests
            '-c'
            'Release'
            '-p:AvaloniaTestVersion=11.3.18'
            '--filter'
            'FullyQualifiedName!~AvaloniaPackageConsumerTests'
        ) -Environment $desktopEnvironment -TrxDirectory $trxDirectory
    $null = Invoke-ReleaseDotnetTestGate -Context $Context `
        -Name 'shared-avalonia-12.1.0' -ArgumentList @(
            $sharedTests
            '-c'
            'Release'
            '-p:AvaloniaTestVersion=12.1.0'
            '--filter'
            'FullyQualifiedName!~AvaloniaPackageConsumerTests'
        ) -Environment $desktopEnvironment -TrxDirectory $trxDirectory
    $null = Invoke-ReleaseDotnetTestGate -Context $Context `
        -Name 'driver-release' -ArgumentList @(
            $driverTests
            '-c'
            'Release'
        ) -Environment $baseEnvironment -TrxDirectory $trxDirectory
    # WPF markup compilation leaves configuration-specific generated entry points in obj.
    # Clear only the Debug graph before switching from the solution-wide Release build.
    $null = Invoke-ReleaseProcess -Context $Context -Name 'wpf-debug-clean' `
        -FilePath 'dotnet' -ArgumentList @(
            'clean'
            $wpfTests
            '-c'
            'Debug'
        ) -Environment $baseEnvironment -WorkingDirectory $Context.SdkRoot
    $null = Invoke-ReleaseDotnetTestGate -Context $Context `
        -Name 'wpf-debug' -ArgumentList @(
            $wpfTests
            '-c'
            'Debug'
            '--filter'
            'FullyQualifiedName!~WpfPackageConsumerTests'
        ) -Environment $desktopEnvironment -TrxDirectory $trxDirectory
    $null = Invoke-ReleaseDotnetTestGate -Context $Context `
        -Name 'wpf-release-contract' -ArgumentList @(
            $wpfTests
            '-c'
            'Release'
            '--filter'
            'ReleaseContract=true'
        ) -Environment $desktopEnvironment -TrxDirectory $trxDirectory
    # Sample-backed tests skip unconditionally in Release; a mandatory gate requires notExecuted=0.
    $winUiDebugOnlyFilter = @(
        'FullyQualifiedName!~WinUiDriverLiveTests'
        # Raw SendInput coverage already runs as a mandatory interactive Debug gate. Repeating
        # the same OS choreography immediately in Release adds foreground flakiness, not coverage.
        'FullyQualifiedName!~LiveWinUiInputTests'
        'FullyQualifiedName!~LiveWinUiSampleTests'
        'FullyQualifiedName!~WinUiSampleAgentDiagnostics'
    ) -join '&'
    $null = Invoke-ReleaseDotnetTestGate -Context $Context `
        -Name 'winui-debug' -ArgumentList @(
            $winUiTests
            '-c'
            'Debug'
            '--filter'
            'FullyQualifiedName!~WinUiPackageConsumerLiveTests'
        ) -Environment $desktopEnvironment -TrxDirectory $trxDirectory
    $null = Invoke-ReleaseDotnetTestGate -Context $Context `
        -Name 'winui-release' -ArgumentList @(
            $winUiTests
            '-c'
            'Release'
            '--filter'
            ('FullyQualifiedName!~WinUiPackageConsumerLiveTests&' + $winUiDebugOnlyFilter)
        ) -Environment $desktopEnvironment -TrxDirectory $trxDirectory
    $null = Invoke-ReleaseDotnetTestGate -Context $Context `
        -Name 'maui-net10' -ArgumentList @(
            $mauiTests
            '-c'
            'Release'
            '-f'
            'net10.0'
            '--filter'
            'FullyQualifiedName!~.Live.'
        ) -Environment $baseEnvironment -TrxDirectory $trxDirectory
    $null = Invoke-ReleaseDotnetTestGate -Context $Context `
        -Name 'maui-windows' -ArgumentList @(
            $mauiTests
            '-c'
            'Release'
            '-f'
            'net10.0-windows10.0.26100.0'
            '--filter'
            'FullyQualifiedName!~LiveMauiWindowsPackageConsumerTests'
        ) -Environment $mauiWindowsEnvironment -TrxDirectory $trxDirectory

    $cleanupFilter = 'FullyQualifiedName=XamlMcp.WinUI.Tests.Attach.WinUiXamlMcpSessionTests.DisposeAsync_Should_Remove_Discovery_Before_Dispatcher_Cleanup_Completes'
    foreach ($iteration in 1..20) {
        $null = Invoke-ReleaseDotnetTestGate -Context $Context `
            -Name ('winui-cleanup-{0:D2}' -f $iteration) -ArgumentList @(
                $winUiTests
                '-c'
                'Release'
                '--filter'
                $cleanupFilter
            ) -Environment $desktopEnvironment -TrxDirectory $trxDirectory
    }

    $androidFilter = @(
        'FullyQualifiedName~LiveMauiAndroidTransportTests'
        'FullyQualifiedName~LiveMauiAndroidCapabilityTests'
        'FullyQualifiedName~LiveMauiAndroidMcpTests'
    ) -join '|'
    $minimumAndroidEnvironment = Copy-ReleaseTestEnvironment -Source $baseEnvironment `
        -Overrides @{
            XAMLMCP_ANDROID_DEVICE = $MinimumAndroidDevice
            XAMLMCP_ANDROID_LIVE = '1'
            XAMLMCP_ANDROID_EXPECT_SCREENSHOT = '0'
        }
    $fullAndroidEnvironment = Copy-ReleaseTestEnvironment -Source $baseEnvironment `
        -Overrides @{
            XAMLMCP_ANDROID_DEVICE = $FullAndroidDevice
            XAMLMCP_ANDROID_LIVE = '1'
            XAMLMCP_ANDROID_EXPECT_SCREENSHOT = '1'
        }
    foreach ($androidGate in @(
        @{
            Name = 'maui-android-api24'
            Environment = $minimumAndroidEnvironment
        }
        @{
            Name = 'maui-android-api26plus'
            Environment = $fullAndroidEnvironment
        }
    )) {
        $null = Invoke-ReleaseDotnetTestGate -Context $Context `
            -Name $androidGate.Name -ArgumentList @(
                $mauiTests
                '-c'
                'Release'
                '-f'
                'net10.0'
                '--filter'
                $androidFilter
            ) -Environment $androidGate.Environment -TrxDirectory $trxDirectory
    }

    $Context.Results.Add([pscustomobject][ordered]@{
        name = 'maui-android-physical'
        status = 'optional'
        disposition = 'out-of-scope'
    })
}
