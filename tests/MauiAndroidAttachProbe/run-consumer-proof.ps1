[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PackageFeed,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')][string]$PackageVersion,
    [Parameter(Mandatory)][string]$RunDirectory,
    [Parameter(Mandatory)][string]$DeviceSerial,
    [Parameter(Mandatory)][ValidateRange(24, 99)][int]$ExpectedApiLevel,
    [Parameter(Mandatory)][bool]$ExpectScreenshot
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).ProviderPath
$feed = (Resolve-Path -LiteralPath $PackageFeed -ErrorAction Stop).ProviderPath
New-Item -ItemType Directory -Path $RunDirectory -Force | Out-Null
$runRoot = (Resolve-Path -LiteralPath $RunDirectory).ProviderPath
$name = if ($ExpectedApiLevel -eq 24) { 'maui-android-api24' } else { 'maui-android-api26plus' }
$consumerRoot = Join-Path $runRoot $name
$packages = Join-Path (Join-Path (Split-Path $runRoot -Parent) 'nuget-packages') $name
$build = Join-Path $consumerRoot 'build'
$results = Join-Path $consumerRoot 'test-results'
$config = Join-Path $consumerRoot 'NuGet.Config'
$packageId = 'dev.xamlmcp.mauiandroidattachprobe'
Import-Module (Join-Path $repoRoot 'eng\release\Release.Common.psm1') -Force

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

function Resolve-Adb {
    $executable = if ($IsWindows) { 'adb.exe' } else { 'adb' }
    $candidates = @()
    foreach ($root in $env:ANDROID_SDK_ROOT, $env:ANDROID_HOME) {
        if ($root) { $candidates += Join-Path $root "platform-tools/$executable" }
    }
    $localData = [Environment]::GetFolderPath('LocalApplicationData')
    if ($localData) {
        $candidates += Join-Path $localData "Android/Sdk/platform-tools/$executable"
    }
    if ($IsWindows) {
        $candidates += 'C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe'
        $candidates += 'C:\Program Files\Android\android-sdk\platform-tools\adb.exe'
    }
    $command = Get-Command $executable -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($command) { $candidates += $command.Source }
    $resolved = $candidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
        Select-Object -First 1
    if (-not $resolved) { throw 'ADB was not found.' }
    return (Resolve-Path -LiteralPath $resolved).ProviderPath
}

