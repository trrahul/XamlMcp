Set-StrictMode -Version Latest

$script:ReleasePackageCandidateVersion = '1.0.0-preview.1'
$script:ReleaseRepositoryUrl = 'https://github.com/trrahul/AvaloniaAiInspector'

function ConvertTo-ReleasePackageAssetFramework {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $Framework
    )

    switch -CaseSensitive ($Framework) {
        'net8.0' { return 'net8.0' }
        'net10.0' { return 'net10.0' }
        'net8.0-windows' { return 'net8.0-windows7.0' }
        'net8.0-windows10.0.19041.0' { return 'net8.0-windows10.0.19041' }
        'net10.0-windows10.0.19041.0' { return 'net10.0-windows10.0.19041' }
        'net10.0-android' { return 'net10.0-android36.0' }
        default {
            throw [System.IO.InvalidDataException]::new(
                "Inventory framework '$Framework' has no approved NuGet asset-folder mapping."
            )
        }
    }
}

function Get-ReleaseArchiveEntry {
    param(
        [Parameter(Mandatory)]
        [Collections.Generic.Dictionary[string, System.IO.Compression.ZipArchiveEntry]] $Entries,

        [Parameter(Mandatory)]
        [string] $Name
    )

    $entry = $null
    if (-not $Entries.TryGetValue($Name, [ref] $entry)) {
        throw [System.IO.InvalidDataException]::new(
            "Package archive is missing required entry '$Name'."
        )
    }
    return $entry
}

function Get-ReleaseNuspecChild {
    param(
        [Parameter(Mandatory)]
        [System.Xml.Linq.XElement] $Parent,

        [Parameter(Mandatory)]
        [string] $Name
    )

    $matches = @($Parent.Elements() | Where-Object { $_.Name.LocalName -ceq $Name })
    if ($matches.Count -ne 1) {
        throw [System.IO.InvalidDataException]::new(
            "Package nuspec must contain exactly one '$Name' element."
        )
    }
    return $matches[0]
}

function Get-ReleaseXmlAttributeValue {
    param(
        [Parameter(Mandatory)]
        [System.Xml.Linq.XElement] $Element,

        [Parameter(Mandatory)]
        [string] $Name
    )

    $attribute = $Element.Attribute($Name)
    if ($null -eq $attribute) {
        throw [System.IO.InvalidDataException]::new(
            "Nuspec element '$($Element.Name.LocalName)' is missing attribute '$Name'."
        )
    }
    return $attribute.Value
}

function Read-ReleaseArchiveXml {
    param(
        [Parameter(Mandatory)]
        [System.IO.Compression.ZipArchiveEntry] $Entry
    )

    $settings = [Xml.XmlReaderSettings]::new()
    $settings.DtdProcessing = [Xml.DtdProcessing]::Prohibit
    $settings.XmlResolver = $null
    $stream = $Entry.Open()
    try {
        $reader = [Xml.XmlReader]::Create($stream, $settings)
        try {
            return [System.Xml.Linq.XDocument]::Load(
                $reader,
                [System.Xml.Linq.LoadOptions]::None
            )
        }
        finally {
            $reader.Dispose()
        }
    }
    catch {
        throw [System.IO.InvalidDataException]::new(
            "Package nuspec '$($Entry.FullName)' is not valid safe XML.",
            $_.Exception
        )
    }
    finally {
        $stream.Dispose()
    }
}

