Set-StrictMode -Version Latest

$script:ReleaseEvidenceDepth = 12

function Resolve-ReleaseCanonicalPath {
    param(
        [Parameter(Mandatory)]
        [string] $Path
    )

    $fullPath = [IO.Path]::GetFullPath($Path)
    $pathRoot = [IO.Path]::GetPathRoot($fullPath)
    if ([string]::IsNullOrEmpty($pathRoot)) {
        throw [ArgumentException]::new('Path must have a filesystem root.', 'Path')
    }

    $tail = $fullPath.Substring($pathRoot.Length)
    $separators = [char[]]@([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    $segments = @($tail.Split($separators, [StringSplitOptions]::RemoveEmptyEntries))
    $resolvedPath = [IO.Path]::GetFullPath($pathRoot)

    for ($index = 0; $index -lt $segments.Count; $index++) {
        $candidate = [IO.Path]::Combine($resolvedPath, $segments[$index])
        if (-not (Test-Path -LiteralPath $candidate)) {
            for ($tailIndex = $index; $tailIndex -lt $segments.Count; $tailIndex++) {
                $resolvedPath = [IO.Path]::Combine($resolvedPath, $segments[$tailIndex])
            }
            break
        }

        $item = Get-Item -LiteralPath $candidate -Force -ErrorAction Stop
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            $target = $item.ResolveLinkTarget($true)
            if ($null -eq $target) {
                throw [IOException]::new("Unable to resolve reparse point '$candidate'.")
            }
            $resolvedPath = [IO.Path]::GetFullPath($target.FullName)
        }
        else {
            $resolvedPath = [IO.Path]::GetFullPath($candidate)
        }
    }

    return $resolvedPath
}

function Read-ReleaseInventory {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory, Position = 0)]
        [string] $Path
    )

    $resolvedPath = (Resolve-Path -LiteralPath $Path -ErrorAction Stop).ProviderPath
    return Get-Content -LiteralPath $resolvedPath -Raw -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
}

function Assert-ReleasePathBelow {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $Path,

        [Parameter(Mandatory)]
        [string] $Root
    )

    $resolvedPath = Resolve-ReleaseCanonicalPath -Path $Path
    $resolvedRoot = Resolve-ReleaseCanonicalPath -Path $Root
    $relativePath = [IO.Path]::GetRelativePath($resolvedRoot, $resolvedPath)
    $parentPrefix = '..' + [IO.Path]::DirectorySeparatorChar
    $alternateParentPrefix = '..' + [IO.Path]::AltDirectorySeparatorChar

    if (
        $relativePath -eq '.' -or
        $relativePath -eq '..' -or
        $relativePath.StartsWith($parentPrefix, [StringComparison]::Ordinal) -or
        $relativePath.StartsWith($alternateParentPrefix, [StringComparison]::Ordinal) -or
        [IO.Path]::IsPathRooted($relativePath)
    ) {
        throw [ArgumentException]::new("Path must be strictly below the supplied root.", 'Path')
    }
}

function New-ReleaseRunContext {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $RepoRoot,

        [Parameter(Mandatory)]
        [string] $Version
    )

    if (
        [string]::IsNullOrWhiteSpace($Version) -or
        $Version -in '.', '..' -or
        $Version.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 -or
        $Version.Contains([IO.Path]::DirectorySeparatorChar) -or
        $Version.Contains([IO.Path]::AltDirectorySeparatorChar)
    ) {
        throw [ArgumentException]::new('Version must be a single valid path segment.', 'Version')
    }

    $resolvedRepo = (Resolve-Path -LiteralPath $RepoRoot -ErrorAction Stop).ProviderPath
    if (-not (Test-Path -LiteralPath $resolvedRepo -PathType Container)) {
        throw [ArgumentException]::new('Repository root must be an existing directory.', 'RepoRoot')
    }

    $runId = '{0}-{1}' -f (Get-Date -Format 'yyyyMMdd-HHmmss'), ([guid]::NewGuid().ToString('N').Substring(0, 8))
    $releaseRoot = Join-Path $resolvedRepo 'artifacts/releases'
    $versionRoot = Join-Path $releaseRoot $Version
    $runRoot = Join-Path $versionRoot $runId
    Assert-ReleasePathBelow -Path $runRoot -Root $resolvedRepo

    $paths = @{
        Staging = Join-Path $runRoot 'staging'
        Packages = Join-Path $runRoot 'packages'
        Logs = Join-Path $runRoot 'logs'
        ConsumerResults = Join-Path $runRoot 'consumer-results'
        NuGetPackages = Join-Path $runRoot 'nuget-packages'
        SdkRoot = Join-Path $runRoot 'sdk'
    }

    New-Item -ItemType Directory -Path $runRoot -ErrorAction Stop | Out-Null
    foreach ($path in $paths.Values) {
        Assert-ReleasePathBelow -Path $path -Root $runRoot
        New-Item -ItemType Directory -Path $path -ErrorAction Stop | Out-Null
    }

    return @{
        RepoRoot = $resolvedRepo
        Version = $Version
        RunId = $runId
        RunRoot = $runRoot
        Staging = $paths.Staging
        Packages = $paths.Packages
        Logs = $paths.Logs
        ConsumerResults = $paths.ConsumerResults
        NuGetPackages = $paths.NuGetPackages
        SdkRoot = $paths.SdkRoot
        GitCommit = $null
        SdkVersion = $null
        Results = [Collections.Generic.List[object]]::new()
        Cleanup = [Collections.Generic.Stack[object]]::new()
    }
}

