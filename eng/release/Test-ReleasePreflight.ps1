Set-StrictMode -Version Latest

function Assert-ReleaseSdkVersion {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $Version
    )

    $match = [regex]::Match($Version, '^10\.0\.(?<patch>[0-9]{3})$')
    if (-not $match.Success) {
        throw [InvalidOperationException]::new(
            'The release SDK must be a stable 10.0.3xx version.'
        )
    }

    $patch = [int]::Parse(
        $match.Groups['patch'].Value,
        [Globalization.CultureInfo]::InvariantCulture
    )
    if ($patch -lt 301 -or $patch -ge 400) {
        throw [InvalidOperationException]::new(
            'The release SDK must be at least 10.0.301 and earlier than 10.0.400.'
        )
    }
}

function New-ReleaseDotnetEnvironment {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $CliHome
    )

    if ([string]::IsNullOrWhiteSpace($CliHome)) {
        throw [ArgumentException]::new('The dotnet CLI home must be explicit.', 'CliHome')
    }
    return [ordered]@{
        DOTNET_CLI_HOME = $CliHome
        DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
        DOTNET_CLI_TELEMETRY_OPTOUT = 'true'
        DOTNET_NOLOGO = 'true'
        DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    }
}

function Protect-ReleaseAndroidFact {
    [CmdletBinding()]
    param(
        [AllowEmptyString()]
        [Parameter(Mandatory)]
        [string] $Value,

        [Parameter(Mandatory)]
        [string[]] $SensitiveSerials
    )

    $protectedValue = $Value
    foreach ($serial in $SensitiveSerials) {
        if (-not [string]::IsNullOrEmpty($serial)) {
            $protectedValue = $protectedValue.Replace(
                $serial,
                '[REDACTED]',
                [StringComparison]::Ordinal
            )
        }
    }
    return Protect-ReleaseText -Text $protectedValue
}

function Get-ReleaseAndroidFactValue {
    param(
        [Parameter(Mandatory)]
        [object] $Facts,

        [Parameter(Mandatory)]
        [string] $Name
    )

    if ($Facts -is [Collections.IDictionary]) {
        if (-not $Facts.Contains($Name)) {
            throw [InvalidOperationException]::new("Android facts are missing '$Name'.")
        }
        return $Facts[$Name]
    }

    $property = $Facts.PSObject.Properties[$Name]
    if ($null -eq $property) {
        throw [InvalidOperationException]::new("Android facts are missing '$Name'.")
    }
    return $property.Value
}

function Assert-ReleaseAndroidPair {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [object] $Minimum,

        [Parameter(Mandatory)]
        [object] $Full
    )

    $minimumSerial = [string] (Get-ReleaseAndroidFactValue -Facts $Minimum -Name 'Serial')
    $fullSerial = [string] (Get-ReleaseAndroidFactValue -Facts $Full -Name 'Serial')
    if (
        [string]::IsNullOrWhiteSpace($minimumSerial) -or
        [string]::IsNullOrWhiteSpace($fullSerial) -or
        $minimumSerial.Equals($fullSerial, [StringComparison]::Ordinal)
    ) {
        throw [InvalidOperationException]::new(
            'The minimum and full Android lanes must use distinct explicit devices.'
        )
    }

    foreach ($lane in @(
        @{ Name = 'minimum'; Facts = $Minimum },
        @{ Name = 'full'; Facts = $Full }
    )) {
        $state = [string] (Get-ReleaseAndroidFactValue -Facts $lane.Facts -Name 'State')
        $isEmulator = [bool] (Get-ReleaseAndroidFactValue -Facts $lane.Facts -Name 'IsEmulator')
        if ($state -cne 'device') {
            throw [InvalidOperationException]::new(
                "The $($lane.Name) Android device must be online and authorized."
            )
        }
        if (-not $isEmulator) {
            throw [InvalidOperationException]::new(
                "The $($lane.Name) Android device must be an emulator."
            )
        }
    }

    $minimumApi = [int] (Get-ReleaseAndroidFactValue -Facts $Minimum -Name 'Api')
    $fullApi = [int] (Get-ReleaseAndroidFactValue -Facts $Full -Name 'Api')
    if ($minimumApi -ne 24) {
        throw [InvalidOperationException]::new(
            'The minimum Android lane must use exactly API 24.'
        )
    }
    if ($fullApi -lt 26) {
        throw [InvalidOperationException]::new(
            'The full Android lane must use API 26 or later.'
        )
    }
}

