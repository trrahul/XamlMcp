[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PackageFeed,
    [Parameter(Mandatory)][string]$PackageVersion,
    [Parameter(Mandatory)][string]$AvaloniaVersion,
    [Parameter(Mandatory)][string]$RunDirectory
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$feed = (Resolve-Path -LiteralPath $PackageFeed).Path
New-Item -ItemType Directory -Path $RunDirectory -Force | Out-Null
$runRoot = (Resolve-Path -LiteralPath $RunDirectory).Path
$packages = Join-Path $runRoot 'nuget-packages\avalonia'
$releaseOutput = Join-Path $runRoot 'avalonia-release'
$consumerConfig = Join-Path $runRoot 'NuGet.avalonia.config'

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

New-Item -ItemType Directory -Path $packages, $releaseOutput -Force | Out-Null

$probeProject = Join-Path $PSScriptRoot 'AvaloniaAttachProbe.csproj'
[xml]$probeXml = Get-Content -LiteralPath $probeProject
if ($probeXml.SelectNodes('//ProjectReference').Count -ne 0) {
    throw 'The Avalonia package consumer must not contain ProjectReference items.'
}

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

$consumerProperties = @(
    "-p:XamlMcpPackageVersion=$PackageVersion",
    "-p:AvaloniaVersion=$AvaloniaVersion",
    "-p:RestorePackagesPath=$packages"
)

Invoke-DotNet restore $probeProject --configfile $consumerConfig --packages $packages `
    @consumerProperties
Invoke-DotNet build $probeProject -c Release --no-restore -o $releaseOutput `
    @consumerProperties

$consumerDll = Join-Path $releaseOutput 'AvaloniaAttachProbe.dll'
if (-not (Test-Path -LiteralPath $consumerDll)) {
    throw "Missing Avalonia Release consumer: $consumerDll"
}

$testProject = Join-Path $repoRoot 'tests\XamlMcp.Tests\XamlMcp.Tests.csproj'
Invoke-DotNet restore $testProject --configfile $consumerConfig --packages $packages
$priorAttach = $env:XAML_MCP
$priorConsumerDll = $env:XAMLMCP_AVALONIA_CONSUMER_DLL
try {
    $env:XAML_MCP = '1'
    $env:XAMLMCP_AVALONIA_CONSUMER_DLL = $consumerDll
    Invoke-DotNet test $testProject -c Release --no-restore `
        "-p:RestorePackagesPath=$packages" `
        --filter 'FullyQualifiedName~AvaloniaPackageConsumerTests'
}
finally {
    $env:XAML_MCP = $priorAttach
    $env:XAMLMCP_AVALONIA_CONSUMER_DLL = $priorConsumerDll
}

Write-Host "Avalonia $AvaloniaVersion package-only AppBuilder proof passed."