function New-ReleaseSdkPin {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [object] $Inventory
    )

    $repositoryPin = Join-Path $Context.RepoRoot 'global.json'
    if (Test-Path -LiteralPath $repositoryPin) {
        throw [InvalidOperationException]::new('A repository-root global.json is forbidden for the release harness.')
    }

    Assert-ReleasePathBelow -Path $Context.SdkRoot -Root $Context.RunRoot
    $pinPath = Join-Path $Context.SdkRoot 'global.json'
    $pin = [ordered]@{
        sdk = [ordered]@{
            version = [string] $Inventory.sdk.version
            rollForward = [string] $Inventory.sdk.rollForward
            allowPrerelease = [bool] $Inventory.sdk.allowPrerelease
        }
    }

    $json = $pin | ConvertTo-Json -Depth 3
    [IO.File]::WriteAllText($pinPath, $json, [Text.UTF8Encoding]::new($false))

    $parsed = Get-Content -LiteralPath $pinPath -Raw -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
    if (
        $parsed.sdk.version -ne $pin.sdk.version -or
        $parsed.sdk.rollForward -ne $pin.sdk.rollForward -or
        [bool] $parsed.sdk.allowPrerelease -ne $pin.sdk.allowPrerelease
    ) {
        throw [System.IO.InvalidDataException]::new('The run-local SDK pin did not round-trip correctly.')
    }

    $Context.SdkVersion = $parsed.sdk.version
    return $pinPath
}

function Test-ReleaseSensitiveName {
    param(
        [Parameter(Mandatory)]
        [string] $Name
    )

    return $Name -match '^(?i:token|password|secret|api[-_]?key|credential|serial|deviceSerial|port)$'
}

function Find-ReleaseProtectedValueEnd {
    param(
        [Parameter(Mandatory)]
        [string] $Text,

        [Parameter(Mandatory)]
        [int] $StartIndex
    )

    if ($StartIndex -ge $Text.Length) {
        return $StartIndex
    }

    $opening = $Text[$StartIndex]
    if ($opening -eq '"' -or $opening -eq "'") {
        for ($index = $StartIndex + 1; $index -lt $Text.Length; $index++) {
            if ($Text[$index] -eq '\' -and $index + 1 -lt $Text.Length) {
                $index++
                continue
            }
            if (
                $opening -eq "'" -and
                $Text[$index] -eq "'" -and
                $index + 1 -lt $Text.Length -and
                $Text[$index + 1] -eq "'"
            ) {
                $index++
                continue
            }
            if ($Text[$index] -eq $opening) {
                return $index + 1
            }
        }
        return $Text.Length
    }

    if ($opening -eq '{' -or $opening -eq '[') {
        $closing = [Collections.Generic.Stack[char]]::new()
        $quote = [char] 0
        for ($index = $StartIndex; $index -lt $Text.Length; $index++) {
            $current = $Text[$index]
            if ($quote -ne [char] 0) {
                if ($current -eq '\' -and $index + 1 -lt $Text.Length) {
                    $index++
                    continue
                }
                if (
                    $quote -eq "'" -and
                    $current -eq "'" -and
                    $index + 1 -lt $Text.Length -and
                    $Text[$index + 1] -eq "'"
                ) {
                    $index++
                    continue
                }
                if ($current -eq $quote) {
                    $quote = [char] 0
                }
                continue
            }

            if ($current -eq '"' -or $current -eq "'") {
                $quote = $current
                continue
            }
            if ($current -eq '{') {
                $closing.Push('}')
                continue
            }
            if ($current -eq '[') {
                $closing.Push(']')
                continue
            }
            if ($closing.Count -gt 0 -and $current -eq $closing.Peek()) {
                [void] $closing.Pop()
                if ($closing.Count -eq 0) {
                    return $index + 1
                }
            }
        }
        return $Text.Length
    }

    $endIndex = $StartIndex
    while (
        $endIndex -lt $Text.Length -and
        -not [char]::IsWhiteSpace($Text[$endIndex]) -and
        $Text[$endIndex] -notin ',', ';', '}', ']'
    ) {
        $endIndex++
    }
    return $endIndex
}

function Protect-ReleaseAssignments {
    param(
        [Parameter(Mandatory)]
        [string] $Text
    )

    $prefixPattern = [regex]::new(
        '(?i)(?<keyQuote>["'']?)(?<key>\b(?:token|password|secret|api[-_]?key|credential|serial|deviceSerial|port)\b)\k<keyQuote>(?<spacing>\s*)(?<separator>[:=])(?<after>\s*)'
    )
    $builder = [Text.StringBuilder]::new()
    $searchIndex = 0

    while ($searchIndex -lt $Text.Length) {
        $match = $prefixPattern.Match($Text, $searchIndex)
        if (-not $match.Success) {
            [void] $builder.Append($Text, $searchIndex, $Text.Length - $searchIndex)
            break
        }

        [void] $builder.Append($Text, $searchIndex, $match.Index - $searchIndex)
        [void] $builder.Append($match.Value)
        $valueStart = $match.Index + $match.Length
        $valueEnd = Find-ReleaseProtectedValueEnd -Text $Text -StartIndex $valueStart
        $valueQuote = ''
        if ($valueStart -lt $Text.Length -and $Text[$valueStart] -in '"', "'") {
            $valueQuote = [string] $Text[$valueStart]
        }
        elseif (
            $match.Groups['keyQuote'].Value -eq '"' -and
            $match.Groups['separator'].Value -eq ':'
        ) {
            $valueQuote = '"'
        }

        [void] $builder.Append($valueQuote)
        [void] $builder.Append('[REDACTED]')
        [void] $builder.Append($valueQuote)
        $searchIndex = $valueEnd
    }

    if ($Text.Length -eq 0) {
        return ''
    }
    return $builder.ToString()
}

function Protect-ReleaseText {
    [CmdletBinding()]
    param(
        [AllowEmptyString()]
        [AllowNull()]
        [Parameter(Mandatory)]
        [string] $Text
    )

    if ($null -eq $Text -or $Text.Length -eq 0) {
        return [string] $Text
    }

    $protected = Protect-ReleaseAssignments -Text $Text
    $protected = [regex]::Replace($protected, '(?i)\bBearer\s+\S+', 'Bearer [REDACTED]')
    $protected = [regex]::Replace(
        $protected,
        '(?<![\w])(?:[A-Za-z]:(?:\\{1,2})(?:[^\\/:*?"<>|\r\n\s]+(?:\\{1,2}))*[^\\/:*?"<>|\r\n\s]*|(?:/[^/\s]+){2,})',
        '[REDACTED-PATH]'
    )

    return $protected
}

