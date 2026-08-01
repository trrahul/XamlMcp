Set-StrictMode -Version Latest

$script:ReleaseCandidateVersion = '1.0.0-preview.2'

function Assert-ReleasePackInputs {
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [object] $Inventory
    )

    if (
        [string] $Context.Version -cne $script:ReleaseCandidateVersion -or
        [string] $Inventory.candidateVersion -cne $script:ReleaseCandidateVersion
    ) {
        throw [InvalidOperationException]::new(
            "Release packing is restricted to candidate version $script:ReleaseCandidateVersion."
        )
    }
    if ([string] $Context.GitCommit -cnotmatch '^[0-9a-f]{40}$') {
        throw [InvalidOperationException]::new(
            'Release packing requires the exact lowercase 40-character Git commit.'
        )
    }

    $packages = @($Inventory.packages)
    if ($packages.Count -ne 8) {
        throw [InvalidOperationException]::new('The release inventory must contain exactly eight packages.')
    }
    $packageIds = @($packages | ForEach-Object { [string] $_.id })
    if (
        $packageIds.Where({ [string]::IsNullOrWhiteSpace($_) }).Count -ne 0 -or
        @($packageIds | Sort-Object -Unique).Count -ne 8
    ) {
        throw [InvalidOperationException]::new(
            'The release inventory must contain eight unique nonempty package IDs.'
        )
    }

    foreach ($requiredDirectory in 'Packages', 'Staging', 'SdkRoot', 'Logs') {
        $path = [string] $Context[$requiredDirectory]
        if (
            [string]::IsNullOrWhiteSpace($path) -or
            -not (Test-Path -LiteralPath $path -PathType Container)
        ) {
            throw [ArgumentException]::new(
                "Context.$requiredDirectory must be an existing directory.",
                'Context'
            )
        }
        Assert-ReleasePathBelow -Path $path -Root $Context.RunRoot
    }
}

function Write-ReleaseServerManifest {
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context
    )

    $templatePath = Join-Path $Context.RepoRoot 'eng/release/templates/server.json'
    $resolvedTemplatePath = (Resolve-Path -LiteralPath $templatePath -ErrorAction Stop).ProviderPath
    Assert-ReleasePathBelow -Path $resolvedTemplatePath -Root $Context.RepoRoot

    $template = [IO.File]::ReadAllText($resolvedTemplatePath)
    $token = '__VERSION__'
    $tokenCount = ([regex]::Matches($template, [regex]::Escape($token))).Count
    if ($tokenCount -ne 2) {
        throw [System.IO.InvalidDataException]::new(
            "The MCP server manifest template must contain exactly two $token tokens."
        )
    }

    $rendered = $template.Replace($token, [string] $Context.Version)
    try {
        $null = $rendered | ConvertFrom-Json -ErrorAction Stop
    }
    catch {
        throw [System.IO.InvalidDataException]::new(
            'The rendered MCP server manifest is not valid JSON.',
            $_.Exception
        )
    }

    $manifestPath = Join-Path $Context.Staging 'server.json'
    Assert-ReleasePathBelow -Path $manifestPath -Root $Context.Staging
    [IO.File]::WriteAllText($manifestPath, $rendered, [Text.UTF8Encoding]::new($false))
    return $manifestPath
}

function Get-ReleasePackageProjectPath {
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [object] $Package
    )

    $declaredPath = [string] $Package.project
    if ([string]::IsNullOrWhiteSpace($declaredPath) -or [IO.Path]::IsPathRooted($declaredPath)) {
        throw [InvalidOperationException]::new(
            "Package '$($Package.id)' must declare a repository-relative project path."
        )
    }

    $candidatePath = Join-Path $Context.RepoRoot $declaredPath
    $projectPath = (Resolve-Path -LiteralPath $candidatePath -ErrorAction Stop).ProviderPath
    Assert-ReleasePathBelow -Path $projectPath -Root $Context.RepoRoot
    if (
        -not (Test-Path -LiteralPath $projectPath -PathType Leaf) -or
        [IO.Path]::GetExtension($projectPath) -cne '.csproj'
    ) {
        throw [InvalidOperationException]::new(
            "Package '$($Package.id)' does not resolve to a source project."
        )
    }
    return $projectPath
}