function Invoke-ReleasePreflightCommand {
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

        [Parameter(Mandatory)]
        [string] $WorkingDirectory,

        [string[]] $SensitiveValues = @(),

        [Collections.IDictionary] $Environment,

        [bool] $WriteLog = $true,

        [ValidateRange(1, 86400)]
        [int] $TimeoutSeconds = 900
    )

    Assert-ReleasePathBelow -Path $Context.Logs -Root $Context.RunRoot
    $ordinal = $Context.Results.Count + 1
    $safeName = ($Name -replace '[^A-Za-z0-9._-]+', '-').Trim('-')
    if ([string]::IsNullOrWhiteSpace($safeName)) {
        $safeName = 'preflight'
    }
    $logPath = Join-Path $Context.Logs ('{0:D3}-{1}.log' -f $ordinal, $safeName)
    Assert-ReleasePathBelow -Path $logPath -Root $Context.RunRoot

    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $FilePath
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.CreateNoWindow = $true
    $startInfo.WorkingDirectory = (
        Resolve-Path -LiteralPath $WorkingDirectory -ErrorAction Stop
    ).ProviderPath
    foreach ($argument in $ArgumentList) {
        [void] $startInfo.ArgumentList.Add([string] $argument)
    }
    if ($null -ne $Environment) {
        foreach ($name in $Environment.Keys) {
            $startInfo.Environment[[string] $name] = [string] $Environment[$name]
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
            throw [InvalidOperationException]::new("Release preflight '$Name' did not start.")
        }
        $stdoutTask = $process.StandardOutput.ReadToEndAsync()
        $stderrTask = $process.StandardError.ReadToEndAsync()
        # Bounded so a hung probe cannot strand the run before any evidence is written.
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
                "Release preflight '$Name' exceeded $TimeoutSeconds seconds and was terminated."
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

    $relativeLogPath = $null
    if ($WriteLog) {
        $protectedOutput = @(
            '--- stdout ---'
            $standardOutput
            '--- stderr ---'
            $standardError
        ) -join [Environment]::NewLine
        foreach ($sensitiveValue in $SensitiveValues) {
            if (-not [string]::IsNullOrEmpty($sensitiveValue)) {
                $protectedOutput = $protectedOutput.Replace(
                    $sensitiveValue,
                    '[REDACTED]',
                    [StringComparison]::Ordinal
                )
            }
        }
        $protectedOutput = Protect-ReleaseText -Text $protectedOutput
        [IO.File]::WriteAllText(
            $logPath,
            $protectedOutput,
            [Text.UTF8Encoding]::new($false)
        )
        $relativeLogPath = [IO.Path]::GetRelativePath($Context.RunRoot, $logPath)
    }

    $status = if ($null -eq $failure -and $exitCode -eq 0) { 'passed' } else { 'failed' }
    $Context.Results.Add([pscustomobject][ordered]@{
        name = $Name
        status = $status
        exitCode = $exitCode
        durationMs = [long] $stopwatch.ElapsedMilliseconds
        logPath = $relativeLogPath
    })

    if ($null -ne $failure) {
        throw $failure
    }
    if ($exitCode -ne 0) {
        $diagnostic = if ($WriteLog) { " See $relativeLogPath." } else { '' }
        throw [InvalidOperationException]::new(
            "Release preflight '$Name' exited with code $exitCode.$diagnostic"
        )
    }
    return $standardOutput
}

function Assert-ReleaseWorktreeUnchanged {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [string] $Stage
    )

    # Preflight cleanliness predates the test matrix; packing reads the working tree after it.
    $status = Invoke-ReleasePreflightCommand -Context $Context -Name "git status $Stage" `
        -FilePath 'git' -ArgumentList @('status', '--porcelain=v1', '--untracked-files=all') `
        -WorkingDirectory $Context.RepoRoot -WriteLog $false
    if (-not [string]::IsNullOrWhiteSpace($status)) {
        throw [InvalidOperationException]::new(
            "The release worktree changed after preflight; $Stage requires a completely clean worktree."
        )
    }

    $commit = (
        Invoke-ReleasePreflightCommand -Context $Context -Name "git commit $Stage" `
            -FilePath 'git' -ArgumentList @('rev-parse', 'HEAD') `
            -WorkingDirectory $Context.RepoRoot
    ).Trim().ToLowerInvariant()
    if ($commit -cne [string] $Context.GitCommit) {
        throw [InvalidOperationException]::new(
            "HEAD moved after preflight; $Stage requires the commit verified by preflight."
        )
    }
}