function Test-ReleaseAtomicValue {
    param(
        [Parameter(Mandatory)]
        [object] $Value
    )

    $type = $Value.GetType()
    return (
        $type.IsPrimitive -or
        $type.IsEnum -or
        $Value -is [decimal] -or
        $Value -is [DateTime] -or
        $Value -is [DateTimeOffset] -or
        $Value -is [TimeSpan] -or
        $Value -is [Guid] -or
        $Value -is [DateOnly] -or
        $Value -is [TimeOnly] -or
        $Value -is [Half] -or
        $Value -is [Int128] -or
        $Value -is [UInt128] -or
        $Value -is [System.Numerics.BigInteger]
    )
}

function Protect-ReleaseUri {
    param(
        [Parameter(Mandatory)]
        [Uri] $Uri
    )

    if (-not $Uri.IsAbsoluteUri) {
        return Protect-ReleaseText -Text $Uri.OriginalString
    }

    $builder = [UriBuilder]::new($Uri)
    if (-not [string]::IsNullOrEmpty($Uri.UserInfo)) {
        $builder.UserName = ''
        $builder.Password = ''
    }

    $query = $Uri.Query.TrimStart('?')
    if (-not [string]::IsNullOrEmpty($query)) {
        $protectedPairs = [Collections.Generic.List[string]]::new()
        foreach ($pair in $query.Split('&', [StringSplitOptions]::None)) {
            $separatorIndex = $pair.IndexOf('=')
            $encodedName = if ($separatorIndex -ge 0) {
                $pair.Substring(0, $separatorIndex)
            }
            else {
                $pair
            }
            $encodedValue = if ($separatorIndex -ge 0) {
                $pair.Substring($separatorIndex + 1)
            }
            else {
                ''
            }

            try {
                $decodedName = [Uri]::UnescapeDataString($encodedName.Replace('+', ' '))
            }
            catch {
                $decodedName = $encodedName
            }

            if (Test-ReleaseSensitiveName -Name $decodedName) {
                $protectedPairs.Add(
                    $encodedName + '=' + [Uri]::EscapeDataString('[REDACTED]')
                )
                continue
            }

            $decodedValue = $encodedValue
            try {
                $decodedValue = [Uri]::UnescapeDataString($encodedValue.Replace('+', ' '))
                $protectedValue = Protect-ReleaseText -Text $decodedValue
            }
            catch {
                $protectedValue = Protect-ReleaseText -Text $encodedValue
            }
            if ($protectedValue -cne $decodedValue) {
                $encodedValue = [Uri]::EscapeDataString($protectedValue)
            }
            $protectedPairs.Add(
                $encodedName + $(if ($separatorIndex -ge 0) { '=' + $encodedValue } else { '' })
            )
        }
        $builder.Query = $protectedPairs -join '&'
    }

    if (-not [string]::IsNullOrEmpty($Uri.Fragment)) {
        $builder.Fragment = Protect-ReleaseText -Text $Uri.Fragment.TrimStart('#')
    }
    return $builder.Uri.AbsoluteUri
}

