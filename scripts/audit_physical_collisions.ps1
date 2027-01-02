<#
.SYNOPSIS
    Project Chimera - Automated Physical Collision & Hitscan-Fake Auditor.
    Enforces Law III (Definition of Done: Physical Collision Compliance) and
    Law IX (Embodied Agency & Universal Kinematic Collision).
.DESCRIPTION
    Scans C# source code across src/ (targeting src/Chimera.Presentation.Godot/Scripts/) for:
    1. Disabled CollisionShapes (CollisionShape*.Disabled = true) outside explicit death/ragdoll/cleanup paths.
    2. Simulation step calls passing voxelVolume: null or gravity: 0.0f in Scripts/.
    3. Godot-only StaticBody3D/CharacterBody3D/RigidBody3D and Shape3D colliders without MainWorld.HeroPhysics.cs / AabbVoxelCollider wiring.
    4. VoxelRaycast.Cast hitscan-before-projectile shortcuts inside TryHandleArcaneSpellCastInput.
    5. Hardcoded floor/ground/surface/arena Y clamping (Position = new ...(_floorY|_groundY|_surfaceY|_arenaCenter.Y)) in Scripts/.
    6. Unused IVoxelVolume/IRadialVoxelVolume/VoxelWorld parameters in Core Step* methods.
    7. Core creature engines missing CreatureEcologyVitality (comment/string-stripped).
#>
param(
    [string]$TargetDir = "src",
    [switch]$WarnOnly = $false,
    [switch]$Detailed = $true,
    [string]$BaselineAllowlistPath = ""
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$scanRoot = if ([System.IO.Path]::IsPathRooted($TargetDir)) { $TargetDir } else { Join-Path $repoRoot $TargetDir }
$scriptsRoot = Join-Path $scanRoot "Chimera.Presentation.Godot\Scripts"
if (-not (Test-Path $scriptsRoot) -and (Test-Path $scanRoot) -and ($scanRoot -match "Scripts$")) {
    $scriptsRoot = $scanRoot
}

Write-Host "=================================================================" -ForegroundColor Cyan
Write-Host " Project Chimera: Physical Collision & Hitscan-Fake Auditor      " -ForegroundColor Cyan
Write-Host " Scanning directory: $scriptsRoot                                " -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

if (-not (Test-Path $scriptsRoot)) {
    Write-Host "Target Scripts directory not found: $scriptsRoot" -ForegroundColor Red
    exit 1
}

$allowlist = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
if ($BaselineAllowlistPath -and (Test-Path $BaselineAllowlistPath)) {
    Get-Content -Path $BaselineAllowlistPath -Encoding UTF8 | ForEach-Object {
        $trimmed = $_.Trim()
        if ($trimmed -and -not $trimmed.StartsWith("#")) {
            [void]$allowlist.Add($trimmed)
        }
    }
}

$csFiles = Get-ChildItem -Path $scriptsRoot -Recurse -Filter "*.cs" | Where-Object {
    $_.FullName -notmatch "\\bin\\|\\obj\\|\\\.godot\\"
} | Sort-Object FullName

$heroPhysicsPath = Join-Path $scriptsRoot "World\MainWorld.HeroPhysics.cs"
$heroPhysicsText = if (Test-Path $heroPhysicsPath) { Get-Content -Path $heroPhysicsPath -Raw -Encoding UTF8 } else { "" }

$violations = [System.Collections.Generic.List[PSCustomObject]]::new()
$allowlistedCount = 0

function Add-Violation {
    param(
        [string]$Category,
        [string]$Severity,
        [string]$RelPath,
        [int]$LineNumber,
        [string]$Snippet,
        [string]$Fix,
        [string]$Implication
    )
    $key1 = "${RelPath}:${LineNumber}"
    $key2 = "${RelPath}:${Category}"
    if ($allowlist.Contains($key1) -or $allowlist.Contains($key2)) {
        $script:allowlistedCount++
        return
    }
    $script:violations.Add([PSCustomObject]@{
        Category    = $Category
        Severity    = $Severity
        File        = $RelPath
        Line        = $LineNumber
        Snippet     = $Snippet
        Fix         = $Fix
        Implication = $Implication
    })
}

. (Join-Path $PSScriptRoot "lib\CsScanUtils.ps1")

# [1/7] Disabled CollisionShapes (outside death/ragdoll/cleanup)
Write-Host "`n[1/7] Auditing CollisionShape.Disabled = true in Scripts/..." -ForegroundColor Yellow
foreach ($file in $csFiles) {
    $rel = $file.FullName.Substring($repoRoot.Length).TrimStart('\')
    $raw = Get-Content -Path $file.FullName -Raw -Encoding UTF8
    if ([string]::IsNullOrWhiteSpace($raw)) { continue }
    $lines = (Strip-CsCommentsAndStrings $raw) -split "\r?\n"
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match "CollisionShape\w*\.Disabled\s*=\s*true") {
            $ctxStart = [Math]::Max(0, $i - 3)
            $ctxEnd = [Math]::Min($lines.Count - 1, $i + 3)
            $ctx = ($lines[$ctxStart..$ctxEnd] -join "`n")
            if ($ctx -match "(?i)\b(death|dead|ragdoll|cleanup|dispose|corpse|despawn)\b") {
                continue
            }
            Add-Violation -Category "Disabled CollisionShape" -Severity "CRITICAL (Law III / Law IX)" `
                -RelPath $rel -LineNumber ($i + 1) -Snippet $lines[$i].Trim() `
                -Fix "Keep solid/creature CollisionShapes active or route mutual collision through AabbVoxelCollider + MainWorld.HeroPhysics.cs." `
                -Implication "Entities or mobile decks pass straight through Hero, projectiles, and world geometry."
        }
    }
}

# [2/7] voxelVolume: null or gravity: 0.0f passed into simulation steps
Write-Host "[2/7] Auditing voxelVolume: null / gravity: 0.0f sim step shortcuts..." -ForegroundColor Yellow
foreach ($file in $csFiles) {
    $rel = $file.FullName.Substring($repoRoot.Length).TrimStart('\')
    $raw = Get-Content -Path $file.FullName -Raw -Encoding UTF8
    if ([string]::IsNullOrWhiteSpace($raw)) { continue }
    $lines = (Strip-CsCommentsAndStrings $raw) -split "\r?\n"
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match "voxelVolume:\s*null" -or $line -match "gravity:\s*0(?:\.0+)?f\b") {
            Add-Violation -Category "Uncollided / Zero-Gravity Sim Step" -Severity "CRITICAL (Law IX)" `
                -RelPath $rel -LineNumber ($i + 1) -Snippet $line.Trim() `
                -Fix "Pass authoritative VoxelWorld and non-zero physical gravity (e.g. -9.81f) into simulation steps." `
                -Implication "Creatures float or tunnel through solid terrain without voxel collision."
        }
    }
}