function Resolve-ReleaseJava {
    $java = Get-Command java.exe -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($null -eq $java) {
        $java = Get-Command java -CommandType Application -ErrorAction SilentlyContinue |
            Select-Object -First 1
    }
    if ($null -eq $java -or -not (Test-Path -LiteralPath $java.Source -PathType Leaf)) {
        throw [InvalidOperationException]::new('Java was not found.')
    }
    return $java.Source
}

function Resolve-ReleaseAdb {
    $candidates = [Collections.Generic.List[string]]::new()
    foreach ($sdkRoot in @($env:ANDROID_SDK_ROOT, $env:ANDROID_HOME)) {
        if (-not [string]::IsNullOrWhiteSpace($sdkRoot)) {
            $candidates.Add((Join-Path $sdkRoot 'platform-tools\adb.exe'))
        }
    }
    if (-not [string]::IsNullOrWhiteSpace($env:LOCALAPPDATA)) {
        $candidates.Add((Join-Path $env:LOCALAPPDATA 'Android\Sdk\platform-tools\adb.exe'))
    }
    $candidates.Add('C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe')
    $candidates.Add('C:\Program Files\Android\android-sdk\platform-tools\adb.exe')
    $adbCommand = Get-Command adb.exe -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($null -ne $adbCommand) {
        $candidates.Add($adbCommand.Source)
    }

    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            return (Resolve-Path -LiteralPath $candidate -ErrorAction Stop).ProviderPath
        }
    }
    throw [InvalidOperationException]::new('ADB was not found.')
}