function ConvertTo-ReleaseProtectedValue {
    param(
        [AllowNull()]
        [object] $Value,

        [int] $Depth = 0,

        [Collections.Generic.HashSet[object]] $Ancestors
    )

    if ($null -eq $Value) {
        if ($Depth -gt $script:ReleaseEvidenceDepth) {
            throw [System.IO.InvalidDataException]::new(
                "Release evidence exceeds maximum depth $script:ReleaseEvidenceDepth."
            )
        }
        return $null
    }

    $isComplexReference = (
        -not $Value.GetType().IsValueType -and
        $Value -isnot [string] -and
        $Value -isnot [Uri] -and
        $Value -isnot [Version]
    )
    if ($null -eq $Ancestors) {
        $Ancestors = [Collections.Generic.HashSet[object]]::new(
            [System.Collections.Generic.ReferenceEqualityComparer]::Instance
        )
    }
    $tracked = $false
    if ($isComplexReference) {
        if (-not $Ancestors.Add($Value)) {
            throw [System.IO.InvalidDataException]::new(
                'Release evidence contains a reference cycle.'
            )
        }
        $tracked = $true
    }

    try {
        if ($Depth -gt $script:ReleaseEvidenceDepth) {
            throw [System.IO.InvalidDataException]::new(
                "Release evidence exceeds maximum depth $script:ReleaseEvidenceDepth."
            )
        }
        if ($Value -is [string]) {
            return Protect-ReleaseText -Text $Value
        }
        if ($Value -is [Uri]) {
            return Protect-ReleaseUri -Uri $Value
        }
        if ($Value -is [Version] -or (Test-ReleaseAtomicValue -Value $Value)) {
            return $Value
        }
        if ($Value -is [Collections.IDictionary]) {
            $protectedDictionary = [ordered]@{}
            foreach ($key in $Value.Keys) {
                $name = [string] $key
                $protectedDictionary[$name] = if (Test-ReleaseSensitiveName -Name $name) {
                    '[REDACTED]'
                }
                else {
                    ConvertTo-ReleaseProtectedValue -Value $Value[$key] -Depth ($Depth + 1) `
                        -Ancestors $Ancestors
                }
            }
            return $protectedDictionary
        }
        if ($Value -is [Collections.IEnumerable]) {
            $protectedItems = [Collections.Generic.List[object]]::new()
            foreach ($item in $Value) {
                $protectedItems.Add((
                    ConvertTo-ReleaseProtectedValue -Value $item -Depth ($Depth + 1) `
                        -Ancestors $Ancestors
                ))
            }
            return ,$protectedItems.ToArray()
        }

        $properties = @(
            $Value.PSObject.Properties |
                Where-Object { $_.MemberType -in 'NoteProperty', 'Property', 'AliasProperty' }
        )
        if ($properties.Count -eq 0) {
            return Protect-ReleaseText -Text ([string] $Value)
        }

        $protectedObject = [ordered]@{}
        foreach ($property in $properties) {
            $protectedObject[$property.Name] = if (Test-ReleaseSensitiveName -Name $property.Name) {
                '[REDACTED]'
            }
            else {
                ConvertTo-ReleaseProtectedValue -Value $property.Value -Depth ($Depth + 1) `
                    -Ancestors $Ancestors
            }
        }
        return $protectedObject
    }
    finally {
        if ($tracked) {
            [void] $Ancestors.Remove($Value)
        }
    }
}

function Invoke-ReleaseProcess {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [string] $Name,

        [Parameter(Mandatory)]
        [string] $FilePath,

        [Parameter(Mandatory)]
        [AllowEmptyCollection()]
        [string[]] $ArgumentList,

        [Collections.IDictionary] $Environment,

        [string] $WorkingDirectory,

        [ValidateRange(1, 86400)]
        [int] $TimeoutSeconds = 3600
    )

    Assert-ReleasePathBelow -Path $Context.Logs -Root $Context.RunRoot
    $ordinal = $Context.Results.Count + 1
    $safeName = ($Name -replace '[^A-Za-z0-9._-]+', '-').Trim('-')
    if ([string]::IsNullOrWhiteSpace($safeName)) {
        $safeName = 'gate'
    }

    $logPath = Join-Path $Context.Logs ('{0:D3}-{1}.log' -f $ordinal, $safeName)
    Assert-ReleasePathBelow -Path $logPath -Root $Context.RunRoot
    $relativeLogPath = [IO.Path]::GetRelativePath($Context.RunRoot, $logPath)

    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $FilePath
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.CreateNoWindow = $true
    foreach ($argument in $ArgumentList) {
        [void] $startInfo.ArgumentList.Add([string] $argument)
    }

    if ([string]::IsNullOrWhiteSpace($WorkingDirectory)) {
        $WorkingDirectory = $Context.RepoRoot
    }
    $resolvedWorkingDirectory = (Resolve-Path -LiteralPath $WorkingDirectory -ErrorAction Stop).ProviderPath
    if (-not (Test-Path -LiteralPath $resolvedWorkingDirectory -PathType Container)) {
        throw [ArgumentException]::new('Working directory must be an existing directory.', 'WorkingDirectory')
    }
    $startInfo.WorkingDirectory = $resolvedWorkingDirectory

    if ($null -ne $Environment) {
        foreach ($key in $Environment.Keys) {
            if ($null -eq $Environment[$key]) {
                [void] $startInfo.Environment.Remove([string] $key)
            }
            else {
                $startInfo.Environment[[string] $key] = [string] $Environment[$key]
            }
        }
    }

    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $startInfo
    $stopwatch = [Diagnostics.Stopwatch]::StartNew()
    $standardOutput = ''
    $standardError = ''
    $exitCode = $null
    $failure = $null

    try {
        if (-not $process.Start()) {
            throw [InvalidOperationException]::new("Release gate '$Name' did not start.")
        }
        $stdoutTask = $process.StandardOutput.ReadToEndAsync()
        $stderrTask = $process.StandardError.ReadToEndAsync()
        # An unbounded wait on a hung gate strands the lock, junction, and owned processes with no
        # evidence written; terminate the tree instead so cleanup and reporting still run.
        $timedOut = -not $process.WaitForExit($TimeoutSeconds * 1000)
        if ($timedOut) {
            try { $process.Kill($true) } catch { }
            $null = $process.WaitForExit(30000)
        }
        $exitCode = $process.ExitCode
        $standardOutput = $stdoutTask.GetAwaiter().GetResult()
        $standardError = $stderrTask.GetAwaiter().GetResult()
        if ($timedOut) {
            throw [TimeoutException]::new(
                "Release gate '$Name' exceeded $TimeoutSeconds seconds and was terminated."
            )
        }
    }
    catch {
        $failure = $_.Exception
        $standardError = if ([string]::IsNullOrEmpty($standardError)) {
            $failure.ToString()
        }
        else {
            $standardError + [Environment]::NewLine + $failure.ToString()
        }
    }
    finally {
        $stopwatch.Stop()
        $process.Dispose()
    }

    $logText = @(
        '--- stdout ---'
        $standardOutput
        '--- stderr ---'
        $standardError
    ) -join [Environment]::NewLine
    $protectedLog = Protect-ReleaseText -Text $logText
    [IO.File]::WriteAllText($logPath, $protectedLog, [Text.UTF8Encoding]::new($false))

    $status = if ($null -eq $failure -and $exitCode -eq 0) { 'passed' } else { 'failed' }
    $result = [pscustomobject][ordered]@{
        name = $Name
        status = $status
        exitCode = $exitCode
        durationMs = [long] $stopwatch.ElapsedMilliseconds
        logPath = $relativeLogPath
    }
    $Context.Results.Add($result)

    if ($null -ne $failure) {
        throw $failure
    }
    if ($exitCode -ne 0) {
        throw [InvalidOperationException]::new(
            "Release gate '$Name' exited with code $exitCode. See $relativeLogPath."
        )
    }

    return $result
}

function Assert-ReleaseTrxGate {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [object] $Result,

        [Parameter(Mandatory)]
        [string] $Path
    )

    try {
        if (
            -not $Context.ContainsKey('ConsumerResults') -or
            [string]::IsNullOrWhiteSpace([string] $Context.ConsumerResults)
        ) {
            throw [System.IO.InvalidDataException]::new(
                'TRX validation requires the run consumer-results directory.'
            )
        }

        try {
            Assert-ReleasePathBelow -Path $Path -Root $Context.ConsumerResults
        }
        catch [ArgumentException] {
            throw [System.IO.InvalidDataException]::new(
                'The TRX result must be strictly below the run consumer-results directory.',
                $_.Exception
            )
        }
        if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
            throw [System.IO.InvalidDataException]::new("The TRX result is missing: $Path")
        }

        $resolvedPath = (Resolve-Path -LiteralPath $Path -ErrorAction Stop).ProviderPath
        try {
            Assert-ReleasePathBelow -Path $resolvedPath -Root $Context.ConsumerResults
        }
        catch [ArgumentException] {
            throw [System.IO.InvalidDataException]::new(
                'The resolved TRX result escaped the run consumer-results directory.',
                $_.Exception
            )
        }

        $settings = [Xml.XmlReaderSettings]::new()
        $settings.DtdProcessing = [Xml.DtdProcessing]::Prohibit
        $settings.XmlResolver = $null
        $reader = $null
        try {
            $reader = [Xml.XmlReader]::Create($resolvedPath, $settings)
            $document = [Xml.Linq.XDocument]::Load(
                $reader,
                [Xml.Linq.LoadOptions]::None
            )
        }
        catch {
            throw [System.IO.InvalidDataException]::new(
                'The mandatory test gate did not produce a readable TRX document.',
                $_.Exception
            )
        }
        finally {
            if ($null -ne $reader) {
                $reader.Dispose()
            }
        }

        $trxNamespace = 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'
        $testRunName = [Xml.Linq.XName]::Get('TestRun', $trxNamespace)
        $resultSummaryName = [Xml.Linq.XName]::Get('ResultSummary', $trxNamespace)
        $countersName = [Xml.Linq.XName]::Get('Counters', $trxNamespace)
        if (
            $null -eq $document.Root -or
            -not $document.Root.Name.Equals($testRunName)
        ) {
            throw [System.IO.InvalidDataException]::new(
                'The TRX document root must be TestRun in the official TRX namespace.'
            )
        }

        $resultSummaries = @($document.Descendants($resultSummaryName))
        $directResultSummaries = @($document.Root.Elements($resultSummaryName))
        if (
            $resultSummaries.Count -ne 1 -or
            $directResultSummaries.Count -ne 1
        ) {
            throw [System.IO.InvalidDataException]::new(
                'The TRX TestRun must contain exactly one direct ResultSummary element.'
            )
        }

        $counterElements = @($document.Descendants($countersName))
        $directCounterElements = @($directResultSummaries[0].Elements($countersName))
        if (
            $counterElements.Count -ne 1 -or
            $directCounterElements.Count -ne 1
        ) {
            throw [System.IO.InvalidDataException]::new(
                'The TRX ResultSummary must contain exactly one direct Counters element.'
            )
        }

        $values = [ordered]@{}
        foreach ($name in 'total', 'executed', 'passed', 'failed', 'notExecuted') {
            $attribute = $counterElements[0].Attribute($name)
            $parsed = 0
            if (
                $null -eq $attribute -or
                $attribute.Value -cnotmatch '^[0-9]+$' -or
                -not [int]::TryParse(
                    $attribute.Value,
                    [Globalization.NumberStyles]::None,
                    [Globalization.CultureInfo]::InvariantCulture,
                    [ref] $parsed
                )
            ) {
                throw [System.IO.InvalidDataException]::new(
                    "The TRX counter '$name' must be a non-negative integer."
                )
            }
            $values[$name] = $parsed
        }

        if (
            $values.total -le 0 -or
            $values.executed -ne $values.total -or
            $values.passed -ne $values.total -or
            $values.failed -ne 0 -or
            $values.notExecuted -ne 0
        ) {
            throw [System.IO.InvalidDataException]::new(
                'A mandatory test gate requires a nonempty all-passed TRX result with ' +
                'failed=0 and notExecuted=0.'
            )
        }

        $relativePath = [IO.Path]::GetRelativePath($Context.RunRoot, $resolvedPath)
        $Result | Add-Member -NotePropertyName 'trxPath' -NotePropertyValue $relativePath -Force
        $Result | Add-Member -NotePropertyName 'testCounters' `
            -NotePropertyValue ([pscustomobject] $values) -Force
        return [pscustomobject] $values
    }
    catch {
        if ($null -ne $Result.PSObject.Properties['status']) {
            $Result.status = 'failed'
        }
        if ($_.Exception -is [System.IO.InvalidDataException]) {
            throw
        }
        throw [System.IO.InvalidDataException]::new(
            'The mandatory test gate TRX validation failed.',
            $_.Exception
        )
    }
}

function Register-ReleaseCleanup {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [string] $Name,

        [Parameter(Mandatory)]
        [scriptblock] $Action,

        # Runs after every ordinary cleanup. The repository lock must outlive the actions it
        # guards, and LIFO alone would release it first because it is registered last.
        [switch] $Last
    )

    $registration = [pscustomobject]@{
        Name = $Name
        Action = $Action
    }

    if (-not $Last) {
        $Context.Cleanup.Push($registration)
        return
    }

    if (-not $Context.ContainsKey('FinalCleanup') -or $null -eq $Context.FinalCleanup) {
        $Context.FinalCleanup = [Collections.Generic.Stack[object]]::new()
    }
    $Context.FinalCleanup.Push($registration)
}

