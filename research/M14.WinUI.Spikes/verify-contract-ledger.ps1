param(
    [string]$LedgerPath = "",
    [switch]$PrintInventory
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
if ([string]::IsNullOrWhiteSpace($LedgerPath)) {
    $LedgerPath = Join-Path $repoRoot "docs/specs/2026-07-19-m14-winui-contract-ledger.md"
}

function Add-AssemblyInventory {
    param(
        [System.Collections.Generic.HashSet[string]]$Inventory,
        [System.Reflection.Assembly]$Assembly,
        [string]$Prefix
    )

    $flags = [System.Reflection.BindingFlags]"Public,Instance,Static,DeclaredOnly"
    foreach ($type in $Assembly.GetExportedTypes() | Sort-Object FullName) {
        if ($type.IsEnum) {
            foreach ($name in [Enum]::GetNames($type)) {
                [void]$Inventory.Add("$Prefix$($type.FullName).$name")
            }
            continue
        }

        foreach ($property in $type.GetProperties($flags)) {
            [void]$Inventory.Add("$Prefix$($type.FullName).$($property.Name)")
        }
        foreach ($field in $type.GetFields($flags)) {
            if ($field.IsLiteral) {
                [void]$Inventory.Add("$Prefix$($type.FullName).$($field.Name)=$($field.GetRawConstantValue())")
            }
        }
        foreach ($method in $type.GetMethods($flags) | Where-Object { -not $_.IsSpecialName }) {
            $parameters = ($method.GetParameters() | ForEach-Object Name) -join ","
            [void]$Inventory.Add("$Prefix$($type.FullName).$($method.Name)($parameters)")
        }
    }
}

$inventory = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)

dotnet build (Join-Path $repoRoot "src/XamlMcp.Protocol/XamlMcp.Protocol.csproj") -c Release --nologo | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "XamlMcp.Protocol build failed with exit code $LASTEXITCODE; refusing to inspect a stale assembly."
}
dotnet build (Join-Path $repoRoot "src/XamlMcp.Agent.Hosting/XamlMcp.Agent.Hosting.csproj") -c Release --nologo | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "XamlMcp.Agent.Hosting build failed with exit code $LASTEXITCODE; refusing to inspect a stale assembly."
}

$protocol = [System.Reflection.Assembly]::LoadFrom(
    (Join-Path $repoRoot "src/XamlMcp.Protocol/bin/Release/net8.0/XamlMcp.Protocol.dll"))
$hosting = [System.Reflection.Assembly]::LoadFrom(
    (Join-Path $repoRoot "src/XamlMcp.Agent.Hosting/bin/Release/net8.0/XamlMcp.Agent.Hosting.dll"))
Add-AssemblyInventory $inventory $protocol "protocol:"
Add-AssemblyInventory $inventory $hosting "hosting:"

$endpointSources = @(
    (Join-Path $repoRoot "src/XamlMcp.Avalonia/InspectorService.cs"),
    (Join-Path $repoRoot "src/XamlMcp.Wpf/WpfInspectorEndpoint.cs"),
    (Join-Path $repoRoot "src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs")
)
$rpcNames = @(
    'getTree', 'search', 'getAncestors', 'getProps', 'setProp', 'getStyles', 'getResources',
    'screenshot', 'pseudoClass', 'input', 'invokeAction', 'getAssets', 'openAsset'
)
foreach ($sourcePath in $endpointSources) {
    $source = Get-Content $sourcePath -Raw
    foreach ($match in [regex]::Matches($source, '(?:Enabled|Disabled|new)\("(?<name>[a-z][A-Za-z0-9.\-]+)"')) {
        [void]$inventory.Add("capability:$($match.Groups['name'].Value)")
    }
    foreach ($match in [regex]::Matches($source, 'tools\["(?<name>[a-z][A-Za-z0-9.\-]+)"\]')) {
        [void]$inventory.Add("capability:$($match.Groups['name'].Value)")
    }
    foreach ($match in [regex]::Matches($source, '\["(?<name>[a-z][A-Za-z0-9]*)"\]\s*=')) {
        $name = $match.Groups['name'].Value
        if ($rpcNames -contains $name) {
            [void]$inventory.Add("rpc:$name")
        }
    }
}
[void]$inventory.Add("rpc:authenticate")
[void]$inventory.Add("rpc:getCapabilities")

