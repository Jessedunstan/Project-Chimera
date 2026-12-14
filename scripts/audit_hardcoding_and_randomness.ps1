<#
.SYNOPSIS
    Project Chimera - Automated Hardcoding, Determinism & Anti-RNG Auditor.
    Enforces Law I (Discrete 60Hz tick determinism), Law IV (Voxel primacy),
    and Law V (Zero hardcoding & continuous slider governance).
.DESCRIPTION
    Scans C# source code across src/Chimera.Core and src/Staging for:
    1. Unseeded / Non-deterministic Random generators (System.Random, Random.Shared).
    2. Rigid hardcoded combat/locomotion cooldown timers that bypass continuous fatigue sliders.
    3. Banned primitive mesh mockups (BoxMesh, CylinderMesh) masquerading as architecture.
    4. Hardcoded coordinate exclusions or magic spatial boxes.
#>
param(
    [string]$TargetDir = "src",
    [switch]$Detailed = $true
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

Write-Host "=================================================================" -ForegroundColor Cyan
Write-Host " Project Chimera: Automated Hardcoding & Determinism Auditor     " -ForegroundColor Cyan
Write-Host " Scanning directory: $TargetDir                                  " -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

$violations = @()

# 1. Audit Non-Deterministic Random Number Generators
Write-Host "`n[1/4] Auditing Non-Deterministic RNGs (System.Random / Random.Shared)..." -ForegroundColor Yellow
$rngFiles = Get-ChildItem -Path $TargetDir -Recurse -Filter "*.cs" | Where-Object { 
    $_.FullName -notmatch "bin|obj|\.godot|Tests|tools" 
}

foreach ($file in $rngFiles) {
    $content = Get-Content -Path $file.FullName -Raw
    $lines = Get-Content -Path $file.FullName
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match "new\s+Random\s*\(" -or $line -match "Random\.Shared" -or ($line -match "\bRandom\b" -and $line -match "Next\(" -and $line -notmatch "NextGaussian|NextPrng|NextFloat01")) {
            $violations += [PSCustomObject]@{
                Category = "Non-Deterministic RNG"
                Severity = "CRITICAL (Law I Violation)"
                File = $file.FullName.Replace((Get-Location).Path + "\", "")
                Line = $i + 1
                Snippet = $line.Trim()
                Fix = "Replace with deterministic SplitMix64 / hash PRNG seeded by (LineageHash ^ WorldSeed ^ Tick)."
                Implication = "Causes multiplayer desyncs and breaks 60Hz deterministic replays."
            }
        }
    }
}

# 2. Audit Rigid Discrete Cooldown Timers
Write-Host "[2/4] Auditing Rigid Discrete Timers (bypassing continuous sliders)..." -ForegroundColor Yellow
foreach ($file in $rngFiles) {
    $lines = Get-Content -Path $file.FullName
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        # Match pattern: _cooldownEndTick = currentTick + <number> where number is a literal constant without slider modulation
        if ($line -match "_cooldownEndTick\s*=\s*currentTick\s*\+\s*\d+;" -and $line -notmatch "MuscleFatigue|ChamberPressure|Slider") {
            $violations += [PSCustomObject]@{
                Category = "Rigid Cooldown Timer"
                Severity = "HIGH (Law V Violation)"
                File = $file.FullName.Replace((Get-Location).Path + "\", "")
                Line = $i + 1
                Snippet = $line.Trim()
                Fix = "Convert rigid cooldown integer to continuous MuscleFatigueSlider or ChamberPressure curve."
                Implication = "Causes unnatural lockouts instead of smooth diminishing-returns fatigue curves."
            }
        }
    }
}

# 3. Audit Banned Primitive Mesh Architecture Mockups
Write-Host "[3/5] Auditing Banned Primitive Mesh Mockups (Law IV)..." -ForegroundColor Yellow
$godotFiles = Get-ChildItem -Path "src\Chimera.Presentation.Godot" -Recurse -Filter "*.cs" -ErrorAction SilentlyContinue | Where-Object {
    $_.FullName -notmatch "bin|obj|\.godot" -and
    $_.Name -notmatch "Debug|Gizmo|Wireframe|Preview|Particles|Marquee|Selection|VoxelRig|Limb|Beacon|MiningOverlay|Modal|ApexCavernEcologyPresenter|MechanicalAndMinecartPresenter"
}

foreach ($file in $godotFiles) {
    $lines = Get-Content -Path $file.FullName
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match "new\s+(BoxMesh|CylinderMesh|SphereMesh|PrismMesh)\s*[\(\{]" -and $line -notmatch "Debug|Gizmo|Wireframe|Preview|Particles|Marquee|Selection") {
            $ctxStart = [Math]::Max(0, $i - 25)
            $ctxText = ($lines[$ctxStart..$i] -join "`n")
            if ($ctxText -match "SetupPlacementPreview|PlacementPreview") { continue }
            $violations += [PSCustomObject]@{
                Category = "Primitive Mesh Mockup"
                Severity = "CRITICAL (Law IV Violation)"
                File = $file.FullName.Replace((Get-Location).Path + "\", "")
                Line = $i + 1
                Snippet = $line.Trim()
                Fix = "Structures must be sculpted from authentic discrete voxels via VoxelWorld.SetVoxel or MicroVoxelItemCatalog."
                Implication = "Fake primitives break voxel destruction, fluid flooding, and cantilever cave-in physics."
            }
        }
    }
}

