[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$artifactParent = Join-Path $repoRoot 'artifacts\m19\windows-consumer'
$runRoot = Join-Path $artifactParent ([Guid]::NewGuid().ToString('N'))
$feed = Join-Path $runRoot 'feed'
$packages = Join-Path $runRoot 'packages'
$publish = Join-Path $runRoot 'publish'
$version = '0.19.0-consumer.' + [DateTimeOffset]::UtcNow.ToString('yyyyMMddHHmmss')
$succeeded = $false

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

try {
    New-Item -ItemType Directory -Path $feed, $packages, $publish -Force | Out-Null

    foreach ($project in @('XamlMcp.Protocol', 'XamlMcp.Agent.Hosting', 'XamlMcp.Maui')) {
        Invoke-DotNet pack (Join-Path $repoRoot "src\$project\$project.csproj") `
            -c Release -o $feed "-p:Version=$version"
    }

    $probeProject = Join-Path $PSScriptRoot 'MauiWindowsAttachProbe.csproj'
    [xml]$probeXml = Get-Content -LiteralPath $probeProject
    if ($probeXml.SelectNodes('//ProjectReference').Count -ne 0) {
        throw 'The clean MAUI consumer must not contain ProjectReference items.'
    }

    $mauiPackages = @(Get-ChildItem -LiteralPath $feed -Filter "XamlMcp.Maui.$version.nupkg")
    if ($mauiPackages.Count -ne 1) { throw 'Exactly one MAUI package was not produced.' }
    $mauiPackage = $mauiPackages[0]
    $archive = [IO.Compression.ZipFile]::OpenRead($mauiPackage.FullName)
    try {
        $entries = @($archive.Entries.FullName)
        foreach ($required in @(
            'lib/net10.0/XamlMcp.Maui.dll',
            'buildTransitive/XamlMcp.Maui.targets')) {
            if ($entries -notcontains $required) { throw "Package entry is missing: $required" }
        }
        if (-not ($entries | Where-Object {
                    $_ -like 'lib/net10.0-windows*/XamlMcp.Maui.dll' })) {
            throw 'The package contains no Windows XamlMcp.Maui assembly.'
        }
        if (-not ($entries | Where-Object {
                    $_ -like 'lib/net10.0-android*/XamlMcp.Maui.dll' })) {
            throw 'The package contains no Android XamlMcp.Maui assembly.'
        }
        if (-not ($entries | Where-Object {
                    $_ -like 'lib/net10.0-android*/XamlMcp.Maui.aar' })) {
            throw 'The package contains no Android XamlMcp.Maui archive.'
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

    Invoke-DotNet restore $probeProject -r win-x64 --configfile $consumerConfig `
        --packages $packages "-p:XamlMcpPackageVersion=$version"
    Invoke-DotNet publish $probeProject -c Debug -f net10.0-windows10.0.19041.0 `
        -r win-x64 --self-contained false --no-restore -o $publish `
        "-p:RestorePackagesPath=$packages" "-p:XamlMcpPackageVersion=$version"

    $exe = Join-Path $publish 'MauiWindowsAttachProbe.exe'
    if (-not (Test-Path -LiteralPath $exe)) { throw "Missing consumer executable: $exe" }
    if (-not (Test-Path -LiteralPath (Join-Path $publish 'xamlmcp\maui-assets.json'))) {
        throw 'The package build-transitive asset manifest was not published.'
    }

    $priorConsumerExe = $env:XAMLMCP_MAUI_WINDOWS_CONSUMER_EXE
    try {
        $env:XAMLMCP_MAUI_WINDOWS_CONSUMER_EXE = $exe
        Invoke-DotNet test (Join-Path $repoRoot 'tests\XamlMcp.Maui.Tests\XamlMcp.Maui.Tests.csproj') `
            -f net10.0 -c Debug --filter 'FullyQualifiedName~LiveMauiWindowsPackageConsumerTests'
    }
    finally {
        $env:XAMLMCP_MAUI_WINDOWS_CONSUMER_EXE = $priorConsumerExe
    }

    $succeeded = $true
    Write-Host "MAUI Windows clean-package consumer proof passed with $version."
}
finally {
    if ($succeeded -and (Test-Path -LiteralPath $artifactParent)) {
        $resolvedParent = (Resolve-Path -LiteralPath $artifactParent).Path
        foreach ($directory in Get-ChildItem -LiteralPath $resolvedParent -Directory) {
            $resolvedRun = (Resolve-Path -LiteralPath $directory.FullName).Path
            if (-not $resolvedRun.StartsWith(
                    $resolvedParent + [IO.Path]::DirectorySeparatorChar,
                    [StringComparison]::OrdinalIgnoreCase)) {
                throw "Refusing to clean unexpected consumer path: $resolvedRun"
            }
            Remove-Item -LiteralPath $resolvedRun -Recurse -Force
        }
    }
    elseif (-not $succeeded) {
        Write-Warning "Consumer artifacts retained for debugging: $runRoot"
    }
}
