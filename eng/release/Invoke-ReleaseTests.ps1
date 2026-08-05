Set-StrictMode -Version Latest

$script:ReleaseTestVersion = '1.0.0-preview.3'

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
    $solution = Join-Path $Context.RepoRoot 'XamlMcp.slnx'
    $resolvedSolution = (Resolve-Path -LiteralPath $solution -ErrorAction Stop).ProviderPath
    Assert-ReleasePathBelow -Path $resolvedSolution -Root $Context.RepoRoot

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

}
