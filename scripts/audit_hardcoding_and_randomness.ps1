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
. (Join-Path $PSScriptRoot "lib\CsScanUtils.ps1")

# 1. Audit Non-Deterministic Random Number Generators & Core/Staging Wall-Clock Leaks
Write-Host "`n[1/5] Auditing Non-Deterministic RNGs & Core/Staging Determinism..." -ForegroundColor Yellow
$rngFiles = Get-ChildItem -Path $TargetDir -Recurse -Filter "*.cs" | Where-Object { 
    $_.FullName -notmatch "bin|obj|\.godot|Tests|tools" 
}

$cachedSimFiles = @()
foreach ($file in $rngFiles) {
    $raw = Get-Content -Path $file.FullName -Raw -Encoding UTF8
    if ([string]::IsNullOrWhiteSpace($raw)) { continue }
    $clean = Strip-CsCommentsAndStrings $raw
    $cachedSimFiles += [PSCustomObject]@{
        File = $file
        RelPath = $file.FullName.Replace((Get-Location).Path + "\", "")
        Lines = ($clean -split "\r?\n")
    }
}

foreach ($entry in $cachedSimFiles) {
    $file = $entry.File
    $lines = $entry.Lines
    $isSim = $file.FullName -match '[/\\](Chimera\.Core|Staging)[/\\]' -and $file.Name -notmatch 'Exporter|Importer|Cli|Tool|^PlayerSessionState\.cs$'
    $isWorldConfigSeed = $file.Name -eq "WorldConfig.cs"
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        $rngHit = ($line -match "new\s+(?:System\.)?Random\s*\(" -or $line -match "Random\.Shared" -or ($line -match "\bRandom\b" -and $line -match "Next\(" -and $line -notmatch "NextGaussian|NextPrng|NextFloat01"))
        $entropyHit = $isSim -and (
            ($line -match "\bGuid\.NewGuid\s*\(") -or
            (-not $isWorldConfigSeed -and $line -match "\bRandomNumberGenerator\b") -or
            ($line -match "\b(DateTime\.(?:Now|UtcNow)|DateTimeOffset\.(?:Now|UtcNow)|Environment\.TickCount(?:64)?|Thread\.Sleep|Task\.Delay)\b")
        )
        if ($rngHit -or $entropyHit) {
            $violations += [PSCustomObject]@{
                Category = if ($entropyHit) { "Non-Deterministic Core/Staging Entropy/Clock" } else { "Non-Deterministic RNG" }
                Severity = "CRITICAL (Law I Violation)"
                File = $entry.RelPath
                Line = $i + 1
                Snippet = $line.Trim()
                Fix = "Replace with deterministic SplitMix64 / hash PRNG seeded by (LineageHash ^ WorldSeed ^ Tick) and pure 60Hz tick counters."
                Implication = "Causes multiplayer desyncs and breaks 60Hz deterministic replays."
            }
        }
    }
}

# 2. Audit Rigid Discrete Cooldown Timers
Write-Host "[2/5] Auditing Rigid Discrete Timers (bypassing continuous sliders)..." -ForegroundColor Yellow
foreach ($entry in $cachedSimFiles) {
    $lines = $entry.Lines
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        # Match pattern: *cooldown*/*timer*/*delay* = tick + <number> or += <number> without slider modulation
        if ($line -match "\b_?(?:[a-zA-Z0-9_]*(?:cooldown|Cooldown|timer|Timer|delay|Delay)[a-zA-Z0-9_]*)\s*(?:=\s*(?:currentTick|tick|_tick|microTickIndex)\s*\+\s*\d+|\+=\s*\d+)\s*;" -and $line -notmatch "MuscleFatigue|ChamberPressure|Slider") {
            $violations += [PSCustomObject]@{
                Category = "Rigid Cooldown Timer"
                Severity = "HIGH (Law V Violation)"
                File = $entry.RelPath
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
    $_.Name -notmatch "Debug|Gizmo|Wireframe|Preview|Particles|Marquee|Selection|VoxelRig|Limb|Beacon|MiningOverlay|Modal"
}

foreach ($file in $godotFiles) {
    $raw = Get-Content -Path $file.FullName -Raw -Encoding UTF8
    if ([string]::IsNullOrWhiteSpace($raw)) { continue }
    $lines = (Strip-CsCommentsAndStrings $raw) -split "\r?\n"
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match "new\s+(BoxMesh|CylinderMesh|SphereMesh|PrismMesh|CapsuleMesh)\b" -and $line -notmatch "Debug|Gizmo|Wireframe|Preview|Particles|Marquee|Selection") {
            $ctxStart = [Math]::Max(0, $i - 25)
            $ctxText = ($lines[$ctxStart..$i] -join "`n")
            $rigStart = [Math]::Max(0, $i - 8)
            $rigText = ($lines[$rigStart..$i] -join "`n")
            if ($ctxText -match "SetupPlacementPreview|PlacementPreview" -or $rigText -match "void\s+(AddBox|AddVoxelBox)\s*\(") { continue }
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
foreach ($entry in $cachedSimFiles) {
    $lines = $entry.Lines
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match "IsInsideActiveAirPocket|Math\.Abs\(x\)\s*==\s*16") {
            $violations += [PSCustomObject]@{
                Category = "Hardcoded Bounding Box"
                Severity = "HIGH (Law XI / Law V Violation)"
                File = $entry.RelPath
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
    $mwRaw = Get-Content $mwFile.FullName -Raw -Encoding UTF8
    if ([string]::IsNullOrWhiteSpace($mwRaw)) { continue }
    $mwLines = (Strip-CsCommentsAndStrings $mwRaw) -split "\r?\n"
    for ($i = 0; $i -lt $mwLines.Count; $i++) {
        $line = $mwLines[$i]
        if ($line -match "Keycode\s*==\s*Key\.(G|H|F1|F2)\b" -or $line -match "hotbarKey\.Keycode\s*==\s*Key\.T\b") {
            # Law VIII: Allow only explicitly state-gated Afterlife gameplay bindings in MainWorld.Afterlife.cs ([H] Healing Touch, [G] Spirit Host).
            $isLegitAfterlifeGameplay = ($mwFile.Name -eq "MainWorld.Afterlife.cs") -and (
                ($line -match "Key\.H\b" -and $line -match "fate\.Path\s*!=\s*HeroFatePath\.None") -or
                ($line -match "Key\.G\b" -and $line -match "fate\.IsSpiritForm")
            )
            # Law VIII: Allow explicitly state-gated DirectionalMelee off-hand throwable binding in MainWorld.DirectionalMelee.cs ([G] ThrowOffHand).
            $isLegitDirectionalMeleeGameplay = ($mwFile.Name -eq "MainWorld.DirectionalMelee.cs") -and (
                $line -match "Key\.G\b" -and $line -match "HeroBodyCanAct\("
            )
            if ($isLegitAfterlifeGameplay -or $isLegitDirectionalMeleeGameplay) { continue }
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
foreach ($entry in $cachedSimFiles) {
    $lines = $entry.Lines
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match "(?i)(?<!Anti[-_])\bRedstone\b") {
            $violations += [PSCustomObject]@{
                Category = "Anti-Redstone Violation"
                Severity = "HIGH (Architecture Violation)"
                File = $entry.RelPath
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
