[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$artifactParent = Join-Path $repoRoot 'artifacts\m17\consumer'
$runRoot = Join-Path $artifactParent ([Guid]::NewGuid().ToString('N'))
$feed = Join-Path $runRoot 'feed'
$packages = Join-Path $runRoot 'packages'
$publish = Join-Path $runRoot 'publish'
$succeeded = $false

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

try {
    New-Item -ItemType Directory -Path $feed, $packages, $publish -Force | Out-Null

    foreach ($project in @(
            'XamlMcp.Protocol',
            'XamlMcp.Agent.Hosting',
            'XamlMcp.Windows.Input',
            'XamlMcp.WinUI')) {
        Invoke-DotNet pack (Join-Path $repoRoot "src\$project\$project.csproj") `
            -c Release -o $feed '-p:Version=0.1.0-dev'
    }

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

    Invoke-DotNet restore $probeProject -r win-x64 --configfile $consumerConfig --packages $packages
    Invoke-DotNet publish $probeProject -c Release -r win-x64 --self-contained true `
        --no-restore -o $publish "-p:RestorePackagesPath=$packages"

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

    $succeeded = $true
    Write-Host 'WinUI clean-package consumer proof passed (self-contained unpackaged win-x64).'
}
finally {
    if ($succeeded -and (Test-Path -LiteralPath $artifactParent)) {
        $resolvedParent = (Resolve-Path -LiteralPath $artifactParent).Path
        # A passing replacement run supersedes retained failures; keep only failures that have not
        # yet been followed by a successful clean-consumer proof.
        foreach ($directory in Get-ChildItem -LiteralPath $resolvedParent -Directory) {
            $resolvedRun = (Resolve-Path -LiteralPath $directory.FullName).Path
            if (-not $resolvedRun.StartsWith($resolvedParent + [IO.Path]::DirectorySeparatorChar,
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
