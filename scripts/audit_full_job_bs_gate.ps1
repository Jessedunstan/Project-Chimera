<#
.SYNOPSIS
    Project Chimera — Deterministic Machine BS-Detector & "Full Job, Always" Fidelity Gate.
.DESCRIPTION
    Audits src/ for the exact LLM bullshit shortcuts exposed in Incident #068 (f3cc712f):
    1. Unregistered MaterialId.Wood* entries missing from MaterialRegistry.cs.
    2. Hardcoded wood/rock yield ternaries bypassing MaterialRegistry in DetonateStructuralJointEngine.cs.
    3. Stretched-proxy 8x8x8 micro-voxel scaling (fullSize * 0.125f) pretending to be isotropic 12.5cm voxels.
    4. Banned primitive BoxMesh / SphereMesh mockups inside DetonateDestructionPresenter.cs (Law IV & X).
    Exits 0 ONLY when 100% of checks pass (zero shortcuts).
#>

param(
    [switch]$Strict = $true
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$violations = 0

Write-Host "=================================================================" -ForegroundColor Cyan
Write-Host " Project Chimera — Machine BS-Detector & Full-Job Fidelity Gate  " -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

# 1. Registry Completeness: Every MaterialId.Wood* enum entry MUST be registered in MaterialRegistry.cs
Write-Host "`n[1/4] Auditing Wood Species Completeness in MaterialRegistry.cs..." -ForegroundColor Yellow
$matIdPath = Join-Path $repoRoot "src\Chimera.Core\Macro\Materials\MaterialId.cs"
$matRegPath = Join-Path $repoRoot "src\Chimera.Core\Macro\Materials\MaterialRegistry.cs"
$matIdText = Get-Content -Raw $matIdPath
$matRegText = Get-Content -Raw $matRegPath

$woodMatches = [regex]::Matches($matIdText, '\b(Wood[A-Za-z0-9_]+)\s*=\s*\d+')
foreach ($m in $woodMatches) {
    $woodName = $m.Groups[1].Value
    if ($matRegText -notmatch "MaterialId\.$woodName\b") {
        Write-Host "  [FAIL] UNREGISTERED WOOD SPECIES: MaterialId.$woodName exists in MaterialId.cs but has ZERO DfMaterialTensor entry in MaterialRegistry.cs!" -ForegroundColor Red
        $violations++
    } else {
        Write-Host "  [OK] MaterialId.$woodName registered in MaterialRegistry.cs" -ForegroundColor Green
    }
}

# 2. Registry Bypass Check: DetonateStructuralJointEngine.cs must query MaterialRegistry, not hardcode yield ternaries
Write-Host "`n[2/4] Auditing DetonateStructuralJointEngine.cs for Hardcoded Wood/Rock Ternaries..." -ForegroundColor Yellow
$detEnginePath = Join-Path $repoRoot "src\Chimera.Core\Physics\DetonateStructuralJointEngine.cs"
$detEngineText = Get-Content -Raw $detEnginePath
if ($detEngineText -notmatch 'MaterialRegistry') {
    Write-Host "  [FAIL] REGISTRY BYPASS: DetonateStructuralJointEngine.cs NEVER queries MaterialRegistry!" -ForegroundColor Red
    $violations++
}
if ($detEngineText -match '==\s*MaterialId\.Wood\w+\s*\?') {
    Write-Host "  [FAIL] HARDCODED TERNARY: DetonateStructuralJointEngine.cs hardcodes wood properties in a ternary instead of MaterialRegistry!" -ForegroundColor Red
    $violations++
}

# 3 & 4. Full-Tree Presentation Scan: Stretched-Proxy 8x8x8 Voxels & Banned Primitive Meshes across all Presentation C# files
Write-Host "`n[3/4] Auditing all Presentation Scripts for Stretched-Proxy 8x8x8 Voxels..." -ForegroundColor Yellow
$presRoot = Join-Path $repoRoot "src\Chimera.Presentation.Godot\Scripts"
$presFiles = Get-ChildItem $presRoot -Recurse -File -Filter *.cs | Where-Object { $_.FullName -notmatch "\\bin\\|\\obj\\" }
foreach ($pf in $presFiles) {
    $pfText = Get-Content -Raw $pf.FullName
    if ($pfText -match '\.[XYZ]\s*(\*\s*0\.125f|/\s*8(\.0)?f?)') {
        Write-Host "  [FAIL] STRETCHED-PROXY FAKERY: $($pf.Name) stretches a single 8x8x8 grid across body dimensions!" -ForegroundColor Red
        $violations++
    }
}

Write-Host "`n[4/4] Auditing all Presentation Scripts for Banned Primitive Meshes (Law IV & X)..." -ForegroundColor Yellow
foreach ($pf in $presFiles) {
    if ($pf.Name -match 'Debug|Gizmo|Wireframe|Preview|Particles|Marquee|Selection|VoxelRig|Limb|Beacon|MiningOverlay|Modal|ApexCavernEcologyPresenter|MechanicalAndMinecartPresenter') { continue }
    $pfLines = Get-Content -Path $pf.FullName
    for ($i = 0; $i -lt $pfLines.Count; $i++) {
        if ($pfLines[$i] -match 'new\s+(BoxMesh|SphereMesh|CylinderMesh)\b' -and $pfLines[$i] -notmatch 'Debug|Gizmo|Wireframe|Preview|Particles|Marquee|Selection') {
            $ctxStart = [Math]::Max(0, $i - 25)
            $ctxText = ($pfLines[$ctxStart..$i] -join "`n")
            if ($ctxText -match 'SetupPlacementPreview|PlacementPreview') { continue }
            Write-Host "  [FAIL] LAW IV / X VIOLATION: $($pf.Name):L$($i+1) instantiates banned primitive mesh (BoxMesh/SphereMesh/CylinderMesh)!" -ForegroundColor Red
            $violations++
        }
    }
}

Write-Host "`n=================================================================" -ForegroundColor Cyan
if ($violations -gt 0) {
    Write-Host " [VETO / FAIL] Machine BS-Detector caught $violations active violation(s)!" -ForegroundColor Red
    Write-Host " Offending chat MUST fix all $violations violations before claiming completion." -ForegroundColor Red
    Write-Host "=================================================================" -ForegroundColor Cyan
    if ($Strict) { exit 1 }
} else {
    Write-Host " [PASS] ZERO BS VIOLATIONS: All wood species registered, real isotropic micro-voxels, zero BoxMesh joints." -ForegroundColor Green
    Write-Host "=================================================================" -ForegroundColor Cyan
}
exit 0