function Assert-ReleaseManagedAssemblyEntry {
    param(
        [Parameter(Mandatory)]
        [System.IO.Compression.ZipArchiveEntry] $Entry
    )

    # Entry presence says nothing about entry content: a truncated, corrupt, or stale assembly
    # passes a name check and only fails when a user first invokes the tool it belongs to.
    $buffer = [byte[]]::new($Entry.Length)
    $stream = $Entry.Open()
    try {
        $offset = 0
        while ($offset -lt $buffer.Length) {
            $read = $stream.Read($buffer, $offset, $buffer.Length - $offset)
            if ($read -le 0) {
                break
            }
            $offset += $read
        }
    }
    catch [System.IO.InvalidDataException] {
        throw [System.IO.InvalidDataException]::new(
            "Packaged assembly '$($Entry.FullName)' failed its archive checksum.",
            $_.Exception
        )
    }
    finally {
        $stream.Dispose()
    }
    if ($offset -ne $buffer.Length) {
        throw [System.IO.InvalidDataException]::new(
            "Packaged assembly '$($Entry.FullName)' is truncated."
        )
    }

    $expectedName = [IO.Path]::GetFileNameWithoutExtension($Entry.Name)
    $memory = [IO.MemoryStream]::new($buffer, $false)
    try {
        $peReader = [Reflection.PortableExecutable.PEReader]::new($memory)
        try {
            if (-not $peReader.HasMetadata) {
                throw [System.IO.InvalidDataException]::new(
                    "Packaged assembly '$($Entry.FullName)' has no managed metadata."
                )
            }
            $metadata = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($peReader)
            $assemblyName = $metadata.GetString($metadata.GetAssemblyDefinition().Name)
            if ($assemblyName -cne $expectedName) {
                throw [System.IO.InvalidDataException]::new(
                    "Packaged assembly '$($Entry.FullName)' declares assembly name '$assemblyName'."
                )
            }
        }
        finally {
            $peReader.Dispose()
        }
    }
    catch [BadImageFormatException] {
        throw [System.IO.InvalidDataException]::new(
            "Packaged assembly '$($Entry.FullName)' is not a valid managed assembly.",
            $_.Exception
        )
    }
    finally {
        $memory.Dispose()
    }
}

function Read-ReleaseArchiveJson {
    param(
        [Parameter(Mandatory)]
        [System.IO.Compression.ZipArchiveEntry] $Entry
    )

    $stream = $Entry.Open()
    try {
        $reader = [IO.StreamReader]::new(
            $stream,
            [Text.UTF8Encoding]::new($false, $true),
            $true,
            1024,
            $true
        )
        try {
            $text = $reader.ReadToEnd()
        }
        finally {
            $reader.Dispose()
        }
    }
    finally {
        $stream.Dispose()
    }

    try {
        return $text | ConvertFrom-Json -ErrorAction Stop
    }
    catch {
        throw [System.IO.InvalidDataException]::new(
            "Package JSON '$($Entry.FullName)' is invalid.",
            $_.Exception
        )
    }
}

function Assert-ReleaseNuspecMetadata {
    param(
        [Parameter(Mandatory)]
        [System.Xml.Linq.XElement] $Metadata,

        [Parameter(Mandatory)]
        [object] $Expected,

        [Parameter(Mandatory)]
        [hashtable] $Context
    )

    $packageId = [string] $Expected.id
    $requiredValues = [ordered]@{
        id = $packageId
        version = $script:ReleasePackageCandidateVersion
        authors = 'Rahul TR'
        readme = 'README.md'
    }
    foreach ($name in $requiredValues.Keys) {
        $actual = (Get-ReleaseNuspecChild -Parent $Metadata -Name $name).Value
        if ($actual -cne $requiredValues[$name]) {
            throw [System.IO.InvalidDataException]::new(
                "Package '$packageId' has an invalid $name value."
            )
        }
    }

    $description = (Get-ReleaseNuspecChild -Parent $Metadata -Name 'description').Value
    if ([string]::IsNullOrWhiteSpace($description)) {
        throw [System.IO.InvalidDataException]::new(
            "Package '$packageId' must have a nonempty description."
        )
    }

    $license = Get-ReleaseNuspecChild -Parent $Metadata -Name 'license'
    if (
        $license.Value -cne 'Apache-2.0' -or
        (Get-ReleaseXmlAttributeValue -Element $license -Name 'type') -cne 'expression'
    ) {
        throw [System.IO.InvalidDataException]::new(
            "Package '$packageId' must use the Apache-2.0 license expression."
        )
    }

    $repository = Get-ReleaseNuspecChild -Parent $Metadata -Name 'repository'
    if (
        (Get-ReleaseXmlAttributeValue -Element $repository -Name 'type') -cne 'git' -or
        (Get-ReleaseXmlAttributeValue -Element $repository -Name 'url') -cne
            $script:ReleaseRepositoryUrl -or
        (Get-ReleaseXmlAttributeValue -Element $repository -Name 'commit') -cne
            [string] $Context.GitCommit
    ) {
        throw [System.IO.InvalidDataException]::new(
            "Package '$packageId' has invalid repository provenance."
        )
    }

    $dependencies = @(
        $Metadata.Descendants() | Where-Object { $_.Name.LocalName -ceq 'dependency' }
    )
    # A bare version is a minimum in NuGet range syntax; only the bracketed form is exact.
    $exactCandidateRange = "[$script:ReleasePackageCandidateVersion]"
    foreach ($dependency in $dependencies) {
        $dependencyId = Get-ReleaseXmlAttributeValue -Element $dependency -Name 'id'
        if (
            $dependencyId.StartsWith('XamlMcp.', [StringComparison]::Ordinal) -and
            (Get-ReleaseXmlAttributeValue -Element $dependency -Name 'version') -cne
                $exactCandidateRange
        ) {
            throw [System.IO.InvalidDataException]::new(
                "Internal dependency '$dependencyId' in '$packageId' is not pinned exactly."
            )
        }
    }
}