function Invoke-Adb {
    & $script:adb @args
    if ($LASTEXITCODE -ne 0) {
        throw "adb $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

function Read-Adb {
    $output = & $script:adb @args
    if ($LASTEXITCODE -ne 0) {
        throw "adb $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
    return ($output -join [Environment]::NewLine).Trim()
}

function Assert-LocalPackageSources {
    $versionPattern = [regex]::Escape($PackageVersion)
    $metadataFiles = @(Get-ChildItem -LiteralPath $packages -Recurse -Force -Filter '.nupkg.metadata' |
        Where-Object { $_.FullName -match "[\\/]xamlmcp\.[^\\/]+[\\/]$versionPattern[\\/]" })
    if ($metadataFiles.Count -eq 0) { throw 'No restored XamlMcp package metadata was found.' }
    foreach ($metadataFile in $metadataFiles) {
        $source = [string](Get-Content -Raw $metadataFile.FullName | ConvertFrom-Json).source
        if ([Uri]::IsWellFormedUriString($source, [UriKind]::Absolute) -and
            ([Uri]$source).IsFile) { $source = ([Uri]$source).LocalPath }
        if ([IO.Path]::GetFullPath($source).TrimEnd('\', '/') -cne $feed.TrimEnd('\', '/')) {
            throw "Package metadata source is not the current local feed: $($metadataFile.FullName)"
        }
    }
}

New-Item -ItemType Directory -Path $consumerRoot, $packages, $build, $results -Force |
    Out-Null
$escapedFeed = [Security.SecurityElement]::Escape($feed)
@"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="current-local-feed" value="$escapedFeed" />
    <add key="nuget.org-third-party" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="current-local-feed"><package pattern="XamlMcp.*" /></packageSource>
    <packageSource key="nuget.org-third-party"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath $config -Encoding utf8

$probe = Join-Path $PSScriptRoot 'MauiAndroidAttachProbe.csproj'
$tests = Join-Path $repoRoot 'tests\XamlMcp.Maui.Tests\XamlMcp.Maui.Tests.csproj'
[xml]$probeXml = Get-Content -LiteralPath $probe
if (@($probeXml.SelectNodes('//ProjectReference') | Where-Object {
    $_.Include -match '[\\/]src[\\/]XamlMcp\.'
}).Count -ne 0) { throw 'MAUI Android package consumer contains a XamlMcp ProjectReference.' }
$properties = @(
    "-p:XamlMcpPackageVersion=$PackageVersion"
    "-p:RestorePackagesPath=$packages"
)
$testProperties = @(
    "-p:RestorePackagesPath=$packages"
    '-p:XamlMcpMauiTargetFrameworks=net10.0'
    '-p:XamlMcpMauiTestTargetFrameworks=net10.0'
)
$script:adb = Resolve-Adb
if ((Read-Adb -s $DeviceSerial get-state) -cne 'device') {
    throw 'The selected Android device is not online.'
}
if ((Read-Adb -s $DeviceSerial shell getprop ro.kernel.qemu) -cne '1') {
    throw 'The package-consumer Android device must be an emulator.'
}
$actualApi = [int](Read-Adb -s $DeviceSerial shell getprop ro.build.version.sdk)
if (($ExpectedApiLevel -eq 24 -and $actualApi -ne 24) -or
    ($ExpectedApiLevel -ge 26 -and $actualApi -lt 26)) {
    throw "Android API $actualApi does not satisfy the $name lane."
}

$priorNuGetPackages = $env:NUGET_PACKAGES
$prior = @{}
foreach ($variable in @(
    'XAMLMCP_ANDROID_LIVE', 'XAMLMCP_ANDROID_DEVICE', 'XAMLMCP_ANDROID_ADB_PATH',
    'XAMLMCP_ANDROID_EXPECT_SCREENSHOT', 'XAMLMCP_MAUI_ANDROID_CONSUMER_PACKAGE',
    'XAMLMCP_PACKAGE_FEED', 'XAMLMCP_PACKAGE_VERSION',
    'XAMLMCP_PACKAGE_NUGET_CONFIG')) {
    $prior[$variable] = [Environment]::GetEnvironmentVariable($variable)
}
$forwardsBefore = @((Read-Adb forward --list) -split '\r?\n' | Where-Object {
    $_ -and $_.StartsWith("$DeviceSerial ", [StringComparison]::Ordinal)
})
try {
    $env:NUGET_PACKAGES = $packages
    Invoke-DotNet restore $probe --configfile $config --packages $packages @properties
    Assert-LocalPackageSources
    Invoke-DotNet build $probe -c Debug -f net10.0-android --no-restore `
        -o $build @properties
    Invoke-DotNet restore $tests --configfile $config --packages $packages `
        @testProperties
    $apk = @(Get-ChildItem -LiteralPath $build -Recurse -Filter "$packageId-Signed.apk")
    if ($apk.Count -ne 1) { throw 'Exactly one API-24-minimum package consumer APK is required.' }

    # API 24 can leave ADB's streaming install session unsealed indefinitely after
    # transferring the entire APK. Push first so the package manager owns the
    # bounded install operation on every supported emulator API level.
    Invoke-Adb -s $DeviceSerial install --no-streaming --no-incremental -r -t $apk[0].FullName
    Invoke-Adb -s $DeviceSerial shell pm clear $packageId
    $component = (Read-Adb -s $DeviceSerial shell cmd package resolve-activity --brief `
        -c android.intent.category.LAUNCHER $packageId) -split '\r?\n' | Select-Object -Last 1
    Invoke-Adb -s $DeviceSerial shell am start -W -n $component

    $env:XAMLMCP_ANDROID_LIVE = '1'
    $env:XAMLMCP_ANDROID_DEVICE = $DeviceSerial
    $env:XAMLMCP_ANDROID_ADB_PATH = $script:adb
    $env:XAMLMCP_ANDROID_EXPECT_SCREENSHOT = $(if ($ExpectScreenshot) { '1' } else { '0' })
    $env:XAMLMCP_MAUI_ANDROID_CONSUMER_PACKAGE = $packageId
    $env:XAMLMCP_PACKAGE_FEED = $feed
    $env:XAMLMCP_PACKAGE_VERSION = $PackageVersion
    $env:XAMLMCP_PACKAGE_NUGET_CONFIG = $config
    $trx = "$name.trx"
    Invoke-DotNet test $tests -f net10.0 -c Debug --no-restore `
        @testProperties `
        --filter 'FullyQualifiedName~LiveMauiAndroidPackageConsumerTests' `
        --logger "trx;LogFileName=$trx" --results-directory $results
    $gate = [pscustomobject]@{ status = 'passed' }
    $null = Assert-ReleaseTrxGate -Context @{
        RunRoot = $consumerRoot
        ConsumerResults = $results
    } `
        -Result $gate -Path (Join-Path $results $trx)
}
finally {
    try { Invoke-Adb -s $DeviceSerial shell am force-stop $packageId } catch { }
    try { Invoke-Adb -s $DeviceSerial shell pm clear $packageId } catch { }
    foreach ($variable in $prior.Keys) {
        [Environment]::SetEnvironmentVariable($variable, $prior[$variable])
    }
    $env:NUGET_PACKAGES = $priorNuGetPackages
    $forwardsAfter = @((Read-Adb forward --list) -split '\r?\n' | Where-Object {
        $_ -and $_.StartsWith("$DeviceSerial ", [StringComparison]::Ordinal)
    })
    $leakedForwards = @($forwardsAfter | Where-Object { $_ -notin $forwardsBefore })
    if ($leakedForwards.Count -ne 0) {
        throw "The Android package consumer left ADB forwards: $($leakedForwards -join ', ')"
    }
    # API 24's `adb exec-out` reports exit code zero when the remote `cat`
    # fails, turning its "No such file" diagnostic into a false credential.
    & $script:adb -s $DeviceSerial shell run-as $packageId `
        test -s files/xamlmcp/android-agent.json 2>$null
    if ($LASTEXITCODE -eq 0) {
        throw 'The Android package consumer left a private discovery credential.'
    }
}

Write-Host "$name package consumer proof passed with screenshot=$ExpectScreenshot."
