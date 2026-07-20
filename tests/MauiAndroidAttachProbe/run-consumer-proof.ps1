[CmdletBinding()]
param(
    [switch]$SkipWindows
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$artifactRoot = Join-Path $repoRoot 'artifacts\m19-package'
$workParent = Join-Path ([IO.Path]::GetTempPath()) 'xamlmcp-m19'
$runRoot = Join-Path $workParent ([Guid]::NewGuid().ToString('N'))
$feed = Join-Path $runRoot 'feed'
$packages = Join-Path $runRoot 'packages'
$windowsPublish = Join-Path $runRoot 'windows-publish'
$version = '0.19.0-consumer.' + [DateTimeOffset]::UtcNow.ToString('yyyyMMddHHmmss')
$packageId = 'dev.xamlmcp.mauiandroidattachprobe'
$succeeded = $false

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

function Resolve-Adb {
    $candidates = @()
    if ($env:ANDROID_SDK_ROOT) {
        $candidates += Join-Path $env:ANDROID_SDK_ROOT 'platform-tools\adb.exe'
    }
    if ($env:ANDROID_HOME) {
        $candidates += Join-Path $env:ANDROID_HOME 'platform-tools\adb.exe'
    }
    $localAppData = [Environment]::GetFolderPath('LocalApplicationData')
    if ($localAppData) {
        $candidates += Join-Path $localAppData 'Android\Sdk\platform-tools\adb.exe'
    }

    $adb = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $adb) { throw 'ADB was not found.' }
    return $adb
}