function Assert-ReleaseServerPackage {
    param(
        [Parameter(Mandatory)]
        [Collections.Generic.Dictionary[string, System.IO.Compression.ZipArchiveEntry]] $Entries,

        [Parameter(Mandatory)]
        [System.Xml.Linq.XElement] $Metadata,

        [Parameter(Mandatory)]
        [hashtable] $Context
    )

    $packageTypes = Get-ReleaseNuspecChild -Parent $Metadata -Name 'packageTypes'
    $packageTypeElements = @($packageTypes.Elements())
    $packageTypeNames = @(
        $packageTypeElements |
            Where-Object { $_.Name.LocalName -ceq 'packageType' } |
            ForEach-Object { Get-ReleaseXmlAttributeValue -Element $_ -Name 'name' }
    )
    if (
        $packageTypeElements.Count -ne 2 -or
        $packageTypeNames.Count -ne 2 -or
        @($packageTypeNames | Sort-Object -Unique).Count -ne 2 -or
        $packageTypeNames -cnotcontains 'DotnetTool' -or
        $packageTypeNames -cnotcontains 'McpServer'
    ) {
        throw [System.IO.InvalidDataException]::new(
            'Server package must declare exactly the direct package types DotnetTool and McpServer.'
        )
    }

    foreach ($entryName in @(
        'tools/net10.0/any/XamlMcp.Server.dll'
        'tools/net10.0/any/XamlMcp.Server.xml'
        'tools/net10.0/any/driver/XamlMcp.Driver.dll'
        'tools/net10.0/any/driver/FlaUI.Core.dll'
        'tools/net10.0/any/driver/FlaUI.UIA3.dll'
        'tools/net10.0/any/driver/Interop.UIAutomationClient.dll'
        'tools/net10.0/any/driver/System.Management.dll'
    )) {
        $entry = Get-ReleaseArchiveEntry -Entries $Entries -Name $entryName
        if ($entryName.EndsWith('.dll', [StringComparison]::Ordinal)) {
            Assert-ReleaseManagedAssemblyEntry -Entry $entry
        }
    }

    $manifestEntry = Get-ReleaseArchiveEntry -Entries $Entries -Name '.mcp/server.json'
    $manifest = Read-ReleaseArchiveJson -Entry $manifestEntry
    $manifestPackages = @($manifest.packages)
    if (
        [string] $manifest.version -cne $script:ReleasePackageCandidateVersion -or
        $manifestPackages.Count -ne 1 -or
        [string] $manifestPackages[0].identifier -cne 'XamlMcp.Server' -or
        [string] $manifestPackages[0].version -cne $script:ReleasePackageCandidateVersion
    ) {
        throw [System.IO.InvalidDataException]::new(
            'Server manifest package and top-level versions must equal the candidate version.'
        )
    }
}

