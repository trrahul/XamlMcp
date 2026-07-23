[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PackageFeed,
    [Parameter(Mandatory)][ValidatePattern('^1\.0\.0-preview\.1$')][string]$PackageVersion,
    [Parameter(Mandatory)][string]$RunDirectory
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$runRoot = (Resolve-Path -LiteralPath $RunDirectory).Path
$feed = (Resolve-Path -LiteralPath $PackageFeed).Path
$packages = Join-Path $runRoot 'nuget-packages\winui'
$publish = Join-Path $runRoot 'publish'

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

New-Item -ItemType Directory -Path $packages, $publish -Force | Out-Null

$probeProject = Join-Path $PSScriptRoot 'WinUiAttachProbe.csproj'
[xml]$probeXml = Get-Content -LiteralPath $probeProject
if ($probeXml.SelectNodes('//ProjectReference').Count -ne 0) {
    throw 'The clean WinUI consumer must not contain ProjectReference items.'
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

Invoke-DotNet restore $probeProject -r win-x64 --configfile $consumerConfig --packages $packages `
    "-p:XamlMcpPackageVersion=$PackageVersion"
Invoke-DotNet publish $probeProject -c Release -r win-x64 --self-contained true `
    --no-restore -o $publish "-p:RestorePackagesPath=$packages" "-p:XamlMcpPackageVersion=$PackageVersion"

$exe = Join-Path $publish 'WinUiAttachProbe.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "Missing consumer executable: $exe" }
if (-not (Get-ChildItem -LiteralPath $publish -Filter '*.xbf')) {
    throw 'The unpackaged publish contains no compiled XBF resource.'
}
if (-not (Get-ChildItem -LiteralPath $publish -Filter '*.pri')) {
    throw 'The unpackaged publish contains no PRI resource index.'
}

$priorConsumerExe = $env:XAMLMCP_WINUI_CONSUMER_EXE
try {
    $env:XAMLMCP_WINUI_CONSUMER_EXE = $exe
    Invoke-DotNet test (Join-Path $repoRoot 'tests\XamlMcp.WinUI.Tests\XamlMcp.WinUI.Tests.csproj') `
        -c Release --no-restore `
        --filter 'FullyQualifiedName~WinUiPackageConsumerLiveTests'
}
finally {
    $env:XAMLMCP_WINUI_CONSUMER_EXE = $priorConsumerExe
}

Write-Host 'WinUI clean-package consumer proof passed (self-contained unpackaged win-x64).'
