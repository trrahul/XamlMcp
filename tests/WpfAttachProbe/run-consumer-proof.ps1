[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PackageFeed,
    [Parameter(Mandatory)][string]$PackageVersion,
    [Parameter(Mandatory)][string]$RunDirectory
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$feed = (Resolve-Path -LiteralPath $PackageFeed).Path
New-Item -ItemType Directory -Path $RunDirectory -Force | Out-Null
$runRoot = (Resolve-Path -LiteralPath $RunDirectory).Path
$packages = Join-Path $runRoot 'nuget-packages\wpf'
$releaseOutput = Join-Path $runRoot 'wpf-release'
$debugOutput = Join-Path $runRoot 'wpf-debug'
$releaseDiscovery = Join-Path $runRoot 'wpf-release-discovery'
$consumerConfig = Join-Path $runRoot 'NuGet.wpf.config'

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

New-Item -ItemType Directory -Path `
    $packages, $releaseOutput, $debugOutput, $releaseDiscovery -Force | Out-Null

$probeProject = Join-Path $PSScriptRoot 'WpfAttachProbe.csproj'
[xml]$probeXml = Get-Content -LiteralPath $probeProject
$projectReferences = @($probeXml.SelectNodes('//ProjectReference'))
if ($projectReferences.Count -ne 1 -or
    $projectReferences[0].ParentNode.Condition -ne
        "'`$(XamlMcpUseProjectReference)' == 'true'") {
    throw 'The WPF source reference must be isolated behind XamlMcpUseProjectReference=true.'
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
    '-p:XamlMcpUseProjectReference=false',
    "-p:XamlMcpPackageVersion=$PackageVersion",
    "-p:RestorePackagesPath=$packages"
)

Invoke-DotNet restore $probeProject --configfile $consumerConfig --packages $packages `
    @consumerProperties
Invoke-DotNet build $probeProject -c Release --no-restore -o $releaseOutput `
    @consumerProperties

$releaseDll = Join-Path $releaseOutput 'WpfAttachProbe.dll'
if (-not (Test-Path -LiteralPath $releaseDll)) {
    throw "Missing WPF Release consumer: $releaseDll"
}

$priorDiscovery = $env:XAML_MCP_DIR
$priorKeepAlive = $env:XAMLMCP_PACKAGE_CONSUMER
try {
    $env:XAML_MCP_DIR = $releaseDiscovery
    $env:XAMLMCP_PACKAGE_CONSUMER = $null
    Invoke-DotNet $releaseDll
}
finally {
    $env:XAML_MCP_DIR = $priorDiscovery
    $env:XAMLMCP_PACKAGE_CONSUMER = $priorKeepAlive
}
if (Get-ChildItem -LiteralPath $releaseDiscovery -Filter '*.json') {
    throw 'The WPF Release consumer emitted a discovery credential.'
}

Invoke-DotNet build $probeProject -c Debug --no-restore -o $debugOutput `
    @consumerProperties
$debugDll = Join-Path $debugOutput 'WpfAttachProbe.dll'
if (-not (Test-Path -LiteralPath $debugDll)) {
    throw "Missing WPF Debug consumer: $debugDll"
}

$testProject = Join-Path $repoRoot 'tests\XamlMcp.Wpf.Tests\XamlMcp.Wpf.Tests.csproj'
Invoke-DotNet restore $testProject --configfile $consumerConfig --packages $packages
$priorConsumerDll = $env:XAMLMCP_WPF_CONSUMER_DLL
try {
    $env:XAMLMCP_WPF_CONSUMER_DLL = $debugDll
    Invoke-DotNet test $testProject -c Debug --no-restore `
        "-p:RestorePackagesPath=$packages" `
        --filter 'FullyQualifiedName~WpfPackageConsumerTests'
}
finally {
    $env:XAMLMCP_WPF_CONSUMER_DLL = $priorConsumerDll
}

Write-Host 'WPF package-only Release omission and Debug functional proofs passed.'