function Invoke-ReleasePack {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable] $Context,

        [Parameter(Mandatory)]
        [object] $Inventory
    )

    Assert-ReleasePackInputs -Context $Context -Inventory $Inventory

    $existingArchives = @(
        Get-ChildItem -LiteralPath $Context.Packages -File -ErrorAction Stop |
            Where-Object { $_.Extension -in '.nupkg', '.snupkg' }
    )
    if ($existingArchives.Count -ne 0) {
        throw [InvalidOperationException]::new(
            'The run package directory must contain no package archives before packing.'
        )
    }

    $renderedManifestPath = Write-ReleaseServerManifest -Context $Context
    $dotnetCliHome = Join-Path $Context.SdkRoot 'dotnet-cli-home'
    $dotnetEnvironment = New-ReleaseDotnetEnvironment -CliHome $dotnetCliHome
    $dotnetEnvironment['NUGET_PACKAGES'] = Join-Path $Context.ShortRunRoot `
        'nuget-packages\build-tests'
    $packagePaths = [Collections.Generic.List[string]]::new()

    foreach ($package in @($Inventory.packages)) {
        $packageId = [string] $package.id
        $projectPath = Get-ReleasePackageProjectPath -Context $Context -Package $package
        $expectedName = '{0}.{1}.nupkg' -f $packageId, $script:ReleaseCandidateVersion
        $expectedPath = Join-Path $Context.Packages $expectedName
        Assert-ReleasePathBelow -Path $expectedPath -Root $Context.Packages

        $beforePaths = [Collections.Generic.HashSet[string]]::new(
            [StringComparer]::OrdinalIgnoreCase
        )
        foreach ($archive in @(
            Get-ChildItem -LiteralPath $Context.Packages -File -Filter '*.nupkg' -ErrorAction Stop
        )) {
            [void] $beforePaths.Add($archive.FullName)
        }

        $null = Invoke-ReleaseProcess -Context $Context -Name "pack $packageId" `
            -FilePath 'dotnet' -ArgumentList @(
                'pack'
                $projectPath
                '-c'
                'Release'
                '--no-restore'
                '-o'
                $Context.Packages
                "-p:Version=$script:ReleaseCandidateVersion"
                "-p:RepositoryCommit=$($Context.GitCommit)"
                '-p:ContinuousIntegrationBuild=true'
                '-p:BuildLocalPreview=true'
                "-p:McpServerManifestPath=$renderedManifestPath"
            ) -Environment $dotnetEnvironment -WorkingDirectory $Context.SdkRoot

        $newPackages = @(
            Get-ChildItem -LiteralPath $Context.Packages -File -Filter '*.nupkg' -ErrorAction Stop |
                Where-Object { -not $beforePaths.Contains($_.FullName) }
        )
        $symbolPackages = @(
            Get-ChildItem -LiteralPath $Context.Packages -File -Filter '*.snupkg' -ErrorAction Stop
        )
        if (
            $newPackages.Count -ne 1 -or
            $newPackages[0].Name -cne $expectedName -or
            $newPackages[0].FullName -cne $expectedPath -or
            $symbolPackages.Count -ne 0
        ) {
            throw [InvalidOperationException]::new(
                "Packing '$packageId' must create exactly $expectedName and no symbol package."
            )
        }

        $packagePaths.Add($expectedPath)
    }

    $finalArchives = @(
        Get-ChildItem -LiteralPath $Context.Packages -File -Filter '*.nupkg' -ErrorAction Stop
    )
    if ($finalArchives.Count -ne 8 -or $packagePaths.Count -ne 8) {
        throw [InvalidOperationException]::new(
            'Release packing must produce exactly eight candidate package archives.'
        )
    }

    return $packagePaths.ToArray()
}