# [3/7] Godot-only StaticBody3D / Body3D / Shape3D collider theater without HeroPhysics / AabbVoxelCollider wiring
Write-Host "[3/7] Auditing Godot-only Body3D / Shape3D without AabbVoxelCollider/HeroPhysics..." -ForegroundColor Yellow
foreach ($file in $csFiles) {
    $rel = $file.FullName.Substring($repoRoot.Length).TrimStart('\')
    $raw = Get-Content -Path $file.FullName -Raw -Encoding UTF8
    if ([string]::IsNullOrWhiteSpace($raw)) { continue }
    $clean = Strip-CsCommentsAndStrings $raw
    $stem = [System.IO.Path]::GetFileNameWithoutExtension($file.Name)
    $hasCoreWiring = ($clean -match "\b(AabbVoxelCollider|KinematicBodyState)\b") -and ($heroPhysicsText -match [regex]::Escape($stem))
    if ($hasCoreWiring) { continue }

    $lines = $clean -split "\r?\n"
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match "\bnew\s+(StaticBody3D|CharacterBody3D|RigidBody3D|BoxShape3D|SphereShape3D|CapsuleShape3D|CylinderShape3D|ConvexPolygonShape3D|ConcavePolygonShape3D)\b") {
            Add-Violation -Category "Godot-Only Collider Theater" -Severity "HIGH (Law III / Law IX)" `
                -RelPath $rel -LineNumber ($i + 1) -Snippet $lines[$i].Trim() `
                -Fix "Back collider geometry with Core AabbVoxelCollider collision and MainWorld.HeroPhysics.cs stepping." `
                -Implication "Godot physics shapes diverge from Core voxel simulation; Hero and Core projectiles desync."
        }
    }
}

# [4/7] VoxelRaycast.Cast inside TryHandleArcaneSpellCastInput (hitscan-before-projectile fake)
Write-Host "[4/7] Auditing TryHandleArcaneSpellCastInput for VoxelRaycast.Cast hitscan fakes..." -ForegroundColor Yellow
foreach ($file in $csFiles) {
    $rel = $file.FullName.Substring($repoRoot.Length).TrimStart('\')
    $raw = Get-Content -Path $file.FullName -Raw -Encoding UTF8
    if ([string]::IsNullOrWhiteSpace($raw)) { continue }
    $lines = (Strip-CsCommentsAndStrings $raw) -split "\r?\n"
    $inMethod = $false
    $braceDepth = 0
    $sawOpeningBrace = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if (-not $inMethod) {
            if ($line -match "TryHandleArcaneSpellCastInput\s*\(") {
                $inMethod = $true
                $braceDepth = 0
                $sawOpeningBrace = $false
            }
        }
        if ($inMethod) {
            $opens = ([regex]::Matches($line, "\{")).Count
            $closes = ([regex]::Matches($line, "\}")).Count
            if ($opens -gt 0) { $sawOpeningBrace = $true }
            $braceDepth += ($opens - $closes)

            if ($line -match "VoxelRaycast\.Cast\s*\(") {
                Add-Violation -Category "Hitscan-Before-Projectile Fake" -Severity "CRITICAL (Law III / Law IX)" `
                    -RelPath $rel -LineNumber ($i + 1) -Snippet $line.Trim() `
                    -Fix "Spawn a physical projectile entity that travels and collides per 60Hz tick against VoxelWorld & creatures; remove instant VoxelRaycast.Cast on cast." `
                    -Implication "Instantaneous hitscan mutates terrain/targets before the projectile arrives."
            }

            if ($sawOpeningBrace -and $braceDepth -le 0) {
                $inMethod = $false
            }
        }
    }
}

