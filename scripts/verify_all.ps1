<#
.SYNOPSIS
  Single capped composite verification gate for Project Chimera.
  Runs tests (targeted or full Chimera.sln), Chimera.SimRunner, verify_seed_3249654f4f44954.ps1,
  and all Watchdog offline audits, shunting full logs to scratch/logs/ and printing a <=2k char summary.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts/verify_all.ps1
  powershell -ExecutionPolicy Bypass -File scripts/verify_all.ps1 -Filter "FullyQualifiedName~Afterlife"
#>
param(
    [string]$Filter = "",
    [int]$Tail = 15,
    [int]$MaxChars = 2000
)

$ErrorActionPreference = "Continue"
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

$dotnet = "C:\Users\para-\chimera_tools\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

$logDir = Join-Path $repo "scratch\logs"
New-Item -ItemType Directory -Force $logDir | Out-Null
$logPath = Join-Path $logDir ("verify_all_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".log")

$sw = [Diagnostics.Stopwatch]::StartNew()
$results = [System.Collections.Generic.List[string]]::new()
$finalExit = 0

$mutex = [System.Threading.Mutex]::new($false, "Local\ProjectChimera_VerifyAll_Gate")
$hasLock = $false
try {
    $hasLock = $mutex.WaitOne(300000)
} catch [System.Threading.AbandonedMutexException] {
    $hasLock = $true
}
if (-not $hasLock) {
    Write-Output "[VERIFY_ALL] Timed out waiting for concurrent verify_all.ps1 lock (exit=1)"
    exit 1
}

try {

Get-CimInstance Win32_Process -Filter "Name = 'testhost.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($repo, [StringComparison]::OrdinalIgnoreCase) } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }

function Invoke-GateStep {
    param([string]$Label, [scriptblock]$Action)
    Add-Content -Path $logPath -Value "=== [$Label] ==="
    $global:LASTEXITCODE = 0
    $out = & $Action *>&1 | Out-String
    $okCmd = $?
    $code = if ($null -ne $LASTEXITCODE -and $LASTEXITCODE -ne 0) { $LASTEXITCODE } elseif (-not $okCmd) { 1 } else { 0 }
    Add-Content -Path $logPath -Value $out
    if ($code -ne 0) {
        $script:finalExit = $code
        $results.Add("[FAIL] $Label (exit=$code)")
    } else {
        $results.Add("[PASS] $Label")
    }
}

$testCmd = if ($Filter) {
    { powershell -ExecutionPolicy Bypass -File scripts/run_tests_compact.ps1 -Target Chimera.sln -Filter $Filter }
} else {
    { powershell -ExecutionPolicy Bypass -File scripts/run_tests_compact.ps1 -Target Chimera.sln }
}

Invoke-GateStep "dotnet test Chimera.sln" $testCmd
Invoke-GateStep "Chimera.SimRunner" { & $dotnet run --project tools/Chimera.SimRunner }
Invoke-GateStep "verify_seed_3249654f4f44954" { powershell -ExecutionPolicy Bypass -File scripts/verify_seed_3249654f4f44954.ps1 }
Invoke-GateStep "audit_hardcoding_and_randomness" { powershell -ExecutionPolicy Bypass -File scripts/audit_hardcoding_and_randomness.ps1 }
Invoke-GateStep "audit_physical_collisions" { powershell -ExecutionPolicy Bypass -File scripts/audit_physical_collisions.ps1 }
Invoke-GateStep "audit_natural_law_worldgen" { powershell -ExecutionPolicy Bypass -File scripts/audit_natural_law_worldgen.ps1 }
Invoke-GateStep "audit_harness_integrity" { powershell -ExecutionPolicy Bypass -File scripts/audit_harness_integrity.ps1 }
Invoke-GateStep "audit_wiki_integrity" { powershell -ExecutionPolicy Bypass -File scripts/audit_wiki_integrity.ps1 }
Invoke-GateStep "audit_tactile_and_transcript_skills" { powershell -ExecutionPolicy Bypass -File scripts/audit_tactile_and_transcript_skills.ps1 }
Invoke-GateStep "audit_full_job_bs_gate" { powershell -ExecutionPolicy Bypass -File scripts/audit_full_job_bs_gate.ps1 }
Invoke-GateStep "audit_rule_conflicts" { powershell -ExecutionPolicy Bypass -File scripts/audit_rule_conflicts.ps1 }
Invoke-GateStep "audit_requirements_watchdog" { powershell -ExecutionPolicy Bypass -Command "& 'scripts/audit_requirements_watchdog.ps1' -UpdateDocs:`$false" }
Invoke-GateStep "audit_requirements_lattice" { powershell -ExecutionPolicy Bypass -File scripts/audit_requirements_lattice.ps1 }
Invoke-GateStep "audit_causal_lattice" { powershell -ExecutionPolicy Bypass -File scripts/audit_causal_lattice.ps1 }
Invoke-GateStep "audit_branch_board" { powershell -ExecutionPolicy Bypass -File scripts/audit_branch_board.ps1 }
Invoke-GateStep "audit_fantasy_theme" { powershell -ExecutionPolicy Bypass -File scripts/audit_fantasy_theme.ps1 }
Invoke-GateStep "consolidate_learning" { powershell -ExecutionPolicy Bypass -File scripts/consolidate_learning.ps1 }

} finally {
    if ($hasLock) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}

$sw.Stop()
$allLines = @(Get-Content $logPath)
$errs = @($allLines | Select-String -Pattern "\[(FAIL|VETO|ERROR)\]|error (CS|MSB|NETSDK)|VIOLATION" | Select-Object -Unique -First 10 | ForEach-Object { $_.Line.Trim() })

$summary = [System.Collections.Generic.List[string]]::new()
$summary.Add("[VERIFY_ALL] exit=$finalExit secs=$([int]$sw.Elapsed.TotalSeconds) lines=$($allLines.Count) log=$($logPath.Replace($repo + '\', ''))")
$summary.AddRange($results)
if ($finalExit -ne 0 -and $errs.Count -gt 0) {
    $summary.Add("-- first error matches --")
    foreach ($e in $errs) { $summary.Add([string]$e) }
}
$summary.Add("-- tail --")
foreach ($l in ($allLines | Select-Object -Last $Tail)) { $summary.Add([string]$l) }

$text = $summary -join "`n"
if ($text.Length -gt $MaxChars) { $text = $text.Substring(0, $MaxChars) + "`n...[cut; full log in file]" }
Write-Output $text
exit $finalExit