function Get-ReleaseOwnershipPath {
    param(
        [Parameter(Mandatory)]
        [string] $RunDirectory
    )

    $resolvedRunDirectory = (Resolve-Path -LiteralPath $RunDirectory -ErrorAction Stop).ProviderPath
    if (-not (Test-Path -LiteralPath $resolvedRunDirectory -PathType Container)) {
        throw [ArgumentException]::new('Run directory must be an existing directory.', 'RunDirectory')
    }

    return Join-Path $resolvedRunDirectory 'ownership.jsonl'
}

function Get-ReleaseIdentityValue {
    param(
        [Parameter(Mandatory)]
        [object] $Identity,

        [Parameter(Mandatory)]
        [string] $Name
    )

    if ($Identity -is [Collections.IDictionary]) {
        if ($Identity.Contains($Name)) {
            return $Identity[$Name]
        }
        return $null
    }

    $property = $Identity.PSObject.Properties[$Name]
    if ($null -eq $property) {
        return $null
    }
    return $property.Value
}

function Register-ReleaseOwnership {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $RunDirectory,

        [Parameter(Mandatory)]
        [ValidateSet('Process', 'AdbForward')]
        [string] $Kind,

        [Parameter(Mandatory)]
        [object] $Identity
    )

    $ownershipPath = Get-ReleaseOwnershipPath -RunDirectory $RunDirectory
    Assert-ReleasePathBelow -Path $ownershipPath -Root $RunDirectory

    $normalizedIdentity = $Identity
    if ($Kind -eq 'Process') {
        $processId = 0
        $suppliedTicks = $null
        if ($Identity -is [ValueType] -or $Identity -is [string]) {
            if (
                -not [int]::TryParse(
                    [string] $Identity,
                    [Globalization.NumberStyles]::None,
                    [Globalization.CultureInfo]::InvariantCulture,
                    [ref] $processId
                ) -or
                $processId -le 0
            ) {
                throw [ArgumentException]::new(
                    'Process identity must contain a positive integer PID.',
                    'Identity'
                )
            }
        }
        else {
            $processIdValue = Get-ReleaseIdentityValue -Identity $Identity -Name 'processId'
            $startTicksValue = Get-ReleaseIdentityValue -Identity $Identity -Name 'startTimeUtcTicks'
            if (
                $null -eq $processIdValue -or
                -not [int]::TryParse(
                    [string] $processIdValue,
                    [Globalization.NumberStyles]::None,
                    [Globalization.CultureInfo]::InvariantCulture,
                    [ref] $processId
                ) -or
                $processId -le 0
            ) {
                throw [ArgumentException]::new(
                    'Process identity object must contain a positive integer processId.',
                    'Identity'
                )
            }

            $parsedTicks = 0L
            if (
                $null -eq $startTicksValue -or
                -not [long]::TryParse(
                    [string] $startTicksValue,
                    [Globalization.NumberStyles]::None,
                    [Globalization.CultureInfo]::InvariantCulture,
                    [ref] $parsedTicks
                ) -or
                $parsedTicks -le 0
            ) {
                throw [ArgumentException]::new(
                    'Process identity object must contain positive startTimeUtcTicks.',
                    'Identity'
                )
            }
            $suppliedTicks = $parsedTicks
        }

        try {
            $process = Get-Process -Id $processId -ErrorAction Stop
            try {
                $actualTicks = $process.StartTime.ToUniversalTime().Ticks
            }
            finally {
                $process.Dispose()
            }
        }
        catch {
            throw [ArgumentException]::new(
                "Process $processId does not have a readable live identity.",
                'Identity',
                $_.Exception
            )
        }
        if ($null -ne $suppliedTicks -and $suppliedTicks -ne $actualTicks) {
            throw [ArgumentException]::new(
                "Process $processId does not match the supplied start identity.",
                'Identity'
            )
        }

        $normalizedIdentity = [ordered]@{
            processId = $processId
            startTimeUtcTicks = $actualTicks
        }
    }

    $record = [ordered]@{
        kind = $Kind
        identity = $normalizedIdentity
    }
    $line = $record | ConvertTo-Json -Depth 8 -Compress
    Add-Content -LiteralPath $ownershipPath -Value $line -Encoding utf8 -ErrorAction Stop
}