# [5/7] Hardcoded Position = new ...(_floorY|_groundY|_surfaceY|_arenaCenter.Y) or Mathf.Max floor clamp in Scripts/
Write-Host "[5/7] Auditing hardcoded _floorY / _groundY / _surfaceY / _arenaCenter.Y position clamping..." -ForegroundColor Yellow
foreach ($file in $csFiles) {
    $rel = $file.FullName.Substring($repoRoot.Length).TrimStart('\')
    $raw = Get-Content -Path $file.FullName -Raw -Encoding UTF8
    if ([string]::IsNullOrWhiteSpace($raw)) { continue }
    $lines = (Strip-CsCommentsAndStrings $raw) -split "\r?\n"
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match "(?:Global)?Position\s*=\s*new\s+[^;\r\n]*\b(_floorY|_groundY|_surfaceY|_arenaCenter\.Y)\b" -or
            $line -match "Mathf?\.Max\s*\([^;\r\n]*\b(_floorY|_groundY|_surfaceY|_arenaCenter\.Y)\b") {
            Add-Violation -Category "Hardcoded Floor/Arena Y Clamp" -Severity "HIGH (Law V / Law IX)" `
                -RelPath $rel -LineNumber ($i + 1) -Snippet $line.Trim() `
                -Fix "Step entity kinematics via AabbVoxelCollider against VoxelWorld instead of pinning Y to _floorY or _arenaCenter.Y." `
                -Implication "Bypasses gravity, terrain elevation, slopes, and voxel destruction beneath entities."
        }
    }
}

# [6/7] Unused IVoxelVolume / IRadialVoxelVolume / VoxelWorld parameter in Core Step* methods (per-method scope)
Write-Host "[6/7] Auditing Chimera.Core for unused voxel volume parameters in Step* methods..." -ForegroundColor Yellow
$coreRoot = Join-Path $repoRoot "src\Chimera.Core"
if (Test-Path $coreRoot) {
    $coreFiles = Get-ChildItem -Path $coreRoot -Recurse -Filter "*.cs" -File | Where-Object { $_.FullName -notmatch "\\(obj|bin)\\" }
    foreach ($cf in $coreFiles) {
        $raw = Get-Content -Path $cf.FullName -Raw -Encoding UTF8
        if ([string]::IsNullOrWhiteSpace($raw)) { continue }
        $clean = Strip-CsCommentsAndStrings $raw
        $matches = [regex]::Matches($clean, "(?<=[(,]\s*)(?:in\s+|out\s+|ref\s+)?(?:IVoxelVolume|IRadialVoxelVolume|VoxelWorld)\??\s+([a-zA-Z_][a-zA-Z0-9_]*)(?:\s*=\s*(?:null|default))?\s*(?=[,)])")
        foreach ($m in $matches) {
            $paramName = $m.Groups[1].Value
            $bodyStart = $clean.IndexOf('{', $m.Index)
            $arrowStart = $clean.IndexOf('=>', $m.Index)
            $semiBefore = $clean.IndexOf(';', $m.Index)
            if ($arrowStart -ge 0 -and ($bodyStart -lt 0 -or $arrowStart -lt $bodyStart) -and ($semiBefore -lt 0 -or $arrowStart -lt $semiBefore)) {
                $exprEnd = if ($semiBefore -ge 0) { $semiBefore } else { $clean.Length - 1 }
                $methodBody = $clean.Substring($arrowStart, ($exprEnd - $arrowStart) + 1)
            } elseif ($bodyStart -ge 0 -and ($semiBefore -lt 0 -or $bodyStart -lt $semiBefore)) {
                $depth = 0
                $bodyEnd = $bodyStart
                for ($p = $bodyStart; $p -lt $clean.Length; $p++) {
                    $ch = $clean[$p]
                    if ($ch -eq '{') { $depth++ }
                    elseif ($ch -eq '}') {
                        $depth--
                        if ($depth -eq 0) { $bodyEnd = $p; break }
                    }
                }
                $methodBody = $clean.Substring($bodyStart, ($bodyEnd - $bodyStart) + 1)
            } else { continue }
            $occ = ([regex]::Matches($methodBody, "\b" + [regex]::Escape($paramName) + "\b")).Count
            if ($occ -eq 0) {
                $rel = $cf.FullName.Substring($repoRoot.Length).TrimStart('\')
                $lineNum = ($clean.Substring(0, $m.Index) -split "\r?\n").Count
                Add-Violation -Category "Unused IVoxelVolume Parameter" -Severity "CRITICAL (Law III / Law IX)" `
                    -RelPath $rel -LineNumber $lineNum -Snippet "IVoxelVolume? $paramName (0 uses in method body)" `
                    -Fix "Actually use $paramName inside the Core simulation step to resolve solid voxel collision." `
                    -Implication "Accepting IVoxelVolume? and ignoring it creates fake collision while entities fall through the ground."
            }
        }
    }
}

