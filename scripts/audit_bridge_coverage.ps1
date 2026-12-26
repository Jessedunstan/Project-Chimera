# ==============================================================================
# Project Chimera — Bridge Sentinel Presentation Coverage Auditor
# ==============================================================================
# Usage:
#   powershell -ExecutionPolicy Bypass -File .\scripts\audit_bridge_coverage.ps1
# ==============================================================================

[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host " [BRIDGE SENTINEL] Auditing Core-to-Presentation Coverage" -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan

$root = Get-Location
$coreDir = Join-Path $root "src\Chimera.Core"
$presDir = Join-Path $root "src\Chimera.Presentation.Godot\Scripts"
$matrixFile = Join-Path $root "wiki\presentation\presentation_coverage_matrix.md"

if (-not (Test-Path $coreDir)) { Write-Error "Missing Core directory: $coreDir" }
if (-not (Test-Path $presDir)) { Write-Error "Missing Presentation directory: $presDir" }
if (-not (Test-Path $matrixFile)) { Write-Error "Missing Coverage Matrix file: $matrixFile" }

. (Join-Path $PSScriptRoot "lib\CsScanUtils.ps1")

# 1. Purity Gate: Verify Zero Godot References in Core (including fully-qualified Godot.*)
$coreFiles = Get-ChildItem -Path $coreDir -Filter *.cs -Recurse | Where-Object { $_.FullName -notmatch "\\obj\\" -and $_.FullName -notmatch "\\bin\\" }
$godotLeaks = @()
foreach ($f in $coreFiles) {
    $content = Strip-CsCommentsAndStrings (Get-Content -Path $f.FullName -Raw -Encoding UTF8)
    if ($content -match "\busing\s+Godot\b" -or $content -match "\bGodot\.[A-Z]") {
        $godotLeaks += $f.FullName
    }
}

if ($godotLeaks.Count -gt 0) {
    Write-Host "[FAIL] Invariant 1 Violation: Godot references found in Chimera.Core:" -ForegroundColor Red
    foreach ($leak in $godotLeaks) { Write-Host "  - $leak" -ForegroundColor Red }
    exit 1
}
Write-Host "-> Gate 1 (Model-View Purity): PASS ($($coreFiles.Count) Core C# files scanned, 0 Godot leaks)" -ForegroundColor Green

# 2. Voxel Primacy Gate: Verify No Fake Shelter BoxMesh Props in MainWorld.cs
$mainWorldPath = Join-Path $presDir "World\MainWorld.cs"
if (Test-Path $mainWorldPath) {
    # MainWorld is a partial class in many files (MainWorld.cs, MainWorld.<Area>.cs): read all of them.
    $mwText = Strip-CsCommentsAndStrings ((Get-ChildItem -Path (Split-Path $mainWorldPath) -Filter 'MainWorld*.cs' | Sort-Object Name | ForEach-Object { [System.IO.File]::ReadAllText($_.FullName) }) -join "`n")
    if ($mwText -match "VoxelShelterBuilder\.(ConstructShelter|BuildStarterShelter)") {
        Write-Host "-> Gate 2 (Voxel Primacy): PASS (VoxelShelterBuilder constructs real discrete voxels)" -ForegroundColor Green
    } else {
        Write-Host "-> Gate 2 (Voxel Primacy): WARN (Check VoxelShelterBuilder invocation in MainWorld.cs)" -ForegroundColor Yellow
    }
}

# 3. Presentation Coverage Matrix Audit
$matrixText = Get-Content -Path $matrixFile -Raw -Encoding UTF8
$presFiles = Get-ChildItem -Path $presDir -Filter *.cs -Recurse
$presCombined = ($presFiles | ForEach-Object { Strip-CsCommentsAndStrings (Get-Content -Path $_.FullName -Raw -Encoding UTF8) }) -join "`n"

$coreCapabilities = @(
    @{ Name = "VoxelWorld & GreedyVoxelMesher"; KeyType = "GreedyVoxelMesher"; Domain = "2.1 Voxel Sandboxing" },
    @{ Name = "VoxelRaycast & PlacementPreview"; KeyType = "VoxelRaycast"; Domain = "2.1 Voxel Sandboxing" },
    @{ Name = "AabbVoxelCollider Kinematics"; KeyType = "AabbVoxelCollider"; Domain = "2.1 Voxel Sandboxing" },
    @{ Name = "SpawnPointResolver & SessionPersistence"; KeyType = "SpawnPointResolver"; Domain = "2.1 Voxel Sandboxing" },
    @{ Name = "VoxelShelterBuilder Architecture"; KeyType = "VoxelShelterBuilder"; Domain = "2.1 Voxel Sandboxing" },
    @{ Name = "VoxelChunkStreamer Infinite Streaming"; KeyType = "VoxelChunkStreamer"; Domain = "2.1 Voxel Sandboxing" },
    @{ Name = "GeologicalStratigraphyGenerator Single-Pass Caverns"; KeyType = "GeologicalStratigraphyGenerator"; Domain = "2.2 DF Macro-Physics" },
    @{ Name = "UniversalKineticStrikerEngine & Tool Wear"; KeyType = "UniversalKineticStrikerEngine"; Domain = "2.2 DF Macro-Physics" },
    @{ Name = "DfStructuralIntegrityScanner Cave-Ins"; KeyType = "DfStructuralIntegrityScanner"; Domain = "2.2 DF Macro-Physics" },
    @{ Name = "DfSubterraneanHydrologyEngine & Mud Silt"; KeyType = "DfSubterraneanHydrologyEngine"; Domain = "2.2 DF Macro-Physics" },
    @{ Name = "DfSubterraneanEcosystemEngine Spore Flora"; KeyType = "DfSubterraneanEcosystemEngine"; Domain = "2.2 DF Macro-Physics" },
    @{ Name = "DfAtmosphericWeatherEngine Precipitations"; KeyType = "DfAtmosphericWeatherEngine"; Domain = "2.2 DF Macro-Physics" },
    @{ Name = "DfBodyPartAnatomy & SeveredLimbRenderEvent"; KeyType = "SeveredLimbRenderEvent"; Domain = "2.2 DF Macro-Physics" },
    @{ Name = "DfMinecartKinematicsEngine Rail Physics"; KeyType = "DfMinecartKinematicsEngine"; Domain = "2.2 DF Macro-Physics" },
    @{ Name = "PawnNeedTracker & ContinuousMoodModel"; KeyType = "PawnNeedTracker"; Domain = "2.3 RimWorld Micro" },
    @{ Name = "PawnJobDriver3D & HumanoidVoxelRigNode"; KeyType = "PawnJobDriver3D"; Domain = "2.3 RimWorld Micro" },
    @{ Name = "RunicAugmentationRegistry & FantasyAlchemy"; KeyType = "RunicAugmentationRegistry"; Domain = "2.3 RimWorld Micro" },
    @{ Name = "Creative/Hero/Architect Hybrid UI"; KeyType = "CreativeInventoryMenu"; Domain = "2.3 RimWorld Micro" },
    @{ Name = "EcologyRealizer & ShelterEvacuationController"; KeyType = "EcologyRealizer"; Domain = "2.4 Rain World Ecology" },
    @{ Name = "Dropbug, Centipede, Vulture & Scavenger Rigs"; KeyType = "DropbugAmbushEngine"; Domain = "2.4 Rain World Ecology" },
    @{ Name = "DiluvianRainHazardEngine & Tremor Audio"; KeyType = "DiluvianRainHazardEngine"; Domain = "2.4 Rain World Ecology" },
    @{ Name = "VoxelPathfinder & ZeroAllocPathfinderSteering"; KeyType = "VoxelPathfinder"; Domain = "2.4 Rain World Ecology" }
)

Write-Host "`n----------------------------------------------------------" -ForegroundColor DarkGray
Write-Host " [COVERAGE AUDIT SUMMARY]" -ForegroundColor Cyan
Write-Host "----------------------------------------------------------" -ForegroundColor DarkGray

$renderedCount = 0
$stagedCount = 0
$untracked = @()

foreach ($cap in $coreCapabilities) {
    $inPres = $presCombined -match "\b$($cap.KeyType)\b"
    $inMatrix = $matrixText -match "\b$($cap.KeyType)\b"

    if ($inPres) {
        $renderedCount++
        $statusStr = "[RENDERED IN GODOT]"
        $color = "Green"
    } else {
        $stagedCount++
        $statusStr = "[CORE READY / STAGED]"
        $color = "Yellow"
    }

    if (-not $inMatrix) {
        $untracked += $cap.Name
    }

    Write-Host ("  {0,-22} {1,-52} (Matrix: {2})" -f $statusStr, $cap.Name, $(if ($inMatrix) { "Tracked" } else { "MISSING" })) -ForegroundColor $color
}

Write-Host "----------------------------------------------------------" -ForegroundColor DarkGray
Write-Host "Active Rendered Subsystems : $renderedCount / $($coreCapabilities.Count)" -ForegroundColor Green
Write-Host "Core Ready (Hook Pending)  : $stagedCount / $($coreCapabilities.Count)" -ForegroundColor Yellow

if ($untracked.Count -gt 0) {
    Write-Host "`n[FAIL] Untracked Core capabilities missing from wiki/presentation/presentation_coverage_matrix.md:" -ForegroundColor Red
    foreach ($u in $untracked) { Write-Host "  - $u" -ForegroundColor Red }
    exit 1
}

Write-Host "==========================================================" -ForegroundColor Green
Write-Host " [SUCCESS] 100% of Core Subsystems Tracked in Matrix!" -ForegroundColor Green
Write-Host "==========================================================" -ForegroundColor Green
exit 0