$toolFiles = Get-ChildItem (Join-Path $repoRoot "src/XamlMcp.Server/Tools") -Filter "*.cs"
foreach ($toolFile in $toolFiles) {
    $source = Get-Content $toolFile.FullName -Raw
    $pattern = '(?s)\[McpServerTool\(Name\s*=\s*"(?<tool>[^"]+)"\)\].*?public\s+(?:async\s+)?[\w<>,.?\[\]]+\s+\w+\s*\((?<params>.*?)\)\s*(?:=>|\{)'
    foreach ($match in [regex]::Matches($source, $pattern)) {
        $tool = $match.Groups['tool'].Value
        [void]$inventory.Add("mcp:$tool")
        $parameters = [regex]::Replace($match.Groups['params'].Value, '(?s)\[Description\(".*?"\)\]\s*', '')
        foreach ($part in $parameters -split ',') {
            $parameter = [regex]::Match($part.Trim(), '(?<name>[A-Za-z_]\w*)\s*(?:=.*)?$')
            if ($parameter.Success -and $parameter.Groups['name'].Value -ne 'cancellationToken') {
                [void]$inventory.Add("mcp:$tool.$($parameter.Groups['name'].Value)")
            }
        }
    }
}

# These source families target net10.0 while this PowerShell host may run on net8. Hashing the
# public contract files makes any Driver or tool-description change fail this gate for re-review.
$hashedFiles = @(
    "src/XamlMcp.Avalonia/InspectorService.cs",
    "src/XamlMcp.Wpf/WpfInspectorEndpoint.cs",
    "src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs",
    "src/XamlMcp.Driver.Contracts/IDriverHost.cs",
    "src/XamlMcp.Driver.Contracts/DriverResults.cs",
    "src/XamlMcp.Driver.Contracts/DriverException.cs",
    "src/XamlMcp.Server/Tools/AppTools.cs",
    "src/XamlMcp.Server/Tools/InspectionTools.cs",
    "src/XamlMcp.Server/Tools/InteractionTools.cs",
    "src/XamlMcp.Server/Tools/DriverTools.cs"
)
foreach ($relativePath in $hashedFiles) {
    $sourceText = [IO.File]::ReadAllText((Join-Path $repoRoot $relativePath))
    $normalizedText = $sourceText.Replace("`r`n", "`n").Replace("`r", "`n")
    $sourceBytes = [Text.UTF8Encoding]::new($false).GetBytes($normalizedText)
    $hash = [Convert]::ToHexString(
        [Security.Cryptography.SHA256]::HashData($sourceBytes)).ToLowerInvariant()
    [void]$inventory.Add("source:$relativePath=$hash")
}

$lines = $inventory | Sort-Object
$bytes = [Text.Encoding]::UTF8.GetBytes(($lines -join "`n"))
$sha = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()

if ($PrintInventory) {
    $lines
    "contract-inventory-sha256: $sha"
    exit 0
}

$ledger = Get-Content $LedgerPath -Raw
$expected = [regex]::Match($ledger, 'contract-inventory-sha256:\s*(?<sha>[0-9a-f]{64})')
if (-not $expected.Success) {
    Write-Error "Ledger has no contract-inventory-sha256 marker."
}
if ($expected.Groups['sha'].Value -ne $sha) {
    Write-Error "Shipping contract inventory changed. Expected $($expected.Groups['sha'].Value), actual $sha. Run this script with -PrintInventory and reconcile every changed member with the ledger."
}

"Contract ledger inventory matched $sha ($($lines.Count) generated entries)."