function Assert-ReleasePackageResults {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [object] $Inventory
    )

    $relevantResults = [Collections.Generic.List[object]]::new()
    foreach ($result in @($Context.Results)) {
        $nameProperty = $result.PSObject.Properties['name']
        if (
            $null -ne $nameProperty -and
            ([string] $nameProperty.Value).StartsWith('pack ', [StringComparison]::Ordinal)
        ) {
            $relevantResults.Add($result)
        }
    }
    if ($relevantResults.Count -ne 8) {
        throw [System.IO.InvalidDataException]::new(
            'Package validation requires exactly eight pack results.'
        )
    }

    $usedLogPaths = [Collections.Generic.HashSet[string]]::new(
        [StringComparer]::OrdinalIgnoreCase
    )
    foreach ($package in @($Inventory.packages)) {
        $expectedName = "pack $($package.id)"
        $matches = @(
            $relevantResults | Where-Object {
                [string] $_.PSObject.Properties['name'].Value -ceq $expectedName
            }
        )
        if ($matches.Count -ne 1) {
            throw [System.IO.InvalidDataException]::new(
                "Package validation requires exactly one result named '$expectedName'."
            )
        }

        $result = $matches[0]
        $statusProperty = $result.PSObject.Properties['status']
        $exitCodeProperty = $result.PSObject.Properties['exitCode']
        $logPathProperty = $result.PSObject.Properties['logPath']
        if (
            $null -eq $statusProperty -or
            [string] $statusProperty.Value -cne 'passed' -or
            $null -eq $exitCodeProperty -or
            $null -eq $exitCodeProperty.Value -or
            [int] $exitCodeProperty.Value -ne 0 -or
            $null -eq $logPathProperty -or
            [string]::IsNullOrWhiteSpace([string] $logPathProperty.Value) -or
            [IO.Path]::IsPathRooted([string] $logPathProperty.Value)
        ) {
            throw [System.IO.InvalidDataException]::new(
                "Pack result '$expectedName' is not a successful result with a run-relative log."
            )
        }

        $logPath = Join-Path $Context.RunRoot ([string] $logPathProperty.Value)
        try {
            Assert-ReleasePathBelow -Path $logPath -Root $Context.Logs
            $resolvedLogPath = (
                Resolve-Path -LiteralPath $logPath -ErrorAction Stop
            ).ProviderPath
            if (-not (Test-Path -LiteralPath $resolvedLogPath -PathType Leaf)) {
                throw [System.IO.FileNotFoundException]::new(
                    "Pack log is not a file: $logPath"
                )
            }
            $safeResultName = ($expectedName -replace '[^A-Za-z0-9._-]+', '-').Trim('-')
            $expectedLogPattern = '^[0-9]{3,}-' + [regex]::Escape($safeResultName) + '\.log$'
            if (
                -not $usedLogPaths.Add($resolvedLogPath) -or
                -not [regex]::IsMatch(
                    [IO.Path]::GetFileName($resolvedLogPath),
                    $expectedLogPattern,
                    [Text.RegularExpressions.RegexOptions]::CultureInvariant
                )
            ) {
                throw [System.IO.InvalidDataException]::new(
                    "Pack result '$expectedName' references a duplicate or mismatched log."
                )
            }
            $logText = [IO.File]::ReadAllText($resolvedLogPath)
        }
        catch {
            throw [System.IO.InvalidDataException]::new(
                "Pack result '$expectedName' does not reference a readable contained log.",
                $_.Exception
            )
        }
        if ($logText -cmatch '(?im)^\s*(?:.+:\s*)?warning\b') {
            throw [System.IO.InvalidDataException]::new(
                "Pack result '$expectedName' contains a warning."
            )
        }
    }
}