function Add-ReleaseFailure {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [Exception] $Exception
    )

    $Context.Results.Add([pscustomobject][ordered]@{
        name = 'release'
        status = 'failed'
        exitCode = $null
        durationMs = 0L
        logPath = $null
        error = Protect-ReleaseText -Text $Exception.Message
    })
}

function Remove-ReleaseOwnedProcess {
    param(
        [Parameter(Mandatory)]
        [object] $Identity
    )

    $processIdValue = Get-ReleaseIdentityValue -Identity $Identity -Name 'processId'
    $startTicksValue = Get-ReleaseIdentityValue -Identity $Identity -Name 'startTimeUtcTicks'
    if ($null -eq $processIdValue -or $null -eq $startTicksValue) {
        throw [System.IO.InvalidDataException]::new('Recorded process ownership identity is incomplete.')
    }
    $processId = [int] $processIdValue
    $registeredTicks = [long] $startTicksValue

    $process = Get-Process -Id $processId -ErrorAction SilentlyContinue
    if ($null -eq $process) {
        return
    }

    try {
        if ($process.StartTime.ToUniversalTime().Ticks -ne $registeredTicks) {
            throw [InvalidOperationException]::new("Process $processId no longer has its registered identity.")
        }

        $process.Kill($true)
    }
    finally {
        $process.Dispose()
    }
}

