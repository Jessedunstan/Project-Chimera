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
. (Join-Path $PSScriptRoot "lib\CsScanUtils.ps1")

Write-Host "=================================================================" -ForegroundColor Cyan
Write-Host " Project Chimera — Machine BS-Detector & Full-Job Fidelity Gate  " -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

# 1. Registry Completeness: Every MaterialId enum entry MUST be registered in MaterialRegistry.cs
Write-Host "`n[1/4] Auditing Full MaterialId Completeness in MaterialRegistry.cs..." -ForegroundColor Yellow
$matIdPath = Join-Path $repoRoot "src\Chimera.Core\Macro\Materials\MaterialId.cs"
$matRegPath = Join-Path $repoRoot "src\Chimera.Core\Macro\Materials\MaterialRegistry.cs"
$matIdText = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $matIdPath)
$matRegText = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $matRegPath)

$matMatches = [regex]::Matches($matIdText, '\b([A-Za-z_][A-Za-z0-9_]*)\s*=\s*\d+')
$checkedMats = 0
foreach ($m in $matMatches) {
    $matName = $m.Groups[1].Value
    if ($matName -in @('Air', 'None', 'Count', 'Max', 'Unknown')) { continue }
    $checkedMats++
    if ($matRegText -notmatch "Register\s*\(\s*new\s+RawMaterialProperties\s*\(\s*MaterialId\.$matName\b") {
        Write-Host "  [FAIL] UNREGISTERED MATERIAL: MaterialId.$matName exists in MaterialId.cs but has ZERO Register(new RawMaterialProperties(...)) entry in MaterialRegistry.cs!" -ForegroundColor Red
        $violations++
    } elseif ($matName -match '^Wood') {
        Write-Host "  [OK] MaterialId.$matName registered in MaterialRegistry.cs" -ForegroundColor Green
    }
}
Write-Host "  [OK] Audited $checkedMats MaterialId entries against MaterialRegistry.cs." -ForegroundColor Green

# 2. Registry Bypass Check: Core & Staging engines must query MaterialRegistry, not hardcode yield ternaries
Write-Host "`n[2/4] Auditing Core & Staging Engines for Hardcoded MaterialId Ternaries..." -ForegroundColor Yellow
$detEnginePath = Join-Path $repoRoot "src\Chimera.Core\Physics\DetonateStructuralJointEngine.cs"
$detEngineText = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $detEnginePath)
if ($detEngineText -notmatch 'MaterialRegistry') {
    Write-Host "  [FAIL] REGISTRY BYPASS: DetonateStructuralJointEngine.cs NEVER queries MaterialRegistry!" -ForegroundColor Red
    $violations++
}
$coreBypassDirs = @(
    (Join-Path $repoRoot "src\Chimera.Core"),
    (Join-Path $repoRoot "src\Staging")
)
foreach ($cbd in $coreBypassDirs) {
    if (-not (Test-Path $cbd)) { continue }
    $cbFiles = Get-ChildItem $cbd -Recurse -File -Filter *.cs | Where-Object { $_.FullName -notmatch "\\(bin|obj|Tests)\\" -and $_.Name -ne "MaterialRegistry.cs" }
    foreach ($cbf in $cbFiles) {
        $cbText = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $cbf.FullName)
        if ($cbText -match '(?:==|!=)\s*MaterialId\.(Wood|Rock|Soil|Metal|Ore|Gem)\w*[^?;\r\n]*\?\s*[0-9]*\.?[0-9]+' -or
            $cbText -match 'MaterialId\.(Wood|Rock|Soil|Metal|Ore|Gem)\w*\s*(?:==|!=)[^?;\r\n]*\?\s*[0-9]*\.?[0-9]+') {
            Write-Host "  [FAIL] HARDCODED TERNARY: $($cbf.Name) hardcodes material properties in a ternary instead of MaterialRegistry!" -ForegroundColor Red
            $violations++
        }
    }
}

# 3 & 4. Full-Tree Presentation Scan: Stretched-Proxy 8x8x8 Voxels & Banned Primitive Meshes across all Presentation C# files
Write-Host "`n[3/4] Auditing all Presentation Scripts for Stretched-Proxy 8x8x8 Voxels..." -ForegroundColor Yellow
$presRoot = Join-Path $repoRoot "src\Chimera.Presentation.Godot\Scripts"
$presFiles = Get-ChildItem $presRoot -Recurse -File -Filter *.cs | Where-Object { $_.FullName -notmatch "\\bin\\|\\obj\\" }
foreach ($pf in $presFiles) {
    $pfText = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $pf.FullName)
    if ($pfText -match '\.[XYZ]\s*(\*\s*0\.125f|/\s*8(\.0)?f?)') {
        Write-Host "  [FAIL] STRETCHED-PROXY FAKERY: $($pf.Name) stretches a single 8x8x8 grid across body dimensions!" -ForegroundColor Red
        $violations++
    }
}

Write-Host "`n[4/4] Auditing all Presentation Scripts for Banned Primitive Meshes (Law IV & X)..." -ForegroundColor Yellow
foreach ($pf in $presFiles) {
    if ($pf.Name -match 'Debug|Gizmo|Wireframe|Preview|Particles|Marquee|Selection|VoxelRig|Limb|Beacon|MiningOverlay|Modal') { continue }
    $pfLines = (Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $pf.FullName)) -split "\r?\n"
    for ($i = 0; $i -lt $pfLines.Count; $i++) {
        if ($pfLines[$i] -match 'new\s+(BoxMesh|SphereMesh|CylinderMesh|PrismMesh|CapsuleMesh)\b' -and $pfLines[$i] -notmatch 'Debug|Gizmo|Wireframe|Preview|Particles|Marquee|Selection') {
            $ctxStart = [Math]::Max(0, $i - 25)
            $ctxText = ($pfLines[$ctxStart..$i] -join "`n")
            $rigStart = [Math]::Max(0, $i - 8)
            $rigText = ($pfLines[$rigStart..$i] -join "`n")
            if ($ctxText -match 'SetupPlacementPreview|PlacementPreview' -or $rigText -match 'void\s+(AddBox|AddVoxelBox)\s*\(') { continue }
            Write-Host "  [FAIL] LAW IV / X VIOLATION: $($pf.Name):L$($i+1) instantiates banned primitive mesh!" -ForegroundColor Red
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
    Write-Host " [PASS] ZERO BS VIOLATIONS: All $checkedMats MaterialId entries registered, real isotropic micro-voxels, zero BoxMesh joints." -ForegroundColor Green
    Write-Host "=================================================================" -ForegroundColor Cyan
}
exit 0
