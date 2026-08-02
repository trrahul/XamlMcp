[CmdletBinding()]
param(
    [ValidateRange(1, 1000)][int] $Iterations = 100,
    [Parameter(Mandatory)][ValidateSet('Isolated', 'Project', 'SolutionLoad')][string] $Scope,
    [Parameter(Mandatory)][string] $OutputDirectory,
    [ValidateSet(0, 100)][int] $SettleMs = 0
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory)
[IO.Directory]::CreateDirectory($outputRoot) | Out-Null
$resultPath = Join-Path $outputRoot 'result.json'
if (Test-Path -LiteralPath $resultPath) {
    throw "Stress output already contains result.json: $outputRoot"
}

$project = Join-Path $repoRoot 'tests\XamlMcp.Wpf.Tests\XamlMcp.Wpf.Tests.csproj'
$solution = Join-Path $repoRoot 'XamlMcp.slnx'
$exactTest = 'XamlMcp.Wpf.Tests.Live.LiveWpfControlMatrixTests.Invoke_And_Command_Cells_Should_Have_Observable_Postconditions'
$priorSettle = $env:XAMLMCP_WPF_INVOKE_SETTLE_MS
$priorRunId = $env:XAMLMCP_WPF_STRESS_RUN_ID
$runs = [Collections.Generic.List[object]]::new()

& dotnet build $project -c Debug --no-restore
if ($LASTEXITCODE -ne 0) {
    throw 'The WPF stress target did not build.'
}

function Start-SolutionLoad {
    param([Parameter(Mandatory)][int] $Iteration)

    $stdout = Join-Path $outputRoot ("solution-load-{0:D3}.stdout.log" -f $Iteration)
    $stderr = Join-Path $outputRoot ("solution-load-{0:D3}.stderr.log" -f $Iteration)
    $start = [Diagnostics.ProcessStartInfo]::new('dotnet')
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.WorkingDirectory = $repoRoot
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in @('test', $solution, '-c', 'Debug', '--no-restore')) {
        [void] $start.ArgumentList.Add($argument)
    }
    $process = [Diagnostics.Process]::Start($start)
    if ($null -eq $process) { throw 'Could not start the owned solution-load process.' }
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    return [pscustomobject]@{
        Process = $process
        StdoutTask = $stdoutTask
        StderrTask = $stderrTask
        StdoutPath = $stdout
        StderrPath = $stderr
    }
}

try {
    $env:XAMLMCP_WPF_INVOKE_SETTLE_MS = [string] $SettleMs
    foreach ($iteration in 1..$Iterations) {
        $env:XAMLMCP_WPF_STRESS_RUN_ID = '{0}-{1:D3}' -f $Scope.ToLowerInvariant(), $iteration
        $load = $null
        try {
            if ($Scope -ceq 'SolutionLoad') {
                $load = Start-SolutionLoad -Iteration $iteration
            }
            $trxName = 'wpf-{0}-{1:D3}.trx' -f $Scope.ToLowerInvariant(), $iteration
            $arguments = [Collections.Generic.List[string]]::new()
            foreach ($argument in @('test', $project, '-c', 'Debug', '--no-restore', '--no-build')) {
                $arguments.Add($argument)
            }
            if ($Scope -cne 'Project') {
                $arguments.Add('--filter')
                $arguments.Add("FullyQualifiedName=$exactTest")
            }
            $arguments.Add('--logger')
            $arguments.Add("trx;LogFileName=$trxName")
            $arguments.Add('--results-directory')
            $arguments.Add($outputRoot)

            & dotnet @arguments
            $exitCode = $LASTEXITCODE
            $runs.Add([pscustomobject][ordered]@{
                iteration = $iteration
                exitCode = $exitCode
                trx = $trxName
            })
        }
        finally {
            if ($null -ne $load) {
                if (-not $load.Process.HasExited) {
                    $load.Process.Kill($true)
                }
                $load.Process.WaitForExit()
                [IO.File]::WriteAllText($load.StdoutPath, $load.StdoutTask.Result)
                [IO.File]::WriteAllText($load.StderrPath, $load.StderrTask.Result)
                $load.Process.Dispose()
            }
        }
    }
}
finally {
    $env:XAMLMCP_WPF_INVOKE_SETTLE_MS = $priorSettle
    $env:XAMLMCP_WPF_STRESS_RUN_ID = $priorRunId
}

$failed = @($runs | Where-Object { $_.exitCode -ne 0 }).Count
[pscustomobject][ordered]@{
    schemaVersion = 1
    scope = $Scope
    settleMs = $SettleMs
    iterations = $Iterations
    failures = $failed
    runs = $runs.ToArray()
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $resultPath -Encoding utf8NoBOM

if ($failed -ne 0) {
    throw "WPF invoke stress failed $failed of $Iterations runs. Evidence: $resultPath"
}