function Get-ReleaseAndroidFacts {
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [string] $AdbPath,

        [Parameter(Mandatory)]
        [string] $Serial,

        [Parameter(Mandatory)]
        [ValidateSet('minimum', 'full')]
        [string] $Lane
    )

    if ([string]::IsNullOrWhiteSpace($Serial)) {
        throw [InvalidOperationException]::new(
            "The $Lane Android device serial must be supplied explicitly."
        )
    }

    $invokeArguments = @{
        Context = $Context
        FilePath = $AdbPath
        WorkingDirectory = $Context.SdkRoot
        SensitiveValues = @($Serial)
    }
    $state = (
        Invoke-ReleasePreflightCommand @invokeArguments -Name "$Lane Android state" `
            -ArgumentList @('-s', $Serial, 'get-state')
    ).Trim()
    $apiText = (
        Invoke-ReleasePreflightCommand @invokeArguments -Name "$Lane Android API" `
            -ArgumentList @('-s', $Serial, 'shell', 'getprop', 'ro.build.version.sdk')
    ).Trim()
    $abi = (
        Invoke-ReleasePreflightCommand @invokeArguments -Name "$Lane Android ABI" `
            -ArgumentList @('-s', $Serial, 'shell', 'getprop', 'ro.product.cpu.abi')
    ).Trim()
    $model = (
        Invoke-ReleasePreflightCommand @invokeArguments -Name "$Lane Android model" `
            -ArgumentList @('-s', $Serial, 'shell', 'getprop', 'ro.product.model')
    ).Trim()
    $qemu = (
        Invoke-ReleasePreflightCommand @invokeArguments -Name "$Lane Android emulator" `
            -ArgumentList @('-s', $Serial, 'shell', 'getprop', 'ro.kernel.qemu')
    ).Trim()

    $api = 0
    if (
        -not [int]::TryParse(
            $apiText,
            [Globalization.NumberStyles]::None,
            [Globalization.CultureInfo]::InvariantCulture,
            [ref] $api
        ) -or
        [string]::IsNullOrWhiteSpace($abi) -or
        [string]::IsNullOrWhiteSpace($model)
    ) {
        throw [InvalidOperationException]::new(
            "The $Lane Android device returned incomplete API, ABI, or model facts."
        )
    }

    return @{
        Serial = $Serial
        State = $state
        IsEmulator = $qemu -ceq '1'
        Api = $api
        Abi = $abi
        Model = $model
    }
}

function Assert-ReleaseInventoryMatchesPackableProjects {
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [object] $Inventory
    )

    $sourceRoot = Join-Path $Context.RepoRoot 'src'
    $packableProjects = @(
        Get-ChildItem -LiteralPath $sourceRoot -Recurse -Filter '*.csproj' -File |
            Where-Object {
                $project = [xml] (Get-Content -LiteralPath $_.FullName -Raw -ErrorAction Stop)
                @(
                    $project.SelectNodes('/Project/PropertyGroup/IsPackable') |
                        Where-Object {
                            $_.InnerText.Trim().Equals(
                                'true',
                                [StringComparison]::OrdinalIgnoreCase
                            )
                        }
                ).Count -gt 0
            } |
            ForEach-Object {
                [IO.Path]::GetRelativePath($Context.RepoRoot, $_.FullName).Replace('\', '/')
            } |
            Sort-Object
    )
    $inventoryProjects = @(
        $Inventory.packages |
            ForEach-Object { ([string] $_.project).Replace('\', '/') } |
            Sort-Object
    )
    if (
        $packableProjects.Count -ne $inventoryProjects.Count -or
        ($packableProjects -join "`n") -cne ($inventoryProjects -join "`n")
    ) {
        throw [InvalidOperationException]::new(
            'The release inventory must match every packable source project exactly.'
        )
    }
}

function Test-ReleasePreflight {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [object] $Inventory,

        [Parameter(Mandatory)]
        [string] $MinimumAndroidDevice,

        [Parameter(Mandatory)]
        [string] $FullAndroidDevice
    )

    $releaseRoot = Join-Path $Context.RepoRoot 'artifacts\releases'
    if (-not (Test-Path -LiteralPath $releaseRoot -PathType Container)) {
        throw [InvalidOperationException]::new(
            'The release lock parent must already exist in the run context.'
        )
    }
    $lockPath = Join-Path $releaseRoot '.local-preview.lock'
    Assert-ReleasePathBelow -Path $lockPath -Root $Context.RepoRoot
    try {
        $lockHandle = [IO.File]::Open(
            $lockPath,
            [IO.FileMode]::CreateNew,
            [IO.FileAccess]::Write,
            [IO.FileShare]::None
        )
    }
    catch [IO.IOException] {
        throw [InvalidOperationException]::new(
            'Another local preview release owns the repository lock.',
            $_.Exception
        )
    }
    try {
        $cleanupLockHandle = $lockHandle
        $cleanupLockPath = $lockPath
        Register-ReleaseCleanup -Context $Context -Name 'local preview lock' -Last -Action ({
            try {
                $cleanupLockHandle.Dispose()
            }
            finally {
                if (Test-Path -LiteralPath $cleanupLockPath) {
                    Remove-Item -LiteralPath $cleanupLockPath -Force -ErrorAction Stop
                }
            }
        }.GetNewClosure())
    }
    catch {
        $lockHandle.Dispose()
        Remove-Item -LiteralPath $lockPath -Force -ErrorAction SilentlyContinue
        throw
    }

    $gitStatus = Invoke-ReleasePreflightCommand -Context $Context -Name 'git status' `
        -FilePath 'git' -ArgumentList @('status', '--porcelain=v1', '--untracked-files=all') `
        -WorkingDirectory $Context.RepoRoot -WriteLog $false
    if (-not [string]::IsNullOrWhiteSpace($gitStatus)) {
        throw [InvalidOperationException]::new(
            'The release worktree must be completely clean, including untracked files.'
        )
    }
    $gitCommit = (
        Invoke-ReleasePreflightCommand -Context $Context -Name 'git commit' `
            -FilePath 'git' -ArgumentList @('rev-parse', 'HEAD') `
            -WorkingDirectory $Context.RepoRoot
    ).Trim()
    if ($gitCommit -notmatch '^[0-9a-fA-F]{40,64}$') {
        throw [InvalidOperationException]::new('Git returned an invalid commit identity.')
    }
    $Context.GitCommit = $gitCommit.ToLowerInvariant()

    if (
        -not $IsWindows -or
        [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne
            [Runtime.InteropServices.Architecture]::X64 -or
        [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture -ne
            [Runtime.InteropServices.Architecture]::X64
    ) {
        throw [PlatformNotSupportedException]::new(
            'Local preview release requires a Windows x64 host and process.'
        )
    }
    if (-not [Environment]::UserInteractive) {
        throw [InvalidOperationException]::new(
            'Local preview release requires an interactive Windows session.'
        )
    }
    if (
        [string] $Context.Version -cne '1.0.0-preview.3' -or
        [string] $Inventory.candidateVersion -cne '1.0.0-preview.3'
    ) {
        throw [InvalidOperationException]::new(
            'The only accepted local preview candidate is 1.0.0-preview.3.'
        )
    }

    Assert-ReleaseSdkVersion -Version ([string] $Inventory.sdk.version)
    $null = New-ReleaseSdkPin -Context $Context -Inventory $Inventory
    $dotnetCliHome = Join-Path $Context.SdkRoot 'dotnet-cli-home'
    [IO.Directory]::CreateDirectory($dotnetCliHome) | Out-Null
    $dotnetEnvironment = New-ReleaseDotnetEnvironment -CliHome $dotnetCliHome
    $dotnetArguments = @{
        Context = $Context
        FilePath = 'dotnet'
        WorkingDirectory = $Context.SdkRoot
        Environment = $dotnetEnvironment
    }
    $sdkVersion = (
        Invoke-ReleasePreflightCommand @dotnetArguments -Name 'SDK version' `
            -ArgumentList @('--version')
    ).Trim()
    Assert-ReleaseSdkVersion -Version $sdkVersion
    $Context.SdkVersion = $sdkVersion

    $workloadOutput = Invoke-ReleasePreflightCommand @dotnetArguments -Name 'workload list' `
        -ArgumentList @('workload', 'list')
    $workloads = [ordered]@{}
    foreach ($workloadId in @('android', 'maui-windows')) {
        $match = [regex]::Match(
            $workloadOutput,
            "(?im)^\s*$([regex]::Escape($workloadId))\s+(?<version>\S+)"
        )
        if (-not $match.Success) {
            throw [InvalidOperationException]::new(
                "The '$workloadId' workload is required for local preview release."
            )
        }
        $workloads[$workloadId] = $match.Groups['version'].Value
    }

    $javaPath = Resolve-ReleaseJava
    $null = Invoke-ReleasePreflightCommand -Context $Context -Name 'Java version' `
        -FilePath $javaPath -ArgumentList @('-version') -WorkingDirectory $Context.SdkRoot
    $adbPath = Resolve-ReleaseAdb
    $minimumFacts = Get-ReleaseAndroidFacts -Context $Context -AdbPath $adbPath `
        -Serial $MinimumAndroidDevice -Lane minimum
    $fullFacts = Get-ReleaseAndroidFacts -Context $Context -AdbPath $adbPath `
        -Serial $FullAndroidDevice -Lane full
    Assert-ReleaseAndroidPair -Minimum $minimumFacts -Full $fullFacts
    Assert-ReleaseInventoryMatchesPackableProjects -Context $Context -Inventory $Inventory

    $sensitiveSerials = @($MinimumAndroidDevice, $FullAndroidDevice)
    return [pscustomobject][ordered]@{
        sdkVersion = $sdkVersion
        workloads = [pscustomobject] $workloads
        gitCommit = $Context.GitCommit
        android = [pscustomobject][ordered]@{
            minimum = [pscustomobject][ordered]@{
                api = $minimumFacts.Api
                abi = Protect-ReleaseAndroidFact -Value ([string] $minimumFacts.Abi) `
                    -SensitiveSerials $sensitiveSerials
                model = Protect-ReleaseAndroidFact -Value ([string] $minimumFacts.Model) `
                    -SensitiveSerials $sensitiveSerials
                isEmulator = $true
            }
            full = [pscustomobject][ordered]@{
                api = $fullFacts.Api
                abi = Protect-ReleaseAndroidFact -Value ([string] $fullFacts.Abi) `
                    -SensitiveSerials $sensitiveSerials
                model = Protect-ReleaseAndroidFact -Value ([string] $fullFacts.Model) `
                    -SensitiveSerials $sensitiveSerials
                isEmulator = $true
            }
        }
        javaAvailable = $true
        adbAvailable = $true
    }
}
