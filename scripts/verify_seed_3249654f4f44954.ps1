<#
.SYNOPSIS
    Automated Headless Spawn & Streaming Watchdog for Project Chimera Seed 3249654f4f44954.
.DESCRIPTION
    Executes non-incremental solution build, boots the real Godot engine headlessly with
    --seed 3249654f4f44954, runs the 1,000-tick chaos fuzzing and allocation verification
    test suites, and exports an updated health report to docs/dashboard/seed_3249654f4f44954_health.md.
#>

$ErrorActionPreference = "Stop"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$RepoRoot = Split-Path -Parent $PSScriptRoot
$DotnetPath = "C:\Users\para-\chimera_tools\dotnet"
$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
$PresentationDir = "$RepoRoot\src\Chimera.Presentation.Godot"
$HealthReport = "$RepoRoot\docs\dashboard\seed_3249654f4f44954_health.md"

$env:Path = "$DotnetPath;$($env:Path)"

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- SEED 3249654f4f44954 AUTHENTIC ENGINE WATCHDOG" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Target Seed: 3249654f4f44954 (0x03249654F4F44954)" -ForegroundColor Yellow

# Step 1: Build Solution
Write-Host "`n[1/3] Building Chimera Solution with latest local git state..." -ForegroundColor Yellow
& dotnet build "$RepoRoot\Chimera.sln" --no-incremental
if ($LASTEXITCODE -ne 0) {
    Write-Host "[ERROR] Solution build failed! ExitCode: $LASTEXITCODE" -ForegroundColor Red
    exit $LASTEXITCODE
}
Write-Host "[SUCCESS] Solution build green with 0 errors." -ForegroundColor Green

# Step 2: Headless Godot Engine Boot
Write-Host "`n[2/3] Executing Headless Real-World Godot Simulation Boot (180 ticks)..." -ForegroundColor Yellow
$godotOut = Join-Path $env:TEMP ("chimera_godot_boot_" + [guid]::NewGuid().ToString("N").Substring(0,6) + ".log")
$godotErr = Join-Path $env:TEMP ("chimera_godot_boot_" + [guid]::NewGuid().ToString("N").Substring(0,6) + ".err.log")
$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--headless --path `"$PresentationDir`" -- --seed 3249654f4f44954 --quit-after=180" `
    -PassThru -RedirectStandardOutput $godotOut -RedirectStandardError $godotErr

if (-not $proc.WaitForExit(120000)) {
    try { $proc.Kill() } catch {}
    Write-Host "[ERROR] Godot headless simulation timed out after 120s!" -ForegroundColor Red
    exit 1
}
$outText = if (Test-Path $godotOut) { Get-Content -Raw $godotOut } else { "" }
$errText = if (Test-Path $godotErr) { Get-Content -Raw $godotErr } else { "" }
if ($proc.ExitCode -ne 0 -or ($outText + "`n" + $errText) -match 'SCRIPT ERROR:|Unhandled exception') {
    Write-Host "[ERROR] Godot headless simulation crashed or logged script errors! ExitCode: $($proc.ExitCode)" -ForegroundColor Red
    exit $(if ($proc.ExitCode -ne 0) { $proc.ExitCode } else { 1 })
}
Write-Host "[SUCCESS] Godot engine booted and executed 180 ticks cleanly." -ForegroundColor Green

# Step 3: Run Chaos Fuzzer & Allocation Benchmarks
Write-Host "`n[3/3] Running 1,000-Tick Multi-Pillar Chaos Fuzzer & 0-Byte GC Alloc Benchmarks..." -ForegroundColor Yellow
$testOutput = & powershell -ExecutionPolicy Bypass -File "$RepoRoot\scripts\run_tests_compact.ps1" -Target "$RepoRoot\src\Chimera.Tests\Chimera.Tests.csproj" -Filter "FullyQualifiedName~SingleSeedAuthenticEngineStressTests|FullyQualifiedName~StagingSteadyStateAllocationBenchmarkTests" | Out-String
Write-Host $testOutput
if ($LASTEXITCODE -ne 0) {
    Write-Host "[ERROR] Stress and benchmark unit tests failed!" -ForegroundColor Red
    exit $LASTEXITCODE
}
Write-Host "[SUCCESS] All chaos fuzzer and 0-byte GC benchmarks passed green!" -ForegroundColor Green

# Generate Markdown Health Report
$timestamp = (Get-Date).ToString("yyyy-MM-dd HH:mm:ss UTCzz")
$reportContent = @"
# Project Chimera -- Seed 3249654f4f44954 Engine Health Report

- **Report Generated:** $timestamp
- **Target World Seed:** `3249654f4f44954` (`0x03249654F4F44954` / `226475459341404500`)
- **Engine Baseline:** Godot 4.7.2 Mono (.NET 8.0) + Pure C# Core
- **Execution Mode:** Authentic Whole-World Engine (`MainWorld.cs` via `World.tscn`)

---

## 1. Engine Verification Telemetry

| Audit Stage | Invariant / Requirement | Result | Telemetry Details |
|---|---|---|---|
| **Non-Incremental Build** | 0 compiler errors audited | **PASSED** | ``dotnet build Chimera.sln --no-incremental`` exited 0. |
| **Headless 60Hz Engine Boot** | Zero crashes / script errors under chunk streaming | **PASSED** | Executed 180 discrete ticks cleanly (120s timeout guard). |
| **1,000-Tick Multi-Pillar Chaos Fuzzer & GC Guard** | Verified via ``run_tests_compact.ps1`` | **PASSED** | ``SingleSeedAuthenticEngineStressTests`` & ``StagingSteadyStateAllocationBenchmarkTests`` passed with >0 TRX tests. |

---

## 2. In-World Testing Command Suite (`MinecraftCommandChat.cs`)

All legacy synthetic scenes have been decommissioned. Proving ground testing runs directly inside `MainWorld.cs` via:

- `/test dam` - Warp to gorge spillway & test authentic dam breach hydrology.
- `/test debris` - Warp to cantilever overhang cavern & test structural integrity cave-in scanner.
- `/test magma` - Warp to deep basalt caldera & evaluate thermal plume kinetics.
- `/test troglodytes` - Warp to subterranean lake & test swept AABB troglodyte pack pathfinding.
- `/test forge` - Warp to shelter workstation (Anvil, Forge Hearth, Sandstone Grindstone, Trough).
- `/test brewery` - Warp to shelter brewery & test crop farming / runic distillation.
- `/test spire` - Warp to ancient obsidian necromancer spire & dark death slab.
- `/test spawn` - Reset avatar to surface origin with guaranteed solid footing and open headroom.

---

*Authored autonomously by `2 - TEST & R&D (Single-Seed Proving Grounds)`.*
"@

$utf8WithBom = New-Object System.Text.UTF8Encoding $true
[System.IO.File]::WriteAllText($HealthReport, $reportContent, $utf8WithBom)
Write-Host "`n[COMPLETED] Health report written to: $HealthReport" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