function Remove-ReleaseOwnedAdbForward {
    param(
        [Parameter(Mandatory)]
        [object] $Identity
    )

    if ($Identity -is [string]) {
        throw [ArgumentException]::new(
            'ADB forward ownership must include deviceSerial and local endpoint.',
            'Identity'
        )
    }

    $deviceSerialProperty = $Identity.PSObject.Properties['deviceSerial']
    $serialProperty = $Identity.PSObject.Properties['serial']
    $localProperty = $Identity.PSObject.Properties['local']
    $portProperty = $Identity.PSObject.Properties['port']
    $deviceSerial = if ($null -ne $deviceSerialProperty) {
        [string] $deviceSerialProperty.Value
    }
    elseif ($null -ne $serialProperty) {
        [string] $serialProperty.Value
    }
    else {
        $null
    }
    $localEndpoint = if ($null -ne $localProperty) {
        [string] $localProperty.Value
    }
    elseif ($null -ne $portProperty) {
        'tcp:{0}' -f $portProperty.Value
    }
    else {
        $null
    }

    if ([string]::IsNullOrWhiteSpace($deviceSerial) -or [string]::IsNullOrWhiteSpace($localEndpoint)) {
        throw [ArgumentException]::new(
            'ADB forward ownership must include deviceSerial and local endpoint.',
            'Identity'
        )
    }

    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = 'adb'
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.CreateNoWindow = $true
    foreach ($argument in @('-s', $deviceSerial, 'forward', '--remove', $localEndpoint)) {
        [void] $startInfo.ArgumentList.Add($argument)
    }

    $process = [Diagnostics.Process]::Start($startInfo)
    try {
        $standardError = $process.StandardError.ReadToEndAsync()
        $standardOutput = $process.StandardOutput.ReadToEndAsync()
        if (-not $process.WaitForExit(60000)) {
            try { $process.Kill($true) } catch { }
            $null = $process.WaitForExit(30000)
            throw [TimeoutException]::new('ADB forward cleanup did not complete within 60 seconds.')
        }
        $exitCode = $process.ExitCode
        [void] $standardOutput.GetAwaiter().GetResult()
        $errorText = $standardError.GetAwaiter().GetResult()
    }
    finally {
        $process.Dispose()
    }

    if ($exitCode -ne 0) {
        throw [InvalidOperationException]::new(
            "ADB forward cleanup failed with exit code $exitCode`: $(Protect-ReleaseText -Text $errorText)"
        )
    }
}

function Stop-ReleaseConsumerProcess {
    [CmdletBinding()]
    param(
        [AllowNull()]
        [Diagnostics.Process] $Process,

        [int] $TimeoutSeconds = 30
    )

    # Ownership cleanup kills, which skips the managed shutdown that removes the discovery
    # credential. Never throws: callers run this from a finally that must not mask its failure.
    if ($null -eq $Process) {
        return
    }

    try {
        if ($Process.HasExited) {
            return
        }
        if ($Process.CloseMainWindow()) {
            $null = $Process.WaitForExit($TimeoutSeconds * 1000)
        }
    }
    catch {
    }
}

function Assert-ReleaseDiscoveryCleared {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $DiscoveryDirectory,

        [Parameter(Mandatory)]
        [string] $Framework,

        [int] $TimeoutSeconds = 10
    )

    # Credential removal completes asynchronously after the process handle reports exit.
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while ($true) {
        $remaining = @(
            Get-ChildItem -LiteralPath $DiscoveryDirectory -Filter '*.json' -ErrorAction SilentlyContinue
        )
        if ($remaining.Count -eq 0) {
            return
        }
        if ([DateTime]::UtcNow -ge $deadline) {
            throw [InvalidOperationException]::new(
                "$Framework package consumer left a discovery credential."
            )
        }
        Start-Sleep -Milliseconds 100
    }
}

function Invoke-ReleaseCleanupStack {
    [CmdletBinding()]
    param(
        [AllowNull()]
        [object] $Stack,

        [Parameter(Mandatory)]
        [object] $Results
    )

    if ($null -eq $Stack) {
        return
    }

    $failedRegistrations = [Collections.Generic.List[object]]::new()
    $registrationCount = $Stack.Count
    for ($registrationIndex = 0; $registrationIndex -lt $registrationCount; $registrationIndex++) {
        $registration = $Stack.Pop()
        try {
            $null = & $registration.Action
            $Results.Add([pscustomobject]@{
                name = $registration.Name
                status = 'passed'
                error = $null
            })
        }
        catch {
            $failedRegistrations.Add($registration)
            $Results.Add([pscustomobject]@{
                name = $registration.Name
                status = 'failed'
                error = Protect-ReleaseText -Text $_.Exception.Message
            })
        }
    }
    for ($failedIndex = $failedRegistrations.Count - 1; $failedIndex -ge 0; $failedIndex--) {
        $Stack.Push($failedRegistrations[$failedIndex])
    }
}

function Invoke-ReleaseCleanup {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context
    )

    $results = [Collections.Generic.List[object]]::new()
    Invoke-ReleaseCleanupStack -Stack $Context.Cleanup -Results $results

    $ownershipPath = Get-ReleaseOwnershipPath -RunDirectory $Context.RunRoot
    if (Test-Path -LiteralPath $ownershipPath) {
        $ownership = @(
            Get-Content -LiteralPath $ownershipPath -ErrorAction Stop |
                Where-Object { -not [string]::IsNullOrWhiteSpace($_) } |
                ForEach-Object { $_ | ConvertFrom-Json -Depth 8 -ErrorAction Stop }
        )
        $remaining = [Collections.Generic.List[object]]::new()

        for ($index = $ownership.Count - 1; $index -ge 0; $index--) {
            $record = $ownership[$index]
            try {
                switch ($record.kind) {
                    'Process' { Remove-ReleaseOwnedProcess -Identity $record.identity }
                    'AdbForward' { Remove-ReleaseOwnedAdbForward -Identity $record.identity }
                    default { throw [System.IO.InvalidDataException]::new("Unknown release ownership kind '$($record.kind)'.") }
                }
                $results.Add([pscustomobject]@{
                    name = "ownership:$($record.kind)"
                    status = 'passed'
                    error = $null
                })
            }
            catch {
                $remaining.Insert(0, $record)
                $results.Add([pscustomobject]@{
                    name = "ownership:$($record.kind)"
                    status = 'failed'
                    error = Protect-ReleaseText -Text $_.Exception.Message
                })
            }
        }

        if ($remaining.Count -eq 0) {
            Remove-Item -LiteralPath $ownershipPath -Force
        }
        else {
            $lines = @($remaining | ForEach-Object { $_ | ConvertTo-Json -Depth 8 -Compress })
            [IO.File]::WriteAllLines($ownershipPath, $lines, [Text.UTF8Encoding]::new($false))
        }
    }

    if ($Context.ContainsKey('FinalCleanup')) {
        Invoke-ReleaseCleanupStack -Stack $Context.FinalCleanup -Results $results
    }

    $priorResults = if ($Context.ContainsKey('CleanupResults')) {
        @($Context.CleanupResults)
    }
    else {
        @()
    }
    $Context.CleanupResults = @($priorResults + $results.ToArray())
    $attemptFailed = $results.Where({ $_.status -eq 'failed' }).Count -gt 0
    $Context.CleanupFailed = (
        ($Context.ContainsKey('CleanupFailed') -and $Context.CleanupFailed -eq $true) -or
        $attemptFailed
    )
    return $results.ToArray()
}