# 4. Audit Hardcoded Fluid / Air Pocket Exclusions
Write-Host "[4/5] Auditing Hardcoded Coordinate Boundary Boxes (Law XI)..." -ForegroundColor Yellow
foreach ($file in $rngFiles) {
    $lines = Get-Content -Path $file.FullName
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match "IsInsideActiveAirPocket|Math\.Abs\(x\)\s*==\s*16") {
            $violations += [PSCustomObject]@{
                Category = "Hardcoded Bounding Box"
                Severity = "HIGH (Law XI / Law V Violation)"
                File = $file.FullName.Replace((Get-Location).Path + "\", "")
                Line = $i + 1
                Snippet = $line.Trim()
                Fix = "Air pockets must stay dry through unvented solid roofs and hydrostatic equilibrium; terrain must stream infinitely."
                Implication = "Bypasses authentic simulation and produces invisible walls."
            }
        }
    }
}

# 5. Audit Law VIII Banned Debug Hotkeys & Anti-Redstone Sweep
Write-Host "[5/5] Auditing Law VIII Debug Hotkeys & Anti-Redstone Invariant..." -ForegroundColor Yellow
$mainWorldFile = Join-Path (Get-Location).Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.cs"
# MainWorld is a partial class in many files (MainWorld.cs, MainWorld.<Area>.cs): scan all of them.
$mainWorldFiles = @()
if (Test-Path $mainWorldFile) {
    $mainWorldFiles = Get-ChildItem -Path (Split-Path $mainWorldFile) -Filter 'MainWorld*.cs' | Sort-Object Name
}
foreach ($mwFile in $mainWorldFiles) {
    $mwLines = Get-Content $mwFile.FullName
    for ($i = 0; $i -lt $mwLines.Count; $i++) {
        $line = $mwLines[$i]
        if ($line -match "Keycode\s*==\s*Key\.(G|H|F1|F2)\b" -or $line -match "hotbarKey\.Keycode\s*==\s*Key\.T\b") {
            # Law VIII: Allow only explicitly state-gated Afterlife gameplay bindings in MainWorld.Afterlife.cs ([H] Healing Touch, [G] Spirit Host).
            $isLegitAfterlifeGameplay = ($mwFile.Name -eq "MainWorld.Afterlife.cs") -and (
                ($line -match "Key\.H\b" -and $line -match "fate\.Path\s*!=\s*HeroFatePath\.None") -or
                ($line -match "Key\.G\b" -and $line -match "fate\.IsSpiritForm")
            )
            if ($isLegitAfterlifeGameplay) { continue }
            $violations += [PSCustomObject]@{
                Category = "Banned Debug Hotkey"
                Severity = "HIGH (Law VIII Violation)"
                File = "src\Chimera.Presentation.Godot\Scripts\World\$($mwFile.Name)"
                Line = $i + 1
                Snippet = $line.Trim()
                Fix = "Move simulation/debug triggers strictly into [T]/[/] Command Chat handlers."
                Implication = "Debug hotkeys pollute gameplay locomotion and hotbar bindings."
            }
        }
    }
}
foreach ($file in $rngFiles) {
    $lines = Get-Content -Path $file.FullName
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match "(?i)(?<!Anti[-_])\bRedstone\b") {
            $violations += [PSCustomObject]@{
                Category = "Anti-Redstone Violation"
                Severity = "HIGH (Architecture Violation)"
                File = $file.FullName.Replace((Get-Location).Path + "\", "")
                Line = $i + 1
                Snippet = $line.Trim()
                Fix = "Replace Redstone references with Dwarven Runes or mechanical hydraulics."
                Implication = "Violates Chimera Dwarven Rune & mechanical power architecture."
            }
        }
    }
}

Write-Host "`n=================================================================" -ForegroundColor Cyan
Write-Host " AUDIT RESULTS SUMMARY                                           " -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

if ($violations.Count -eq 0) {
    Write-Host "✅ ZERO VIOLATIONS FOUND! All scanned source files comply with Laws I, IV, and V." -ForegroundColor Green
} else {
    Write-Host "⚠️ Found $($violations.Count) potential violation(s):`n" -ForegroundColor Red
    foreach ($v in $violations) {
        Write-Host "[$($v.Severity)] $($v.Category) at $($v.File):$($v.Line)" -ForegroundColor Yellow
        Write-Host "   Code:        $($v.Snippet)" -ForegroundColor Gray
        Write-Host "   Suggested:   $($v.Fix)" -ForegroundColor White
        Write-Host "   Implication: $($v.Implication)`n" -ForegroundColor DarkGray
    }
}

Write-Host "Done.`n"
if ($violations.Count -gt 0) { exit 1 }
exit 0