function Test-ReleasePackageArchive {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $PackagePath,

        [Parameter(Mandatory)]
        [object] $Expected,

        [Parameter(Mandatory)]
        [hashtable] $Context
    )

    if ([string] $Context.Version -cne $script:ReleasePackageCandidateVersion) {
        throw [System.IO.InvalidDataException]::new(
            "Archive validation is restricted to candidate version $script:ReleasePackageCandidateVersion."
        )
    }
    if ([string] $Context.GitCommit -cnotmatch '^[0-9a-f]{40}$') {
        throw [System.IO.InvalidDataException]::new(
            'Archive validation requires the exact lowercase 40-character Git commit.'
        )
    }
    $packageId = [string] $Expected.id
    if ([string]::IsNullOrWhiteSpace($packageId)) {
        throw [System.IO.InvalidDataException]::new('Expected package ID is required.')
    }

    $resolvedPath = (Resolve-Path -LiteralPath $PackagePath -ErrorAction Stop).ProviderPath
    if (-not (Test-Path -LiteralPath $resolvedPath -PathType Leaf)) {
        throw [ArgumentException]::new('Package path must be a file.', 'PackagePath')
    }
    Assert-ReleasePathBelow -Path $resolvedPath -Root $Context.Packages
    $expectedFileName = '{0}.{1}.nupkg' -f $packageId, $script:ReleasePackageCandidateVersion
    if ([IO.Path]::GetFileName($resolvedPath) -cne $expectedFileName) {
        throw [System.IO.InvalidDataException]::new(
            "Package filename must be exactly '$expectedFileName'."
        )
    }

    try {
        $archive = [IO.Compression.ZipFile]::OpenRead($resolvedPath)
    }
    catch {
        throw [System.IO.InvalidDataException]::new(
            "Package '$expectedFileName' is not a readable ZIP archive.",
            $_.Exception
        )
    }

    try {
        $entries = [Collections.Generic.Dictionary[
            string,
            System.IO.Compression.ZipArchiveEntry
        ]]::new([StringComparer]::Ordinal)
        $caseInsensitiveEntryNames = [Collections.Generic.HashSet[string]]::new(
            [StringComparer]::OrdinalIgnoreCase
        )
        foreach ($entry in $archive.Entries) {
            $name = $entry.FullName
            if (
                [string]::IsNullOrWhiteSpace($name) -or
                $name.Contains('\', [StringComparison]::Ordinal) -or
                $name.StartsWith('/', [StringComparison]::Ordinal) -or
                @($name.Split('/') | Where-Object { $_ -in '.', '..' }).Count -ne 0 -or
                -not $caseInsensitiveEntryNames.Add($name) -or
                -not $entries.TryAdd($name, $entry)
            ) {
                throw [System.IO.InvalidDataException]::new(
                    "Package '$expectedFileName' contains an unsafe or duplicate entry name."
                )
            }
        }

        $nuspecEntries = @(
            $archive.Entries |
                Where-Object { $_.FullName.EndsWith('.nuspec', [StringComparison]::OrdinalIgnoreCase) }
        )
        if (
            $nuspecEntries.Count -ne 1 -or
            $nuspecEntries[0].FullName -cne "$packageId.nuspec"
        ) {
            throw [System.IO.InvalidDataException]::new(
                "Package '$packageId' must contain exactly '$packageId.nuspec'."
            )
        }

        $document = Read-ReleaseArchiveXml -Entry $nuspecEntries[0]
        if ($document.Root.Name.LocalName -cne 'package') {
            throw [System.IO.InvalidDataException]::new('Package nuspec root must be package.')
        }
        $metadata = Get-ReleaseNuspecChild -Parent $document.Root -Name 'metadata'
        Assert-ReleaseNuspecMetadata -Metadata $metadata -Expected $Expected -Context $Context
        $null = Get-ReleaseArchiveEntry -Entries $entries -Name 'README.md'

        if ($packageId -ceq 'XamlMcp.Server') {
            if (
                @($Expected.frameworks).Count -ne 1 -or
                [string] $Expected.frameworks[0] -cne 'net10.0'
            ) {
                throw [System.IO.InvalidDataException]::new(
                    'Server inventory must declare exactly net10.0.'
                )
            }
            Assert-ReleaseServerPackage -Entries $entries -Metadata $metadata -Context $Context
        }
        else {
            $frameworks = @($Expected.frameworks)
            if ($frameworks.Count -eq 0) {
                throw [System.IO.InvalidDataException]::new(
                    "Library package '$packageId' has no inventory-declared frameworks."
                )
            }
            foreach ($framework in $frameworks) {
                $tfm = [string] $framework
                if ([string]::IsNullOrWhiteSpace($tfm)) {
                    throw [System.IO.InvalidDataException]::new(
                        "Library package '$packageId' has an empty inventory framework."
                    )
                }
                $assetFramework = ConvertTo-ReleasePackageAssetFramework -Framework $tfm
                $null = Get-ReleaseArchiveEntry -Entries $entries `
                    -Name "lib/$assetFramework/$packageId.dll"
                $null = Get-ReleaseArchiveEntry -Entries $entries `
                    -Name "lib/$assetFramework/$packageId.xml"
            }
            if ($packageId -ceq 'XamlMcp.Maui') {
                foreach ($requiredFramework in @(
                    'net10.0'
                    'net10.0-windows10.0.19041.0'
                    'net10.0-android'
                )) {
                    if (@($frameworks | ForEach-Object { [string] $_ }) -cnotcontains $requiredFramework) {
                        throw [System.IO.InvalidDataException]::new(
                            "MAUI inventory is missing framework '$requiredFramework'."
                        )
                    }
                }
                $null = Get-ReleaseArchiveEntry -Entries $entries `
                    -Name 'buildTransitive/XamlMcp.Maui.targets'
            }
        }
    }
    finally {
        $archive.Dispose()
    }

    $sha256 = (
        Get-FileHash -LiteralPath $resolvedPath -Algorithm SHA256 -ErrorAction Stop
    ).Hash.ToLowerInvariant()
    return [pscustomobject][ordered]@{
        packageId = $packageId
        version = $script:ReleasePackageCandidateVersion
        fileName = $expectedFileName
        sha256 = $sha256
    }
}

function Test-ReleasePackages {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [object] $Inventory,

        [Parameter(Mandatory)]
        [string[]] $PackagePaths
    )

    if (@($PackagePaths).Count -ne 8) {
        throw [ArgumentException]::new('Exactly eight package paths are required.', 'PackagePaths')
    }
    if (
        [string] $Context.Version -cne $script:ReleasePackageCandidateVersion -or
        [string] $Inventory.candidateVersion -cne $script:ReleasePackageCandidateVersion
    ) {
        throw [InvalidOperationException]::new(
            "Package validation is restricted to candidate version $script:ReleasePackageCandidateVersion."
        )
    }

    $packages = @($Inventory.packages)
    if ($packages.Count -ne 8) {
        throw [ArgumentException]::new(
            'The release inventory must contain exactly eight packages.',
            'Inventory'
        )
    }

    $expectedByName = [Collections.Generic.Dictionary[string, object]]::new(
        [StringComparer]::Ordinal
    )
    foreach ($package in $packages) {
        $packageId = [string] $package.id
        $expectedName = '{0}.{1}.nupkg' -f $packageId, $script:ReleasePackageCandidateVersion
        if (
            [string]::IsNullOrWhiteSpace($packageId) -or
            -not $expectedByName.TryAdd($expectedName, $package)
        ) {
            throw [ArgumentException]::new(
                'The inventory must declare eight unique package IDs.',
                'Inventory'
            )
        }
    }

    $resolvedByName = [Collections.Generic.Dictionary[string, string]]::new(
        [StringComparer]::Ordinal
    )
    foreach ($path in $PackagePaths) {
        $resolvedPath = (Resolve-Path -LiteralPath $path -ErrorAction Stop).ProviderPath
        if (-not (Test-Path -LiteralPath $resolvedPath -PathType Leaf)) {
            throw [ArgumentException]::new('Every package path must be a file.', 'PackagePaths')
        }
        Assert-ReleasePathBelow -Path $resolvedPath -Root $Context.Packages
        $fileName = [IO.Path]::GetFileName($resolvedPath)
        if (
            -not $expectedByName.ContainsKey($fileName) -or
            -not $resolvedByName.TryAdd($fileName, $resolvedPath)
        ) {
            throw [ArgumentException]::new(
                'Package paths must match the eight inventory-derived candidate filenames exactly.',
                'PackagePaths'
            )
        }
    }
    if ($resolvedByName.Count -ne 8) {
        throw [ArgumentException]::new(
            'Package paths must contain every inventory package exactly once.',
            'PackagePaths'
        )
    }

    Assert-ReleasePackageResults -Context $Context -Inventory $Inventory

    $results = [Collections.Generic.List[object]]::new()
    foreach ($package in $packages) {
        $expectedName = '{0}.{1}.nupkg' -f (
            [string] $package.id
        ), $script:ReleasePackageCandidateVersion
        $results.Add((
            Test-ReleasePackageArchive -PackagePath $resolvedByName[$expectedName] `
                -Expected $package -Context $Context
        ))
    }
    return $results.ToArray()
}