function Write-ReleaseEvidence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [ValidateSet('accepted', 'failed')]
        [string] $Status
    )

    $resultPath = Join-Path $Context.RunRoot 'result.json'
    $summaryPath = Join-Path $Context.RunRoot 'summary.md'
    Assert-ReleasePathBelow -Path $resultPath -Root $Context.RunRoot
    Assert-ReleasePathBelow -Path $summaryPath -Root $Context.RunRoot

    $cleanupResults = if ($Context.ContainsKey('CleanupResults')) { $Context.CleanupResults } else { @() }
    $result = [ordered]@{
        version = $Context.Version
        gitCommit = $Context.GitCommit
        sdkVersion = $Context.SdkVersion
        status = $Status
        preflight = if ($Context.ContainsKey('Preflight')) { $Context.Preflight } else { $null }
        packages = if ($Context.ContainsKey('PackageValidation')) {
            @($Context.PackageValidation)
        }
        else {
            @()
        }
        consumers = if ($Context.ContainsKey('Consumers')) { @($Context.Consumers) } else { @() }
        results = @($Context.Results)
        cleanup = @($cleanupResults)
    }
    $protectedResult = ConvertTo-ReleaseProtectedValue -Value $result
    $json = $protectedResult |
        ConvertTo-Json -Depth $script:ReleaseEvidenceDepth -WarningAction Stop
    [IO.File]::WriteAllText($resultPath, $json, [Text.UTF8Encoding]::new($false))

    $summary = @(
        '# Local preview release'
        ''
        "- Version: $($Context.Version)"
        "- Commit: $($Context.GitCommit)"
        "- SDK: $($Context.SdkVersion)"
        "- Status: $Status"
        "- Gates: $($Context.Results.Count)"
        "- Packages: $(if ($Context.ContainsKey('PackageValidation')) { @($Context.PackageValidation).Count } else { 0 })"
        "- Consumers: $(if ($Context.ContainsKey('Consumers')) { @($Context.Consumers).Count } else { 0 })"
        "- Cleanup actions: $(@($cleanupResults).Count)"
        ''
    ) -join [Environment]::NewLine
    [IO.File]::WriteAllText(
        $summaryPath,
        (Protect-ReleaseText -Text $summary),
        [Text.UTF8Encoding]::new($false)
    )

    return [pscustomobject]@{
        ResultPath = $resultPath
        SummaryPath = $summaryPath
    }
}

function Write-ReleaseChecksums {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [string[]] $PackagePaths
    )

    if ($PackagePaths.Count -ne 8) {
        throw [ArgumentException]::new('Exactly eight package paths are required.', 'PackagePaths')
    }

    $packages = @(
        $PackagePaths |
            ForEach-Object {
                $resolvedPath = (Resolve-Path -LiteralPath $_ -ErrorAction Stop).ProviderPath
                if (-not (Test-Path -LiteralPath $resolvedPath -PathType Leaf)) {
                    throw [ArgumentException]::new("Package path is not a file: $_", 'PackagePaths')
                }
                try {
                    Assert-ReleasePathBelow -Path $resolvedPath -Root $Context.Packages
                }
                catch [ArgumentException] {
                    throw [ArgumentException]::new(
                        'Every package must be strictly below the run package directory.',
                        'PackagePaths',
                        $_.Exception
                    )
                }
                [pscustomobject]@{
                    Name = [IO.Path]::GetFileName($resolvedPath)
                    Path = $resolvedPath
                }
            } |
            Sort-Object -Property Name
    )

    if (@($packages.Name | Sort-Object -Unique).Count -ne 8) {
        throw [ArgumentException]::new('Package filenames must be unique.', 'PackagePaths')
    }

    $lines = @(
        $packages | ForEach-Object {
            $hash = (Get-FileHash -LiteralPath $_.Path -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
            '{0}  {1}' -f $hash, $_.Name
        }
    )
    # checksums.sha256 is the acceptance marker: stage it so a throw mid-write cannot leave a
    # partial file behind, and move it into place only once it is complete.
    $checksumPath = Join-Path $Context.RunRoot 'checksums.sha256'
    $stagedPath = "$checksumPath.staged"
    Assert-ReleasePathBelow -Path $checksumPath -Root $Context.RunRoot
    Assert-ReleasePathBelow -Path $stagedPath -Root $Context.RunRoot
    [IO.File]::WriteAllLines($stagedPath, $lines, [Text.UTF8Encoding]::new($false))
    [IO.File]::Move($stagedPath, $checksumPath, $true)
    return $checksumPath
}

Export-ModuleMember -Function @(
    'Read-ReleaseInventory',
    'New-ReleaseRunContext',
    'New-ReleaseSdkPin',
    'Protect-ReleaseText',
    'Assert-ReleasePathBelow',
    'Invoke-ReleaseProcess',
    'Assert-ReleaseTrxGate',
    'Register-ReleaseCleanup',
    'Register-ReleaseOwnership',
    'Add-ReleaseFailure',
    'Stop-ReleaseConsumerProcess',
    'Assert-ReleaseDiscoveryCleared',
    'Invoke-ReleaseCleanup',
    'Write-ReleaseEvidence',
    'Write-ReleaseChecksums'
)