function Invoke-Adb {
    & $script:adb @args
    if ($LASTEXITCODE -ne 0) {
        throw "adb $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

try {
    New-Item -ItemType Directory -Path $artifactRoot, $feed, $packages, $windowsPublish -Force |
        Out-Null

    foreach ($project in @(
        'XamlMcp.Protocol',
        'XamlMcp.Agent.Hosting',
        'XamlMcp.Windows.Input',
        'XamlMcp.Maui')) {
        Invoke-DotNet pack (Join-Path $repoRoot "src\$project\$project.csproj") `
            -c Release -o $feed "-p:Version=$version"
    }

    $mauiPackage = Get-Item -LiteralPath (Join-Path $feed "XamlMcp.Maui.$version.nupkg")
    Copy-Item -LiteralPath $mauiPackage.FullName -Destination $artifactRoot
    $candidate = Get-Item -LiteralPath (Join-Path $artifactRoot $mauiPackage.Name)
    $archive = [IO.Compression.ZipFile]::OpenRead($candidate.FullName)
    try {
        $entries = @($archive.Entries.FullName)
        foreach ($required in @(
            'README.md',
            'lib/net10.0/XamlMcp.Maui.dll',
            'buildTransitive/XamlMcp.Maui.targets')) {
            if ($entries -notcontains $required) { throw "Package entry is missing: $required" }
        }
        foreach ($pattern in @(
            'lib/net10.0-windows*/XamlMcp.Maui.dll',
            'lib/net10.0-android*/XamlMcp.Maui.dll',
            'lib/net10.0-android*/XamlMcp.Maui.aar')) {
            if (-not ($entries | Where-Object { $_ -like $pattern })) {
                throw "Package entry pattern is missing: $pattern"
            }
        }
        $nuspecEntries = @($archive.Entries | Where-Object FullName -Like '*.nuspec')
        if ($nuspecEntries.Count -ne 1) { throw 'Package must contain exactly one nuspec.' }
        $nuspec = $nuspecEntries[0]
        $reader = [IO.StreamReader]::new($nuspec.Open())
        try { $nuspecText = $reader.ReadToEnd() } finally { $reader.Dispose() }
        if ($nuspecText -notmatch [regex]::Escape($version)) {
            throw 'Package metadata does not contain the unique candidate version.'
        }
    }
    finally {
        $archive.Dispose()
    }

    $consumerConfig = Join-Path $runRoot 'NuGet.config'
    $escapedFeed = [Security.SecurityElement]::Escape($feed)
    @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="consumer-feed" value="$escapedFeed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="consumer-feed"><package pattern="XamlMcp.*" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath $consumerConfig -Encoding utf8

    $windowsProject = Join-Path $repoRoot 'tests\MauiWindowsAttachProbe\MauiWindowsAttachProbe.csproj'
    $androidProject = Join-Path $PSScriptRoot 'MauiAndroidAttachProbe.csproj'
    foreach ($project in @($windowsProject, $androidProject)) {
        [xml]$projectXml = Get-Content -LiteralPath $project
        if ($projectXml.SelectNodes('//ProjectReference').Count -ne 0) {
            throw "Fresh consumer contains a ProjectReference: $project"
        }
    }

    if (-not $SkipWindows) {
        Invoke-DotNet restore $windowsProject -r win-x64 --configfile $consumerConfig `
            --packages $packages "-p:XamlMcpPackageVersion=$version"
        Invoke-DotNet publish $windowsProject -c Debug -f net10.0-windows10.0.19041.0 `
            -r win-x64 --self-contained false --no-restore -o $windowsPublish `
            "-p:RestorePackagesPath=$packages" "-p:XamlMcpPackageVersion=$version"
        $windowsExe = Join-Path $windowsPublish 'MauiWindowsAttachProbe.exe'
        if (-not (Test-Path -LiteralPath $windowsExe)) {
            throw 'Windows consumer executable is missing.'
        }

        $priorWindowsExe = $env:XAMLMCP_MAUI_WINDOWS_CONSUMER_EXE
        try {
            $env:XAMLMCP_MAUI_WINDOWS_CONSUMER_EXE = $windowsExe
            Invoke-DotNet test (
                Join-Path $repoRoot 'tests\XamlMcp.Maui.Tests\XamlMcp.Maui.Tests.csproj') `
                -f net10.0 -c Debug --no-restore `
                --filter 'FullyQualifiedName~LiveMauiWindowsPackageConsumerTests'
        }
        finally {
            $env:XAMLMCP_MAUI_WINDOWS_CONSUMER_EXE = $priorWindowsExe
        }
    }

    Invoke-DotNet restore $androidProject --configfile $consumerConfig --packages $packages `
        "-p:XamlMcpPackageVersion=$version"
    $floorOutput = & dotnet build $androidProject -c Debug -f net10.0-android --no-restore `
        "-p:RestorePackagesPath=$packages" "-p:XamlMcpPackageVersion=$version" `
        '-p:SupportedOSPlatformVersion=25.0' 2>&1
    if ($LASTEXITCODE -eq 0) { throw 'The API-25 package consumer unexpectedly built.' }
    $floorText = $floorOutput -join [Environment]::NewLine
    if ($floorText -notmatch 'requires SupportedOSPlatformVersion 26\.0 or later') {
        throw "The API-25 failure did not contain the documented message.`n$floorText"
    }

    Invoke-DotNet build $androidProject -c Debug -f net10.0-android --no-restore `
        "-p:RestorePackagesPath=$packages" "-p:XamlMcpPackageVersion=$version"
    $apk = Join-Path $PSScriptRoot "bin\Debug\net10.0-android\$packageId-Signed.apk"
    if (-not (Test-Path -LiteralPath $apk)) { throw "Android consumer APK is missing: $apk" }
    $apkArchive = [IO.Compression.ZipFile]::OpenRead($apk)
    try {
        if (-not ($apkArchive.Entries.FullName -contains 'assets/xamlmcp/maui-assets.json')) {
            throw 'The Android consumer APK is missing the generated MAUI asset manifest.'
        }
    }
    finally {
        $apkArchive.Dispose()
    }

    $script:adb = Resolve-Adb
    $deviceOutput = & $script:adb devices
    if ($LASTEXITCODE -ne 0) { throw 'ADB device enumeration failed.' }
    $devices = @($deviceOutput | Select-Object -Skip 1 | ForEach-Object {
        $fields = $_ -split '\s+'
        if ($fields.Count -ge 2 -and $fields[1] -eq 'device') { $fields[0] }
    } | Where-Object { $_ })
    $selectedDevices = @(if ($env:XAMLMCP_ANDROID_DEVICE) {
        $devices | Where-Object { $_ -eq $env:XAMLMCP_ANDROID_DEVICE }
    }
    else { $devices })
    if ($selectedDevices.Count -ne 1) {
        throw 'Exactly one matching online Android device is required.'
    }
    $serial = $selectedDevices[0]
    Invoke-Adb -s $serial install --no-incremental -r -t $apk
    Invoke-Adb -s $serial shell pm clear $packageId

    $priorLive = $env:XAMLMCP_ANDROID_LIVE
    $priorDevice = $env:XAMLMCP_ANDROID_DEVICE
    $priorPackage = $env:XAMLMCP_MAUI_ANDROID_CONSUMER_PACKAGE
    try {
        $env:XAMLMCP_ANDROID_LIVE = '1'
        $env:XAMLMCP_ANDROID_DEVICE = $serial
        $env:XAMLMCP_MAUI_ANDROID_CONSUMER_PACKAGE = $packageId
        Invoke-DotNet test (Join-Path $repoRoot 'tests\XamlMcp.Maui.Tests\XamlMcp.Maui.Tests.csproj') `
            -f net10.0 -c Debug --no-restore `
            --filter 'FullyQualifiedName~LiveMauiAndroidPackageConsumerTests'
    }
    finally {
        $env:XAMLMCP_ANDROID_LIVE = $priorLive
        $env:XAMLMCP_ANDROID_DEVICE = $priorDevice
        $env:XAMLMCP_MAUI_ANDROID_CONSUMER_PACKAGE = $priorPackage
    }

    $hash = (Get-FileHash -LiteralPath $candidate.FullName -Algorithm SHA256).Hash
    [ordered]@{
        version = $version
        package = $candidate.Name
        sha256 = $hash
        windowsConsumer = if ($SkipWindows) { 'not-run' } else { 'passed' }
        androidConsumer = 'passed'
        androidApi25 = 'rejected'
        androidApi26 = 'passed'
        device = $serial
    } | ConvertTo-Json | Set-Content -LiteralPath (
        Join-Path $artifactRoot "consumer-proof-$version.json") -Encoding utf8

    $succeeded = $true
    Write-Host "MAUI Windows/Android clean-package consumer proof passed with $version ($hash)."
}
finally {
    if ($succeeded -and (Test-Path -LiteralPath $runRoot)) {
        $resolvedRun = (Resolve-Path -LiteralPath $runRoot).Path
        $resolvedParent = (Resolve-Path -LiteralPath $workParent).Path
        if (-not $resolvedRun.StartsWith(
                $resolvedParent + [IO.Path]::DirectorySeparatorChar,
                [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to clean unexpected consumer path: $resolvedRun"
        }
        Remove-Item -LiteralPath $resolvedRun -Recurse -Force
    }
    elseif (-not $succeeded) {
        Write-Warning "Consumer artifacts retained for debugging: $runRoot"
    }
}
