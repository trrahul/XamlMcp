Set-StrictMode -Version Latest

$script:ReleaseConsumerVersion = '1.0.0-preview.1'
$script:ReleaseConsumerProcessInvoker = $null

function Invoke-ReleaseConsumerProcess {
    param(
        [Parameter(Mandatory)][hashtable]$Context,
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][string]$FilePath,
        [Parameter(Mandatory)][AllowEmptyCollection()][string[]]$ArgumentList,
        [Collections.IDictionary]$Environment,
        [string]$WorkingDirectory
    )

    if ($null -eq $script:ReleaseConsumerProcessInvoker) {
        return Invoke-ReleaseProcess @PSBoundParameters
    }
    return & $script:ReleaseConsumerProcessInvoker @PSBoundParameters
}

function Invoke-ReleaseConsumers {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][hashtable]$Context,
        [Parameter(Mandatory)][string]$MinimumAndroidDevice,
        [Parameter(Mandatory)][string]$FullAndroidDevice
    )

    if ([string]$Context.Version -cne $script:ReleaseConsumerVersion) {
        throw [InvalidOperationException]::new(
            "Release consumers require $script:ReleaseConsumerVersion."
        )
    }
    if ([string]::IsNullOrWhiteSpace($MinimumAndroidDevice) -or
        [string]::IsNullOrWhiteSpace($FullAndroidDevice) -or
        $MinimumAndroidDevice.Equals($FullAndroidDevice, [StringComparison]::Ordinal)) {
        throw [ArgumentException]::new(
            'The API-24 and API-26+ Android device serials must be distinct and explicit.'
        )
    }
    foreach ($requiredDirectory in @(
        'RepoRoot', 'RunRoot', 'Packages', 'Logs', 'ConsumerResults',
        'NuGetPackages', 'SdkRoot')) {
        $path = [string]$Context[$requiredDirectory]
        if ([string]::IsNullOrWhiteSpace($path) -or
            -not (Test-Path -LiteralPath $path -PathType Container)) {
            throw [ArgumentException]::new(
                "Context.$requiredDirectory must be an existing directory.", 'Context'
            )
        }
    }
    foreach ($childDirectory in @(
        $Context.Packages, $Context.Logs, $Context.ConsumerResults,
        $Context.NuGetPackages, $Context.SdkRoot)) {
        Assert-ReleasePathBelow -Path $childDirectory -Root $Context.RunRoot
    }

    $proofScripts = [ordered]@{
        'avalonia-11.3.18' = Join-Path $Context.RepoRoot `
            'tests\AvaloniaAttachProbe\run-consumer-proof.ps1'
        'avalonia-12.1.0' = Join-Path $Context.RepoRoot `
            'tests\AvaloniaAttachProbe\run-consumer-proof.ps1'
        'wpf-debug-release-package' = Join-Path $Context.RepoRoot `
            'tests\WpfAttachProbe\run-consumer-proof.ps1'
        'winui-19041' = Join-Path $Context.RepoRoot `
            'tests\WinUiAttachProbe\run-consumer-proof.ps1'
        'maui-windows' = Join-Path $Context.RepoRoot `
            'tests\MauiWindowsAttachProbe\run-consumer-proof.ps1'
        'maui-android-api24' = Join-Path $Context.RepoRoot `
            'tests\MauiAndroidAttachProbe\run-consumer-proof.ps1'
        'maui-android-api26plus' = Join-Path $Context.RepoRoot `
            'tests\MauiAndroidAttachProbe\run-consumer-proof.ps1'
    }
    foreach ($proofScript in $proofScripts.Values) {
        $resolved = (Resolve-Path -LiteralPath $proofScript -ErrorAction Stop).ProviderPath
        Assert-ReleasePathBelow -Path $resolved -Root $Context.RepoRoot
    }

    $baseArguments = @(
        '-NoProfile'
        '-File'
        $null
        '-PackageFeed'
        [string]$Context.Packages
        '-PackageVersion'
        $script:ReleaseConsumerVersion
        '-RunDirectory'
        [string]$Context.ConsumerResults
    )
    $rowArguments = [ordered]@{
        'avalonia-11.3.18' = @('-AvaloniaVersion', '11.3.18')
        'avalonia-12.1.0' = @('-AvaloniaVersion', '12.1.0')
        'wpf-debug-release-package' = @()
        'winui-19041' = @()
        'maui-windows' = @()
        'maui-android-api24' = @(
            '-DeviceSerial', $MinimumAndroidDevice,
            '-ExpectedApiLevel', '24',
            '-ExpectScreenshot:$false'
        )
        'maui-android-api26plus' = @(
            '-DeviceSerial', $FullAndroidDevice,
            '-ExpectedApiLevel', '26',
            '-ExpectScreenshot:$true'
        )
    }

    $environment = New-ReleaseDotnetEnvironment `
        -CliHome (Join-Path $Context.SdkRoot 'consumer-dotnet-cli-home')
    $resultStart = $Context.Results.Count
    foreach ($name in $proofScripts.Keys) {
        $arguments = @($baseArguments)
        $arguments[2] = $proofScripts[$name]
        $arguments += $rowArguments[$name]
        $null = Invoke-ReleaseConsumerProcess -Context $Context -Name $name `
            -FilePath 'pwsh' -ArgumentList $arguments -Environment $environment `
            -WorkingDirectory $Context.SdkRoot
    }

    $consumerResults = @($Context.Results | Select-Object -Skip $resultStart)
    if ($consumerResults.Count -ne 7 -or
        @($consumerResults | Where-Object { $_.status -cne 'passed' }).Count -ne 0 -or
        ($consumerResults.name -join "`0") -cne ($proofScripts.Keys -join "`0")) {
        throw [InvalidOperationException]::new(
            'The release consumer matrix did not record exactly seven ordered passing results.'
        )
    }

    foreach ($relativeProject in @(
        'tests\AvaloniaAttachProbe\AvaloniaAttachProbe.csproj'
        'tests\WinUiAttachProbe\WinUiAttachProbe.csproj'
        'tests\MauiWindowsAttachProbe\MauiWindowsAttachProbe.csproj'
        'tests\MauiAndroidAttachProbe\MauiAndroidAttachProbe.csproj'
    )) {
        [xml]$project = Get-Content -LiteralPath (Join-Path $Context.RepoRoot $relativeProject)
        if (@($project.SelectNodes('//ProjectReference') | Where-Object {
            $_.Include -match '[\\/]src[\\/]XamlMcp\.'
        }).Count -ne 0) {
            throw [InvalidOperationException]::new(
                "Package consumer contains a XamlMcp ProjectReference: $relativeProject"
            )
        }
    }

    # Task 4 requires the WPF source-build branch to remain. The package proof above evaluates
    # XamlMcpUseProjectReference=false and rejects any resolved XamlMcp ProjectReference.
    [xml]$wpfProject = Get-Content -LiteralPath (
        Join-Path $Context.RepoRoot 'tests\WpfAttachProbe\WpfAttachProbe.csproj')
    $wpfSourceReferences = @($wpfProject.SelectNodes('//ProjectReference') | Where-Object {
        $_.Include -match '[\\/]src[\\/]XamlMcp\.'
    })
    $wpfPackages = @($wpfProject.SelectNodes('//PackageReference') | Where-Object {
        $_.Include -ceq 'XamlMcp.Wpf'
    })
    if ($wpfSourceReferences.Count -ne 1 -or
        $wpfSourceReferences[0].ParentNode.Condition -ne
            "'`$(XamlMcpUseProjectReference)' == 'true'" -or
        $wpfPackages.Count -ne 1 -or
        $wpfPackages[0].ParentNode.Condition -ne
            "'`$(XamlMcpUseProjectReference)' != 'true'") {
        throw [InvalidOperationException]::new(
            'The WPF package/source evaluation branches changed.'
        )
    }

    return $consumerResults
}
