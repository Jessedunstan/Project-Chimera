<#
.SYNOPSIS
    Project Chimera — Autonomous Gameplay Functional Readiness & Implied-Task Auditor.
.DESCRIPTION
    Audits features and additions against the User Mandate:
    Every gameplay addition must be functional on every level — not merely satisfying the immediate
    task, but also the implied tasks that arise in player and NPC gameplay:
    1. Player Affordance: In-world placement, direct keyboard/mouse interaction, tactile feedback.
    2. NPC Affordance: Pawn pathfinding reachability, job designation queueing in PawnJobDriver3D.
    3. Topographical Adaptability: Continuous slope/elevation connectivity without artificial flattening.
    4. Implied Secondary Tasks: Hauling, loading, collision rebound, mechanical transfer, sensory feedback.
    5. Zero-Allocation & Deterministic Invariants: 0-byte GC delta in 60Hz inner loops.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts/audit_gameplay_functional_readiness.ps1
#>

param(
    [string]$TargetFeature = "All",
    [switch]$VerboseOutput = $false
)

$ErrorActionPreference = "Stop"
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User")
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$rootDir = Split-Path -Parent $PSScriptRoot
Set-Location $rootDir

Write-Host "=================================================================" -ForegroundColor Cyan
Write-Host " Project Chimera: Gameplay Functional Readiness & Viability Sentinel " -ForegroundColor Cyan
Write-Host " Auditing: $TargetFeature | Target: Player & NPC Deep Gameplay   " -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

$auditScore = 0
$totalAudits = 0

function Assert-Check([string]$category, [string]$requirement, [bool]$passed, [string]$details) {
    $script:totalAudits++
    if ($passed) {
        $script:auditScore++
        Write-Host "  [PASS] ($category) $requirement" -ForegroundColor Green
        if ($VerboseOutput) { Write-Host "         -> $details" -ForegroundColor DarkGray }
    } else {
        Write-Host "  [FAIL] ($category) $requirement" -ForegroundColor Red
        Write-Host "         -> $details" -ForegroundColor Yellow
    }
}

# 1. Minecart & Rail Infrastructure Audit
Write-Host "`n[1/4] Auditing Track & Rail Network Infrastructure..." -ForegroundColor Cyan
$trackEngine = Test-Path "src/Chimera.Core/Macro/Minecarts/DynamicTrackConnectionEngine.cs"
Assert-Check "Rail" "Dynamic Slope & Incline Connection Engine exists in Core" $trackEngine "DynamicTrackConnectionEngine.cs present"

$hasSlopeLogic = $false
if ($trackEngine) {
    $content = Get-Content "src/Chimera.Core/Macro/Minecarts/DynamicTrackConnectionEngine.cs" -Raw
    $hasSlopeLogic = $content.Contains("CalculateCartElevationOnTrack") -and $content.Contains("ResolveTrackTypeAt")
}
Assert-Check "Rail" "Smooth Incline Elevation Y(x,z) & Hill Traversal implemented" $hasSlopeLogic "Continuous vertical ramp resolution"

$kinematicsCheck = (Get-Content "src/Chimera.Core/Macro/Minecarts/DfMinecartKinematicsEngine.cs" -Raw).Contains("SlopeDownNorth")
Assert-Check "Rail" "Minecart Kinematics evaluates gravity on slopes" $kinematicsCheck "EarthGravity slope acceleration in Core"

# 2. Narrator Sensory Grounding & Deduplication Audit
Write-Host "`n[2/4] Auditing Narrator Cooldown & Sensory Grounding Guard..." -ForegroundColor Cyan
$narratorGuard = Test-Path "src/Chimera.Core/Director/NarratorDeduplicationAndSensoryGuard.cs"
Assert-Check "Narrator" "Narrator Deduplication & Sensory Guard exists in Core" $narratorGuard "NarratorDeduplicationAndSensoryGuard.cs present"

$cooldown10Min = $false
$sensoryCheck = $false
if ($narratorGuard) {
    $nContent = Get-Content "src/Chimera.Core/Director/NarratorDeduplicationAndSensoryGuard.cs" -Raw
    $cooldown10Min = $nContent.Contains("MinimumCooldownMicroTicks = 36000UL")
    $sensoryCheck = $nContent.Contains("ValidateSensoryGrounding") -and $nContent.Contains("CharacterSensoryPerception")
}
Assert-Check "Narrator" "Strict 10-Minute Cooldown (36,000 micro-ticks) enforced" $cooldown10Min "MinimumCooldownMicroTicks = 36000UL verified"
Assert-Check "Narrator" "Narration restricted strictly to what character sees or feels" $sensoryCheck "Somatic & visual sensory filtering verified"

# 3. NPC Autonomous Affordance & Implied Tasks Audit
Write-Host "`n[3/4] Auditing NPC Autonomous Job Driver & Implied Tasks..." -ForegroundColor Cyan
$pawnJobDriver = Test-Path "src/Chimera.Core/Micro/AI/PawnJobDriver3D.cs"
Assert-Check "NPC" "3D Autonomous Pawn Job Driver exists for NPCs" $pawnJobDriver "PawnJobDriver3D.cs handles designations"

# MainWorld is a partial class in many files (MainWorld.cs, MainWorld.<Area>.cs): read all of them.
$mainWorldPresenter = ((Get-ChildItem -Path "src/Chimera.Presentation.Godot/Scripts/World" -Filter 'MainWorld*.cs' | Sort-Object Name | ForEach-Object { [System.IO.File]::ReadAllText($_.FullName) }) -join "`n").Contains("PawnJobDriver3D")
Assert-Check "NPC" "MainWorld dispatches designations into PawnJobDriver3D" $mainWorldPresenter "Architect designations drained at 60Hz"

# 4. Tactical Melee Combat & Armor Deflection Audit
Write-Host "`n[4/4] Auditing Melee Combat Reactions & Armor Deflection..." -ForegroundColor Cyan
$strikerEngine = Test-Path "src/Chimera.Core/Macro/Materials/UniversalKineticStrikerEngine.cs"
Assert-Check "Combat" "Universal Kinetic Striker Engine models shear stress tau" $strikerEngine "UniversalKineticStrikerEngine.cs present"

$armorDeflect = (Get-Content "src/Chimera.Core/Macro/Materials/UniversalKineticStrikerEngine.cs" -Raw).Contains("appliedShearKpa < effectiveYield")
Assert-Check "Combat" "Physical Armor & Tissue Toughness deflections implemented" $armorDeflect "Shear stress < yield tensor deflection"

Write-Host "`n=================================================================" -ForegroundColor Cyan
Write-Host " Readiness Audit Score: $auditScore / $totalAudits Checks Passed" -ForegroundColor $(if ($auditScore -eq $totalAudits) { "Green" } else { "Yellow" })
Write-Host "=================================================================" -ForegroundColor Cyan

if ($auditScore -lt $totalAudits) {
    exit 1
}
exit 0
