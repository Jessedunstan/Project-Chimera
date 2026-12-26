<#
.SYNOPSIS
    Automated build-rule & natural-law worldgen invariant auditor for Project Chimera.
    Enforces Law I (Pure C# Core), Law XIII (Sim-First), zero 220m flat-top clamps,
    presence of tectonic/macro-tile engines, and runs NaturalLawWorldgenTests.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User")

$repoRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot "lib\CsScanUtils.ps1")
Push-Location $repoRoot
try {
    Write-Host "================================================================="
    Write-Host " Project Chimera — Natural-Law Worldgen Build-Rule Auditor"
    Write-Host "================================================================="
    $failed = 0

    # [1/5] Pure C# Core check (Law I)
    $godotViolations = @()
    foreach ($cf in (Get-ChildItem -Path "src/Chimera.Core" -Recurse -File -Filter "*.cs" | Where-Object { $_.FullName -notmatch "\\(bin|obj)\\" })) {
        $cleanCore = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $cf.FullName)
        if ($cleanCore -match "\busing\s+Godot\b|\bGodot\.[A-Z]") {
            $godotViolations += $cf.FullName
        }
    }
    if ($godotViolations.Count -gt 0) {
        Write-Host "[FAIL] Law I violated: $($godotViolations.Count) Godot references found in src/Chimera.Core" -ForegroundColor Red
        $failed++
    } else {
        Write-Host "[OK] Law I: 0 Godot references in src/Chimera.Core" -ForegroundColor Green
    }

    # [2/5] Zero legacy 220m flat-top mountain clamp check
    $clampTargets = @(
        "src/Chimera.Core/Macro/Biomes/ContinuousBiomeBlender.cs",
        "src/Chimera.Core/Macro/Geology/GeologicalStratigraphyGenerator.cs"
    )
    $legacyClamps = @()
    foreach ($ct in $clampTargets) {
        if (-not (Test-Path $ct)) { continue }
        $cleanCt = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $ct)
        if ($cleanCt -match "Math\.Clamp\([^)]*,\s*16f?\s*,\s*220f?\s*\)|MathF\.Min\([^)]*,\s*220f?\s*\)") {
            $legacyClamps += $ct
        }
    }
    if ($legacyClamps.Count -gt 0) {
        Write-Host "[FAIL] Legacy [16..220] elevation clamp detected in: $($legacyClamps -join ', ')" -ForegroundColor Red
        $failed++
    } else {
        Write-Host "[OK] No legacy [16..220] flat-top elevation clamps found" -ForegroundColor Green
    }

    # [3/5] Required Natural-Law Core engines exist
    $requiredFiles = @(
        "src/Chimera.Core/Macro/Geology/TectonicPlateField.cs",
        "src/Chimera.Core/Macro/Geology/MacroGeomorphologyTileCache.cs",
        "src/Chimera.Tests/NaturalLawWorldgenTests.cs"
    )
    foreach ($rf in $requiredFiles) {
        if (-not (Test-Path $rf)) {
            Write-Host "[FAIL] Missing required Natural-Law file: $rf" -ForegroundColor Red
            $failed++
        } else {
            Write-Host "[OK] Present: $rf" -ForegroundColor Green
        }
    }

    # [4/5] Advisory check for Commander Hook Request: loadCoord.Y == 4 in MainWorld.SimulationWorker.cs
    $simWorker = "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.SimulationWorker.cs"
    if (Test-Path $simWorker) {
        $cleanSw = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $simWorker)
        if ($cleanSw -match "if\s*\(\s*loadCoord\.Y\s*==\s*4\s*\)") {
            Write-Host "[WARN] Commander Hook Request Pending: $simWorker still has hardcoded 'if (loadCoord.Y == 4)' (replace with surfaceY >> 4)" -ForegroundColor Yellow
        } else {
            Write-Host "[OK] $simWorker uses dynamic surface chunk Y (no loadCoord.Y == 4)" -ForegroundColor Green
        }
    }

    # [5/5] Dynamic xUnit verification of NaturalLawWorldgenTests via run_tests_compact.ps1
    if (Test-Path "src/Chimera.Tests/NaturalLawWorldgenTests.cs") {
        Write-Host "[RUN] Executing NaturalLawWorldgenTests..."
        & powershell -ExecutionPolicy Bypass -File "scripts/run_tests_compact.ps1" -Target "src/Chimera.Tests/Chimera.Tests.csproj" -Filter "FullyQualifiedName~NaturalLawWorldgenTests"
        if ($LASTEXITCODE -ne 0) {
            Write-Host "[FAIL] NaturalLawWorldgenTests failed (exit $LASTEXITCODE)" -ForegroundColor Red
            $failed++
        } else {
            Write-Host "[OK] NaturalLawWorldgenTests PASSED" -ForegroundColor Green
        }
    }

    Write-Host "================================================================="
    if ($failed -gt 0) {
        Write-Host "[FAIL] Natural-Law Worldgen Audit found $failed violation(s)." -ForegroundColor Red
        exit 1
    } else {
        Write-Host "[PASS] Natural-Law Worldgen Build-Rule Audit GREEN." -ForegroundColor Green
        exit 0
    }
} finally {
    Pop-Location
}
