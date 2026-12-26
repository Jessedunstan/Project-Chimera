<#
.SYNOPSIS
  Runs `dotnet test` and prints ONLY a compact result (totals + failing tests + compile errors).
  The full log stays on disk. Purpose: stop agents from pulling 15 KB of build/test noise into context.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts/run_tests_compact.ps1
  powershell -ExecutionPolicy Bypass -File scripts/run_tests_compact.ps1 -Filter ContractsAndArchitectureTests
  powershell -ExecutionPolicy Bypass -File scripts/run_tests_compact.ps1 -Target Chimera.sln

.NOTES
  Owner lane: 3 - SKILL UP & WATCHDOG (scripts/). Exit code mirrors `dotnet test`.
  Facts printed are parsed from the TRX result files that dotnet writes - nothing is estimated.
#>
param(
    [string]$Target = "src/Chimera.Tests",
    [string]$Filter = "",
    [int]$MaxFailures = 15,
    [switch]$NoBuild
)

$ErrorActionPreference = "Continue"
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

$dotnetExe = "C:\Users\para-\chimera_tools\dotnet\dotnet.exe"
if (-not (Test-Path $dotnetExe)) {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($cmd) { $dotnetExe = $cmd.Source } else { $dotnetExe = $null }
}
if (-not $dotnetExe) {
    Write-Output "[TESTS] dotnet not found - cannot run tests (exit 127)"
    exit 127
}

Get-ChildItem -Path $env:TEMP -Directory -Filter "chimera_tests_*" -ErrorAction SilentlyContinue |
    Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-1) } |
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

$stamp = (Get-Date -Format "yyyyMMdd_HHmmss") + "_" + ([guid]::NewGuid().ToString("N").Substring(0, 6))
$outDir = Join-Path $env:TEMP ("chimera_tests_" + $stamp)
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$log = Join-Path $outDir "dotnet_test.log"

$dotnetArgs = @("test", $Target, "--results-directory", $outDir, "--logger", "trx", "--verbosity", "quiet")
if ($Filter) { $dotnetArgs += @("--filter", $Filter) }
if ($NoBuild) { $dotnetArgs += "--no-build" }

$sw = [Diagnostics.Stopwatch]::StartNew()
if (-not $NoBuild -and $Target -match '\.sln$') {
    # Build the full solution cleanly before launching any testhost.exe so parallel VSTest nodes
    # and architecture tests that invoke `dotnet build` never contend with active builds or miss ProjectReference outputs.
    & $dotnetExe build $Target -nr:false --verbosity quiet *> $log
    $code = $LASTEXITCODE
    if ($null -eq $code) { $code = 127 }
    if ($code -eq 0) {
        $testArgs = @("test", $Target, "--no-build", "--results-directory", $outDir, "--logger", "trx", "--verbosity", "quiet")
        if ($Filter) { $testArgs += @("--filter", $Filter) }
        & $dotnetExe @testArgs *>> $log
        $code = $LASTEXITCODE
        if ($null -eq $code) { $code = 127 }
    }
} else {
    & $dotnetExe @dotnetArgs *> $log
    $code = $LASTEXITCODE
    if ($null -eq $code) { $code = 127 }
}
$sw.Stop()

$total = 0; $passed = 0; $failed = 0; $skipped = 0
$fails = New-Object System.Collections.Generic.List[string]
$trxFiles = @(Get-ChildItem -Path $outDir -Filter *.trx -Recurse -ErrorAction SilentlyContinue)

foreach ($f in $trxFiles) {
    [xml]$x = Get-Content -LiteralPath $f.FullName -Raw -Encoding UTF8
    $c = $x.TestRun.ResultSummary.Counters
    if ($c) {
        $total   += [int]$c.total
        $passed  += [int]$c.passed
        $failed  += [int]$c.failed + [int]$c.error + [int]$c.aborted + [int]$c.timeout
        $skipped += [int]$c.notExecuted
    }
    $bad = @($x.TestRun.Results.UnitTestResult | Where-Object { $_.outcome -in @("Failed", "Error", "Timeout", "Aborted") })
    foreach ($r in $bad) {
        $msg = ""
        $where = ""
        if ($r.Output -and $r.Output.ErrorInfo) {
            $msg = [string]$r.Output.ErrorInfo.Message
            $msg = ($msg -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1)
            if ($msg.Length -gt 220) { $msg = $msg.Substring(0, 220) + "..." }
            $st = [string]$r.Output.ErrorInfo.StackTrace
            $m = [regex]::Match($st, ' in (?<p>[^\r\n]+?):line (?<l>\d+)')
            if ($m.Success) { $where = "  @ " + $m.Groups["p"].Value.Replace($repo + "\", "") + ":" + $m.Groups["l"].Value }
        }
        $fails.Add("[FAIL] " + $r.testName + " :: " + $msg + $where)
    }
}

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add(("[TESTS] target={0} filter={1} exit={2} time={3:N1}s" -f $Target, ($(if ($Filter) { $Filter } else { "(none)" })), $code, $sw.Elapsed.TotalSeconds))

if ($trxFiles.Count -gt 0) {
    $lines.Add(("[TESTS] total={0} passed={1} failed={2} skipped={3} (result files={4})" -f $total, $passed, $failed, $skipped, $trxFiles.Count))
    foreach ($l in ($fails | Select-Object -First $MaxFailures)) { $lines.Add($l) }
    if ($fails.Count -gt $MaxFailures) { $lines.Add(("[TESTS] ... {0} more failures not shown (see log)" -f ($fails.Count - $MaxFailures))) }
}
if ($trxFiles.Count -eq 0 -or $total -le 0) {
    if ($code -eq 0) { $code = 1 }
    $lines.Add("[FAIL] Zero tests executed (total=$total, trx=$($trxFiles.Count)) - 0-test pass blocked.")
}

if ($trxFiles.Count -eq 0 -or ($code -ne 0 -and $fails.Count -eq 0)) {
    $errs = @(Select-String -Path $log -Pattern 'error (CS|MSB|NETSDK|NU)\d+' -ErrorAction SilentlyContinue |
        ForEach-Object { ($_.Line.Trim() -replace '\s*\[[^\]]+\]$', '').Replace($repo + "\", "") } |
        Sort-Object -Unique | Select-Object -First 15)
    if ($errs.Count -gt 0) {
        $lines.Add("[BUILD] compile/restore errors (first 15 unique):")
        foreach ($e in $errs) { $lines.Add("  " + $e) }
    } elseif ($trxFiles.Count -eq 0) {
        $lines.Add("[BUILD] no result files and no recognizable error lines - open the log.")
    }
}

$rawBytes = (Get-Item -LiteralPath $log).Length
$compactBytes = ($lines | ForEach-Object { $_.Length + 2 } | Measure-Object -Sum).Sum
$lines.Add(("[LOG] full log: {0} (raw {1} bytes; this summary ~{2} bytes)" -f $log, $rawBytes, $compactBytes))

$lines | ForEach-Object { Write-Output $_ }
exit $code