# [7/7] Sim-Presentation Creature Vitality & Bone-Movement Parity Gate
Write-Host "[7/7] Auditing Core creature engines for CreatureEcologyVitality (Needs/Genetics/DayNight)..." -ForegroundColor Yellow
$creatureEnginePaths = @(
    "src\Chimera.Core\Ecology\Kinematics\CentipedeKinematicsEngine.cs",
    "src\Chimera.Core\Ecology\Behavior\DropbugAmbushEngine.cs",
    "src\Chimera.Core\Ecology\Kinematics\VultureKinematicsAndHarpoonEngine.cs",
    "src\Chimera.Core\Ecology\Behavior\ScavengerTribeAndBallisticsEngine.cs",
    "src\Chimera.Core\Ecology\MarineEcologyEngine.cs",
    "src\Chimera.Core\Ecology\SkyCreatureEcologyEngine.cs",
    "src\Chimera.Core\Ecology\AllometricWyvernEngine.cs",
    "src\Chimera.Core\Macro\Beasts\DfBeastSimulationEngine.cs"
)
foreach ($relC in $creatureEnginePaths) {
    $fullC = Join-Path $repoRoot $relC
    if (Test-Path $fullC) {
        $rawC = Get-Content -Path $fullC -Raw -Encoding UTF8
        $cleanC = Strip-CsCommentsAndStrings $rawC
        if ($cleanC -notmatch "\bCreatureEcologyVitality\b") {
            Add-Violation -Category "Missing Creature Ecology Vitality" -Severity "HIGH (Law III / Whole-System Parity)" `
                -RelPath $relC -LineNumber 1 -Snippet "Missing CreatureEcologyVitality" `
                -Fix "Wire CreatureEcologyVitality (Genetics, Needs, Day/Night, Food-Web) into this Core creature engine." `
                -Implication "Creature lacks simulation-layer genetics, needs, day/night circadian phase, and food-web state."
        }
    }
}

Write-Host "`n=================================================================" -ForegroundColor Cyan
Write-Host " PHYSICAL COLLISION AUDIT SUMMARY                                " -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

$byCategory = $violations | Group-Object -Property Category | Sort-Object Name
foreach ($g in $byCategory) {
    Write-Host ("  - {0}: {1}" -f $g.Name, $g.Count) -ForegroundColor Yellow
}
if ($allowlistedCount -gt 0) {
    Write-Host ("  - Allowlisted baseline entries: {0}" -f $allowlistedCount) -ForegroundColor DarkGray
}
Write-Host ("  TOTAL VIOLATIONS: {0}" -f $violations.Count) -ForegroundColor $(if ($violations.Count -eq 0) { "Green" } else { "Red" })

if ($Detailed -and $violations.Count -gt 0) {
    Write-Host ""
    foreach ($v in $violations) {
        Write-Host "[$($v.Severity)] $($v.Category) at $($v.File):$($v.Line)" -ForegroundColor Yellow
        Write-Host "   Code:        $($v.Snippet)" -ForegroundColor Gray
        Write-Host "   Fix:         $($v.Fix)" -ForegroundColor White
        Write-Host "   Implication: $($v.Implication)" -ForegroundColor DarkGray
    }
}

if ($violations.Count -gt 0 -and -not $WarnOnly) {
    exit 1
}
exit 0
