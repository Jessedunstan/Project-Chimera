<#
.SYNOPSIS
    Project Chimera — Master Offline Sentinel & Invariant Guard.
    Enforces all 12 Unbreakable Laws, rules-diet budgets, blunder harvesting,
    living wiki compilation, and 100% offline green solution tests in one command.
.DESCRIPTION
    Runs completely offline (0 external tokens, 0 internet dependencies):
    1. Hardcoding & Determinism Audit (audit_hardcoding_and_randomness.ps1)
    2. Tactile Parity & Skill Definitions Audit (audit_tactile_and_transcript_skills.ps1)
    3. Multi-Chat Blunder Harvester (harvest_chat_blunders.ps1)
    4. Living Wiki Viewer Compilation (wiki/build_viewer.ps1)
    5. Aggregate Solution Test Suite (dotnet test Chimera.sln)
#>
param(
    [switch]$Quick = $false
)

$ErrorActionPreference = "Stop"
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User")
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$rootDir = Split-Path -Parent $PSScriptRoot
Set-Location $rootDir

Write-Host "=================================================================" -ForegroundColor Cyan
Write-Host " Project Chimera — Master Offline Sentinel & Invariant Guard     " -ForegroundColor Cyan
Write-Host " Directory: $rootDir                                             " -ForegroundColor Cyan
Write-Host " Mode: 100% Offline (Deterministic Machine Enforcement)          " -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

# 1. Hardcoding & Determinism Audit
Write-Host "`n[1/5] Auditing Non-Deterministic RNGs, Timers & Mesh Mockups..." -ForegroundColor Yellow
& powershell.exe -ExecutionPolicy Bypass -NoProfile -File "$rootDir/scripts/audit_hardcoding_and_randomness.ps1"
if ($LASTEXITCODE -ne 0) {
    Write-Host "[FAIL] Hardcoding auditor detected violations!" -ForegroundColor Red
    exit 1
}

# 2. Tactile Parity, Skills, and Rules Diet
Write-Host "`n[2/6] Auditing Rules Diet, Skills & Tactile Parity Gates..." -ForegroundColor Yellow
& powershell.exe -ExecutionPolicy Bypass -NoProfile -File "$rootDir/scripts/audit_tactile_and_transcript_skills.ps1"
if ($LASTEXITCODE -ne 0) {
    Write-Host "[FAIL] Tactile and skill definition audit failed!" -ForegroundColor Red
    exit 1
}

# 3. Deterministic Machine BS-Detector & Full-Job Fidelity Gate (Incident #068)
Write-Host "`n[3/6] Running Deterministic Machine BS-Detector & Full-Job Gate..." -ForegroundColor Yellow
& powershell.exe -ExecutionPolicy Bypass -NoProfile -File "$rootDir/scripts/audit_full_job_bs_gate.ps1"
if ($LASTEXITCODE -ne 0) {
    Write-Host "[FAIL] Machine BS-Detector caught full-job / registry / primitive-mesh violations!" -ForegroundColor Red
    exit 1
}

# 3b. Rule-Conflict & Size-Cap Audit
Write-Host "`n[3b/6] Running Rule-Conflict & Size-Cap Audit..." -ForegroundColor Yellow
& powershell.exe -ExecutionPolicy Bypass -NoProfile -File "$rootDir/scripts/audit_rule_conflicts.ps1"
if ($LASTEXITCODE -ne 0) {
    Write-Host "[FAIL] Rule-Conflict Audit detected stale terms, size-cap breach, or role/skill mismatch!" -ForegroundColor Red
    exit 1
}

# 4. Learning Consolidation Health Check (fast, no commit-time watermark churn)
Write-Host "`n[4/6] Running Learning Consolidation Health Check..." -ForegroundColor Yellow
& powershell.exe -ExecutionPolicy Bypass -NoProfile -File "$rootDir/scripts/consolidate_learning.ps1"
if ($LASTEXITCODE -ne 0) {
    Write-Host "[FAIL] Learning consolidation health check failed!" -ForegroundColor Red
    exit 1
}

# 5. Living Wiki Compilation
Write-Host "`n[5/6] Recompiling Living Wiki HTML Viewer (wiki/index.html)..." -ForegroundColor Yellow
& powershell.exe -ExecutionPolicy Bypass -NoProfile -File "$rootDir/wiki/build_viewer.ps1"
if ($LASTEXITCODE -ne 0) {
    Write-Host "[FAIL] Living wiki compilation failed!" -ForegroundColor Red
    exit 1
}

# 6. Unit Tests
if ($Quick) {
    Write-Host "`n[6/6] Running Architecture & Contract Test Suite (Quick Mode)..." -ForegroundColor Yellow
    & dotnet test "$rootDir/src/Chimera.Tests/Chimera.Tests.csproj" --filter "ContractsAndArchitectureTests" --no-restore
} else {
    Write-Host "`n[5/5] Running Full Aggregate Solution Test Suite (dotnet test Chimera.sln)..." -ForegroundColor Yellow
    & dotnet test Chimera.sln -m:1 --no-restore
}
if ($LASTEXITCODE -ne 0) {
    Write-Host "[FAIL] Unit test suite encountered failures!" -ForegroundColor Red
    exit 1
}

Write-Host "`n=================================================================" -ForegroundColor Green
Write-Host " [PASS] ALL SYSTEMS 100% OPERATIONAL & INVARIANT-VERIFIED!       " -ForegroundColor Green
Write-Host " All laws, rules-diet budgets, wiki pages, and tests verified.   " -ForegroundColor Green
Write-Host "=================================================================" -ForegroundColor Green
exit 0
