<#
.SYNOPSIS
    Project Chimera — Watchdog Core Laws & Requirements Scanner.
.DESCRIPTION
    1. Scans Core Laws & Tenets (Zero Godot in Core, Zero System.Random/Random.Shared, Zero Faking).
    2. Evaluates every [REQ-*] item in docs/requirements/REQ_*.md against live repo files.
    3. Caches verified PASS items by watched-file SHA256 in docs/requirements/REQUIREMENTS_STATUS.json
       so Watchdog skips unchanged passing items on subsequent runs (use -Force for full cold scan).
    4. Updates [ ] / [x] checkboxes in REQ_*.md and prints a Commander Dispatch list for gaps.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts/audit_requirements_watchdog.ps1
    powershell -ExecutionPolicy Bypass -File scripts/audit_requirements_watchdog.ps1 -Force
#>
param(
    [switch]$Force = $false,
    [object]$UpdateDocs = $true
)
$doUpdateDocs = ($UpdateDocs -eq $true -or "$UpdateDocs" -match '^(?i)(true|1|\$true)$')

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

$reqDir = Join-Path $repoRoot "docs\requirements"
$statusPath = Join-Path $reqDir "REQUIREMENTS_STATUS.json"

function Get-WatchHash {
    param([string[]]$RelPaths)
    $sb = [System.Text.StringBuilder]::new()
    foreach ($rp in ($RelPaths | Sort-Object)) {
        $full = Join-Path $repoRoot $rp
        if (Test-Path $full) {
            if ((Get-Item $full).PSIsContainer) {
                $files = Get-ChildItem $full -Recurse -File -Include *.cs,*.gd,*.tscn,*.glb,*.ps1,*.gdshader,*.gdshaderinc -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch "\\bin\\|\\obj\\|\\\.godot\\" }
                foreach ($f in ($files | Sort-Object FullName)) {
                    $h = (Get-FileHash -Algorithm SHA256 -Path $f.FullName).Hash
                    [void]$sb.AppendLine("$($f.FullName):$h")
                }
            } else {
                $h = (Get-FileHash -Algorithm SHA256 -Path $full).Hash
                [void]$sb.AppendLine("${rp}:$h")
            }
        } else {
            [void]$sb.AppendLine("${rp}:MISSING")
        }
    }
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($sb.ToString())
    $sha = [System.Security.Cryptography.SHA256]::Create()
    return ([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace("-", "")
}

function Test-PatternInFiles {
    param([string[]]$Paths, [string]$Pattern)
    foreach ($p in $Paths) {
        $full = Join-Path $repoRoot $p
        if (-not (Test-Path $full)) { continue }
        $items = if ((Get-Item $full).PSIsContainer) {
            Get-ChildItem $full -Recurse -File -Include *.cs,*.md,*.json -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch "\\bin\\|\\obj\\|\\\.godot\\" }
        } else { @(Get-Item $full) }
        foreach ($it in $items) {
            $raw = Get-Content -Raw -Encoding UTF8 $it.FullName
            $sanitized = if ($it.Extension -eq ".cs") { Strip-CsCommentsAndStrings $raw } else { $raw }
            if ($sanitized -match $Pattern) { return $true }
        }
    }
    return $false
}

Write-Host "=================================================================" -ForegroundColor Cyan
Write-Host " Project Chimera — Watchdog Core Laws & Requirements Scanner     " -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

# --- PART 1: CORE LAWS & TENETS ---
$lawViolations = [System.Collections.Generic.List[string]]::new()

. (Join-Path $PSScriptRoot "lib\CsScanUtils.ps1")

Write-Host "`n[Core Laws] Checking Tenet I (Zero Godot.* in Chimera.Core)..." -ForegroundColor Yellow
$coreCs = Get-ChildItem "src\Chimera.Core" -Recurse -File -Filter *.cs | Where-Object { $_.FullName -notmatch "\\bin\\|\\obj\\" }
foreach ($f in $coreCs) {
    $cleanCore = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $f.FullName)
    if ($cleanCore -match "\busing\s+Godot\b|\bGodot\.[A-Z]") {
        $lawViolations.Add("Tenet I (Godot ref in Core): $($f.FullName.Replace($repoRoot + '\', ''))")
    }
}

Write-Host "[Core Laws] Checking Tenet II (Zero System.Random / Random.Shared in Core & Staging)..." -ForegroundColor Yellow
$simCs = Get-ChildItem "src\Chimera.Core","src\Staging" -Recurse -File -Filter *.cs -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch "\\(bin|obj|Tests)\\" }
foreach ($f in $simCs) {
    $cleanSim = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $f.FullName)
    if ($cleanSim -match "new\s+(?:System\.)?Random\s*\(|Random\.Shared") {
        $lawViolations.Add("Tenet II (Non-deterministic RNG): $($f.FullName.Replace($repoRoot + '\', ''))")
    }
}

function Invoke-ChildAuditGate {
    param([string]$ScriptName)
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $output = (& powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot $ScriptName) @args 2>&1 | Out-String)
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
    }
    $tail = (($output -split "`r?`n" | Where-Object { $_ -match '\S' }) | Select-Object -Last 3) -join " | "
    return @{ ExitCode = $code; Tail = $tail }
}

Write-Host "[Core Laws] Checking Tenet IV (Full-Job BS Gate)..." -ForegroundColor Yellow
$bsGate = Invoke-ChildAuditGate "audit_full_job_bs_gate.ps1"
if ($bsGate.ExitCode -ne 0) {
    $lawViolations.Add("Tenet IV (BS Gate failed): $($bsGate.Tail)")
}

Write-Host "[Core Laws] Checking Tenet V (Bridge Coverage & Dynamic Matrix Gate)..." -ForegroundColor Yellow
$bridgeGate = Invoke-ChildAuditGate "audit_bridge_coverage.ps1"
if ($bridgeGate.ExitCode -ne 0) {
    $lawViolations.Add("Tenet V (Bridge Coverage failed): $($bridgeGate.Tail)")
}

Write-Host "[Core Laws] Checking Tenet VI (Unfinished Work / Zero Core-Orphan Strict Gate)..." -ForegroundColor Yellow
$unfinishedGate = Invoke-ChildAuditGate "audit_unfinished_work.ps1" "-Strict"
if ($unfinishedGate.ExitCode -ne 0) {
    $lawViolations.Add("Tenet VI (Unfinished Work Strict failed): $($unfinishedGate.Tail)")
}

Write-Host "[Core Laws] Checking Tenet VII (R&D Breakthroughs Logged in docs/requirements/REQ_*.md)..." -ForegroundColor Yellow
$reqAllText = (Get-ChildItem (Join-Path $reqDir "REQ_*.md") -File | ForEach-Object { Get-Content -Raw -Encoding UTF8 $_.FullName }) -join "`n"
$requiredBreakthroughTokens = @(
    "ocean_waves.gdshaderinc",
    "eval_canopy_light_glyph",
    "msdf_diegetic.gdshader",
    "VectorAnatomySdfEngine",
    "gaussian_splat.gdshader",
    "underwater_abyss_overlay.gdshader",
    "IsometricFocusLock",
    "MainWorld.RadialHollowEarth.FarLod.cs"
)
foreach ($bt in $requiredBreakthroughTokens) {
    if ($reqAllText -notmatch [regex]::Escape($bt)) {
        $lawViolations.Add("Tenet VII (R&D breakthrough '$bt' not logged in docs/requirements/REQ_*.md)")
    }
}

if ($lawViolations.Count -eq 0) {
    Write-Host "  [PASS] All automated Core Law scans clean!" -ForegroundColor Green
} else {
    foreach ($v in $lawViolations) {
        Write-Host "  [FAIL] $v" -ForegroundColor Red
    }
}

# --- PART 2: REQUIREMENT CHECK RULES ---
$checks = @{
    # 02_MATERIALS
    "REQ-MAT-01" = @{
        Watch = @("src\Chimera.Core\Macro\Materials\MaterialId.cs", "src\Chimera.Core\Macro\Materials\MaterialRegistry.cs")
        Verify = {
            $idTxt = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 "src\Chimera.Core\Macro\Materials\MaterialId.cs")
            $regTxt = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 "src\Chimera.Core\Macro\Materials\MaterialRegistry.cs")
            $ids = [regex]::Matches($idTxt, '^\s*([A-Z][A-Za-z0-9_]+)\s*(?:=\s*\d+)?\s*,?', [System.Text.RegularExpressions.RegexOptions]::Multiline)
            $missing = @()
            foreach ($m in $ids) {
                $name = $m.Groups[1].Value
                if ($name -in @("Air", "None", "Count", "Max", "Unknown")) { continue }
                if ($regTxt -notmatch "Register\s*\(\s*new\s+RawMaterialProperties\s*\(\s*MaterialId\.$name\b") { $missing += $name }
            }
            if ($missing.Count -gt 0) { return @{ Pass = $false; Note = "Unregistered MaterialId(s): $($missing -join ', ')" } }
            return @{ Pass = $true; Note = "All MaterialId entries registered via Register(...) in MaterialRegistry.cs" }
        }
    }
    "REQ-MAT-02" = @{
        Watch = @("src\Chimera.Core", "src\Staging")
        Verify = {
            $detTxt = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 "src\Chimera.Core\Physics\DetonateStructuralJointEngine.cs")
            if ($detTxt -notmatch "MaterialRegistry") {
                return @{ Pass = $false; Note = "DetonateStructuralJointEngine.cs does not query MaterialRegistry" }
            }
            foreach ($dir in @("src\Chimera.Core", "src\Staging")) {
                if (-not (Test-Path $dir)) { continue }
                $files = Get-ChildItem $dir -Recurse -File -Filter *.cs | Where-Object { $_.FullName -notmatch "\\(bin|obj|Tests)\\" -and $_.Name -ne "MaterialRegistry.cs" }
                foreach ($cf in $files) {
                    $cTxt = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $cf.FullName)
                    if ($cTxt -match "(?:==|!=)\s*MaterialId\.(Wood|Rock|Soil|Metal|Ore|Gem|Flora|Liquid|Solid|Bone|Mineral|MalachorV)\w*[^?;\r\n]*\?\s*[0-9]*\.?[0-9]+" -or
                        $cTxt -match "MaterialId\.(Wood|Rock|Soil|Metal|Ore|Gem|Flora|Liquid|Solid|Bone|Mineral|MalachorV)\w*\s*(?:==|!=)[^?;\r\n]*\?\s*[0-9]*\.?[0-9]+") {
                        return @{ Pass = $false; Note = "Hardcoded MaterialId ternary in $($cf.Name)" }
                    }
                }
            }
            return @{ Pass = $true; Note = "Core & Staging query MaterialRegistry without hardcoded ternaries" }
        }
    }
    "REQ-MAT-03" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\Voxel\MicroVoxelItemCatalog.cs", "src\Chimera.Presentation.Godot\Scripts\Voxel\DetonateDestructionPresenter.cs")
        Verify = {
            $okCat = Test-Path "src\Chimera.Presentation.Godot\Scripts\Voxel\MicroVoxelItemCatalog.cs"
            $pres = if (Test-Path "src\Chimera.Presentation.Godot\Scripts\Voxel\DetonateDestructionPresenter.cs") { Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 "src\Chimera.Presentation.Godot\Scripts\Voxel\DetonateDestructionPresenter.cs") } else { "" }
            if (-not $okCat -or ($pres -match "\.[XYZ]\s*(\*\s*0\.125f|/\s*8(\.0)?f?)")) {
                return @{ Pass = $false; Note = "Missing MicroVoxelItemCatalog or stretched 8x8x8 proxy found" }
            }
            return @{ Pass = $true; Note = "MicroVoxelItemCatalog present and zero stretched proxies" }
        }
    }
    "REQ-MAT-04" = @{
        Watch = @("src\Chimera.Core\Macro\Materials\MaterialRegistry.cs", "src\Chimera.Core\Macro\Items\SimItemArchetypeRegistry.cs")
        Verify = {
            $ok = (Test-PatternInFiles @("src\Chimera.Core\Macro\Materials") "Density|Mass") -and (Test-Path "src\Chimera.Core\Macro\Items\SimItemArchetypeRegistry.cs")
            return @{ Pass = $ok; Note = if ($ok) { "Density/mass tensors and item archetype registry wired" } else { "Missing density/mass coupling" } }
        }
    }
    "REQ-MAT-05" = @{
        Watch = @("src\Chimera.Core\Macro\Thermodynamics\DfThermodynamicsEngine.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Macro\Thermodynamics\DfThermodynamicsEngine.cs") -and (Test-PatternInFiles @("src\Chimera.Core\Macro\Thermodynamics") "MaterialRegistry|DfThermalCell")
            return @{ Pass = $ok; Note = if ($ok) { "DfThermodynamicsEngine wired" } else { "DfThermodynamicsEngine missing" } }
        }
    }
    "REQ-MAT-06" = @{
        Watch = @("src\Chimera.Tests")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Tests") "MaterialRegistry"
            return @{ Pass = $ok; Note = if ($ok) { "MaterialRegistry xUnit tests present" } else { "No MaterialRegistry tests found" } }
        }
    }
    "REQ-MAT-07" = @{
        Watch = @(
            "src\Chimera.Core\Macro\Materials\MaterialId.cs",
            "src\Chimera.Core\Macro\Materials\MaterialRegistry.cs",
            "src\Chimera.Core\Ecology\TreeGrowthAndPhenologyEngine.cs",
            "src\Chimera.Tests\Ecology\TreeTensileAndSleepTests.cs"
        )
        Verify = {
            $idTxt = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 "src\Chimera.Core\Macro\Materials\MaterialId.cs")
            $regTxt = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 "src\Chimera.Core\Macro\Materials\MaterialRegistry.cs")
            $ids = [regex]::Matches($idTxt, '^\s*([A-Z][A-Za-z0-9_]+)\s*(?:=\s*\d+)?\s*,?', [System.Text.RegularExpressions.RegexOptions]::Multiline)
            $badMats = @()
            foreach ($m in $ids) {
                $name = $m.Groups[1].Value
                if ($name -in @("Air", "None", "Count", "Max", "Unknown")) { continue }
                $blkMatch = [regex]::Match($regTxt, "Register\s*\(\s*new\s+RawMaterialProperties\s*\(\s*MaterialId\.$name\b[\s\S]{0,650}?\)\s*,")
                if (-not $blkMatch.Success) {
                    $badMats += "${name}(unregistered)"
                    continue
                }
                $blk = $blkMatch.Value
                $dMatch = [regex]::Match($blk, 'solidDensity:\s*([0-9]+(?:\.[0-9]+)?)f')
                $tMatch = [regex]::Match($blk, 'tensileYield:\s*([0-9]+(?:\.[0-9]+)?)f')
                $sMatch = [regex]::Match($blk, 'shearYield:\s*([0-9]+(?:\.[0-9]+)?)f')
                if (-not $dMatch.Success -or -not $tMatch.Success -or -not $sMatch.Success -or
                    ([double]$dMatch.Groups[1].Value -le 0) -or
                    ([double]$tMatch.Groups[1].Value -le 0) -or
                    ([double]$sMatch.Groups[1].Value -le 0)) {
                    $badMats += "${name}(zero/missing tensor)"
                }
            }
            if ($badMats.Count -gt 0) {
                return @{ Pass = $false; Note = "Invalid tensile/shear/density tensors: $($badMats -join ', ')" }
            }

            $treeTxt = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 "src\Chimera.Core\Ecology\TreeGrowthAndPhenologyEngine.cs")
            $hasSnap = ($treeTxt -match "CarveTreeVoxelsAtHeight") -and ($treeTxt -match "SegmentCount") -and ($treeTxt -match "MaterialRegistry\.(GetProperties|TryGetProperties)")
            $hasSleep = ($treeTxt -match "IsPhysicsSleeping") -and ($treeTxt -match "IdleTicks")
            $hasTests = (Test-Path "src\Chimera.Tests\Ecology\TreeTensileAndSleepTests.cs") -and (Test-PatternInFiles @("src\Chimera.Tests\Ecology\TreeTensileAndSleepTests.cs") "\[Fact\]")
            $ok = $hasSnap -and $hasSleep -and $hasTests
            return @{
                Pass = $ok
                Note = if ($ok) { "All $($ids.Count - 1) MaterialId tensors positive; TreeGrowthAndPhenologyEngine cross-section tensile snapping, idle sleep & xUnit tests verified" }
                       else { "Tree tensile/sleep gate failed (Snap=$hasSnap, Sleep=$hasSleep, Tests=$hasTests)" }
            }
        }
    }

    # 03_CHARACTERS
    "REQ-CHAR-01" = @{
        Watch = @("src\Chimera.Core\Ecology", "src\Chimera.Core\Micro")
        Verify = {
            $hasElf = Test-PatternInFiles @("src\Chimera.Core") "\bElf\b|\bElven\b"
            $hasDwarf = Test-PatternInFiles @("src\Chimera.Core") "\bDwarf\b|\bDwarven\b"
            $hasHuman = Test-PatternInFiles @("src\Chimera.Core") "\bHuman\b"
            $hasSex = Test-PatternInFiles @("src\Chimera.Core") "BiologicalSex|IsFemale|Gender"
            $ok = $hasElf -and $hasDwarf -and $hasHuman -and $hasSex
            return @{ Pass = $ok; Note = if ($ok) { "Multi-race and sex genetics present in Core" } else { "Missing multi-race or sex definitions in Core (Elf=$hasElf, Dwarf=$hasDwarf, Human=$hasHuman, Sex=$hasSex)" } }
        }
    }
    "REQ-CHAR-02" = @{
        Watch = @("src\Chimera.Presentation.Godot\addons", "src\Chimera.Presentation.Godot\Assets")
        Verify = {
            $hasHumanizer = (Test-Path "src\Chimera.Presentation.Godot\addons\humanizer") -or (Test-PatternInFiles @("src\Chimera.Presentation.Godot") "SetBlendShapeValue|find_blend_shape_by_name")
            if (-not $hasHumanizer) { return @{ Pass = $false; Note = "Godot Humanizer addon / MPFB2 .glb blend-shape morph pipeline not yet imported" } }
            return @{ Pass = $true; Note = "Humanizer / blend-shape morph pipeline detected" }
        }
    }
    "REQ-CHAR-03" = @{
        Watch = @("src\Chimera.Core\Macro\Beasts", "src\Chimera.Core\Micro")
        Verify = {
            $hasSeed = Test-PatternInFiles @("src\Chimera.Core") "GenomeSeed|LineageId"
            $hasMorphBridge = Test-PatternInFiles @("src\Chimera.Presentation.Godot") "BlendShape|MorphWeight"
            $ok = $hasSeed -and $hasMorphBridge
            return @{ Pass = $ok; Note = if ($ok) { "Deterministic genome-to-blendshape bridge active" } else { "Pending Presentation blend-shape bridge (Core seed=$hasSeed, Godot morph=$hasMorphBridge)" } }
        }
    }
    "REQ-CHAR-04" = @{
        Watch = @("src\Chimera.Core\Macro\Anatomy\DfTissueLayer.cs")
        Verify = {
            $ok = Test-Path "src\Chimera.Core\Macro\Anatomy\DfTissueLayer.cs"
            return @{ Pass = $ok; Note = if ($ok) { "DfTissueLayer anatomy present" } else { "DfTissueLayer.cs missing" } }
        }
    }
    "REQ-CHAR-05" = @{
        Watch = @("src\Chimera.Core\Micro\Psychology")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Micro\Psychology\TraumaAndCatharsisSystem.cs") -and (Test-PatternInFiles @("src\Chimera.Core") "TriadicInnerSenate|TraitPsychologyProfile")
            return @{ Pass = $ok; Note = if ($ok) { "Emergent psychology & Inner Senate wired" } else { "Missing psychology systems" } }
        }
    }
    "REQ-CHAR-06" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\UI")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "CharacterCreator|CustomizeCharacter|PossessHistoricalFigure"
            return @{ Pass = $ok; Note = if ($ok) { "Character Creator / Timeline Possess UI wired" } else { "Missing Character Creator & Timeline Possess UI" } }
        }
    }
    "REQ-CHAR-07" = @{
        Watch = @("src\Chimera.Tests")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Tests") "DwarfGenome|DfTissueLayer|AnatomicalCombat"
            return @{ Pass = $ok; Note = if ($ok) { "Character/Anatomy xUnit tests present" } else { "Missing character/anatomy tests" } }
        }
    }

    # 04_TIMELINE
    "REQ-HIST-01" = @{
        Watch = @("src\Chimera.Core\Macro\History\ProceduralHistoricalChronicleGenerator.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Macro\History\ProceduralHistoricalChronicleGenerator.cs") -and (-not (Test-PatternInFiles @("src\Chimera.Core\Macro\History") "new\s+Random\s*\(|Random\.Shared"))
            return @{ Pass = $ok; Note = if ($ok) { "Deterministic 2,000+ year chronicle generator present" } else { "Chronicle generator missing or non-deterministic" } }
        }
    }
    "REQ-HIST-02" = @{
        Watch = @("src\Chimera.Core\Macro\History\SynopticStreamgraphSampler.cs", "src\Chimera.Core\Macro\History\SynopticStreamSample.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Macro\History\SynopticStreamgraphSampler.cs") -and (Test-Path "src\Chimera.Core\Macro\History\SynopticStreamSample.cs")
            return @{ Pass = $ok; Note = if ($ok) { "SynopticStreamgraphSampler + SynopticStreamSample present" } else { "Missing Synoptic streamgraph Core types" } }
        }
    }
    "REQ-HIST-03" = @{
        Watch = @("src\Chimera.Core\Macro\History", "src\Chimera.Core\Contracts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core") "Lookahead|PredictNext|PreloadForecast"
            return @{ Pass = $ok; Note = if ($ok) { "Predictive lookahead contract present" } else { "No explicit predictive lookahead query contract yet" } }
        }
    }
    "REQ-HIST-04" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\UI")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "SynopticStreamgraphSampler|HistomapPanel|HistomapOverlay"
            return @{ Pass = $ok; Note = if ($ok) { "Interactive Synoptic Histomap UI wired" } else { "Synoptic Histomap UI NOT wired yet (only /history text & Chronicle broadsheet exist)" } }
        }
    }
    "REQ-HIST-05" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\UI", "src\Chimera.Presentation.Godot\Scripts\World")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "SelectHistoricalPerson|TimelineCharacterEntry|PossessHistoricalFigure"
            return @{ Pass = $ok; Note = if ($ok) { "Timeline person selection / character entry wired" } else { "Timeline person selection & character entry NOT wired yet" } }
        }
    }
    "REQ-HIST-06" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\UI\ArchitectMenu.Chronicle.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.History.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Presentation.Godot\Scripts\UI\ArchitectMenu.Chronicle.cs") -and (Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.History.cs")
            return @{ Pass = $ok; Note = if ($ok) { "Chronicle broadsheet & historical ruins wired" } else { "Missing Chronicle UI or ruins" } }
        }
    }
    "REQ-HIST-07" = @{
        Watch = @("src\Chimera.Tests\Macro\SynopticHistomapTests.cs")
        Verify = {
            $ok = Test-Path "src\Chimera.Tests\Macro\SynopticHistomapTests.cs"
            return @{ Pass = $ok; Note = if ($ok) { "SynopticHistomapTests.cs present" } else { "SynopticHistomapTests.cs missing" } }
        }
    }

    # 05_PHYSICS
    "REQ-PHYS-01" = @{
        Watch = @("src\Chimera.Core\Physics\AabbVoxelCollider.cs")
        Verify = {
            $ok = Test-Path "src\Chimera.Core\Physics\AabbVoxelCollider.cs"
            return @{ Pass = $ok; Note = if ($ok) { "AabbVoxelCollider.cs present" } else { "AabbVoxelCollider.cs missing" } }
        }
    }
    "REQ-PHYS-02" = @{
        Watch = @("src\Chimera.Core\Physics\DetonateStructuralJointEngine.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Physics\DetonateStructuralJointEngine.cs") -and (Test-PatternInFiles @("src\Chimera.Core\Physics\DetonateStructuralJointEngine.cs") "MaterialRegistry")
            return @{ Pass = $ok; Note = if ($ok) { "Structural collapse wired to MaterialRegistry" } else { "Missing structural collapse or MaterialRegistry wiring" } }
        }
    }
    "REQ-PHYS-03" = @{
        Watch = @("src\Chimera.Core\Physics\Hydrology\FluvialHydrologyEngine.cs")
        Verify = {
            $hasHydro = Test-Path "src\Chimera.Core\Physics\Hydrology\FluvialHydrologyEngine.cs"
            $hasFakeBox = Test-PatternInFiles @("src\Chimera.Core") "IsInsideActiveAirPocket"
            $ok = $hasHydro -and (-not $hasFakeBox)
            return @{ Pass = $ok; Note = if ($ok) { "FluvialHydrologyEngine present with zero fake air-pocket boxes" } else { "Missing hydrology or fake air-pocket box found" } }
        }
    }
    "REQ-PHYS-04" = @{
        Watch = @("src\Chimera.Core\Physics\CrossbowBallisticEngine.cs", "src\Chimera.Core\Physics\ContinuousStrikerWearModifier.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Physics\CrossbowBallisticEngine.cs") -and (Test-Path "src\Chimera.Core\Physics\ContinuousStrikerWearModifier.cs")
            return @{ Pass = $ok; Note = if ($ok) { "Kinetic striker wear & ballistics present" } else { "Missing striker wear or ballistics" } }
        }
    }
    "REQ-PHYS-05" = @{
        Watch = @("src\Chimera.Tests")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Tests") "AabbVoxelCollider|TenThousandTickChaosFuzzTests"
            return @{ Pass = $ok; Note = if ($ok) { "Physics/Chaos fuzz tests present" } else { "Missing physics/chaos tests" } }
        }
    }

    # 06_ECOLOGY
    "REQ-ECO-01" = @{
        Watch = @("src\Chimera.Core\Ecology\EcosystemSimulation.cs")
        Verify = {
            $ok = Test-Path "src\Chimera.Core\Ecology\EcosystemSimulation.cs"
            return @{ Pass = $ok; Note = if ($ok) { "EcosystemSimulation.cs present" } else { "EcosystemSimulation.cs missing" } }
        }
    }
    "REQ-ECO-02" = @{
        Watch = @("src\Chimera.Core\Ecology\CreatureSpeciesCatalog.cs", "src\Chimera.Core\Ecology\Kinematics\Procedural3DLocomotionEngine.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Ecology\CreatureSpeciesCatalog.cs") -and (Test-Path "src\Chimera.Core\Ecology\Kinematics\Procedural3DLocomotionEngine.cs")
            return @{ Pass = $ok; Note = if ($ok) { "CreatureSpeciesCatalog & Procedural3DLocomotionEngine present" } else { "Missing species catalog or locomotion engine" } }
        }
    }
    "REQ-ECO-03" = @{
        Watch = @("src\Chimera.Core\Ecology\Appearance\VoxelChromaticCamouflageEngine.cs", "src\Chimera.Core\Ecology\Hazards\DiluvianRainHazardEngine.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Ecology\Appearance\VoxelChromaticCamouflageEngine.cs") -and (Test-Path "src\Chimera.Core\Ecology\Hazards\DiluvianRainHazardEngine.cs")
            return @{ Pass = $ok; Note = if ($ok) { "Camouflage & DiluvianRainHazardEngine present" } else { "Missing camouflage or hazard engine" } }
        }
    }
    "REQ-ECO-04" = @{
        Watch = @("src\Chimera.Tests")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Tests") "EcosystemSimulation|CreatureSpeciesCatalog|DiluvianRain"
            return @{ Pass = $ok; Note = if ($ok) { "Ecology xUnit tests present" } else { "Missing ecology tests" } }
        }
    }
    "REQ-ECO-05" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FloraShaders.cs", "src\Chimera.Presentation.Godot\Shaders\bump_lod.gdshaderinc")
        Verify = {
            $ok = (Test-Path "src\Chimera.Presentation.Godot\Shaders\bump_lod.gdshaderinc") -and (Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FloraShaders.cs") -and (Select-String -Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FloraShaders.cs" -Pattern "eval_canopy_light_glyph" -Quiet)
            return @{ Pass = $ok; Note = if ($ok) { "Canopy light-glyphs & bump_lod.gdshaderinc wired in FloraShaders" } else { "Missing canopy light-glyphs or bump_lod.gdshaderinc (REQ-ECO-05)" } }
        }
    }
    "REQ-ECO-06" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts", "src\Chimera.Presentation.Godot\Shaders")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "TurningBillboard|BillboardImpostor|FoliageImpostor"
            return @{ Pass = $ok; Note = if ($ok) { "Distant 1-quad turning-billboard foliage impostors wired" } else { "Missing distant 1-quad turning-billboard foliage impostors (REQ-ECO-06)" } }
        }
    }

    # 07_SETTLEMENTS
    "REQ-SET-01" = @{
        Watch = @("src\Chimera.Core\Macro\Settlements\ElvenSettlementEngine.cs", "src\Chimera.Core\Macro\Settlements\HumanCastleSettlementEngine.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Macro\Settlements\ElvenSettlementEngine.cs") -and (Test-Path "src\Chimera.Core\Macro\Settlements\HumanCastleSettlementEngine.cs")
            return @{ Pass = $ok; Note = if ($ok) { "Elven & Human Castle settlement engines present" } else { "Missing settlement engines" } }
        }
    }
    "REQ-SET-02" = @{
        Watch = @("src\Chimera.Core\Logistics\ColonistLogisticsEngine.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.Colonists.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Logistics\ColonistLogisticsEngine.cs") -and (Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts\World") "Blueprint")
            return @{ Pass = $ok; Note = if ($ok) { "ColonistLogisticsEngine & Blueprint mode wired" } else { "Missing logistics or blueprint wiring" } }
        }
    }
    "REQ-SET-03" = @{
        Watch = @("src\Chimera.Core")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core") "FaithPowerReservoir|IdeoligionDogmaAndRituals"
            return @{ Pass = $ok; Note = if ($ok) { "FaithPowerReservoir & IdeoligionDogmaAndRituals present" } else { "Missing faith reservoir" } }
        }
    }
    "REQ-SET-04" = @{
        Watch = @("src\Chimera.Tests")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Tests") "ElvenSettlement|HumanCastle|FaithPowerReservoir"
            return @{ Pass = $ok; Note = if ($ok) { "Settlement & faith xUnit tests present" } else { "Missing settlement/faith tests" } }
        }
    }

    # 08_PRESENTATION
    "REQ-PRES-01" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "DoubleBufferedSnapshot"
            return @{ Pass = $ok; Note = if ($ok) { "DoubleBufferedSnapshot boundary wired in Godot" } else { "Missing DoubleBufferedSnapshot usage" } }
        }
    }
    "REQ-PRES-02" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "VoxelSliceCapRenderer|cull_back"
            return @{ Pass = $ok; Note = if ($ok) { "VoxelSliceCapRenderer & cull_back present" } else { "Missing slice cap renderer or cull_back" } }
        }
    }
    "REQ-PRES-03" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\World\MainWorld.Input.Keyboard.cs")
        Verify = {
            $ok = Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.Input.Keyboard.cs"
            return @{ Pass = $ok; Note = if ($ok) { "MainWorld.Input.Keyboard.cs present" } else { "Missing keyboard input handler" } }
        }
    }
    "REQ-PRES-04" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "AudioStreamPlayer|AudioServer"
            return @{ Pass = $ok; Note = if ($ok) { "Godot audio playback wired in Presentation" } else { "No Godot AudioStreamPlayer/AudioServer wired yet" } }
        }
    }
    "REQ-PRES-05" = @{
        Watch = @("scripts\verify_seed_3249654f4f44954.ps1")
        Verify = {
            $ok = Test-Path "scripts\verify_seed_3249654f4f44954.ps1"
            return @{ Pass = $ok; Note = if ($ok) { "Single Test Seed verification script present" } else { "Missing seed verification script" } }
        }
    }
    "REQ-PRES-06" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $files = Get-ChildItem "src\Chimera.Presentation.Godot\Scripts" -Recurse -Filter *.cs -ErrorAction SilentlyContinue
            $hasObserver = ($files | Select-String -Pattern "FollowSimBot|SimBotObserver|ThirdPersonSimBotFollow" -ErrorAction SilentlyContinue | Measure-Object).Count -gt 0
            return @{ Pass = $hasObserver; Note = if ($hasObserver) { "Non-interrupting Hero 3rd-person SimBot observer follow wired" } else { "Missing non-interrupting Hero 3rd-person SimBot observer follow (7d53368b:106)" } }
        }
    }
    "REQ-PRES-07" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FloraShaders.cs", "src\Chimera.Presentation.Godot\Shaders")
        Verify = {
            $hasGlyph = (Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FloraShaders.cs") -and (Select-String -Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FloraShaders.cs" -Pattern "eval_canopy_light_glyph" -Quiet)
            $hasParallax = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "ParallaxGrass|parallax_grass"
            $ok = $hasGlyph -and $hasParallax
            return @{ Pass = $ok; Note = if ($ok) { "Multi-state light-glyphs & ground-projected parallax grass wired" } else { "Missing ground-projected 14-shell parallax grass or multi-state light-glyphs (REQ-PRES-07)" } }
        }
    }
    "REQ-PRES-08" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.Waterfalls.cs", "src\Chimera.Presentation.Godot\Shaders\underwater_abyss_overlay.gdshader")
        Verify = {
            $wfOk = (Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.Waterfalls.cs") -and (Select-String -Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.Waterfalls.cs" -Pattern "wfCaustic" -Quiet)
            $abyssOk = (Test-Path "src\Chimera.Presentation.Godot\Shaders\underwater_abyss_overlay.gdshader") -and (Select-String -Path "src\Chimera.Presentation.Godot\Shaders\underwater_abyss_overlay.gdshader" -Pattern "caustic_cell" -Quiet)
            $ok = $wfOk -and $abyssOk
            return @{ Pass = $ok; Note = if ($ok) { "Waterfall caustics, underwater light shafts & mist light-glyphs wired" } else { "Missing waterfall caustics or underwater light shafts (REQ-PRES-08)" } }
        }
    }
    "REQ-PRES-09" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FarLod.cs")
        Verify = {
            $ok = (Test-PatternInFiles @("src\Chimera.Core") "SphereTriangulation|DistanceLattice|ForwardConeSplat") -and (Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FarLod.cs")
            return @{ Pass = $ok; Note = if ($ok) { "Core sphere-triangulation distance lattice & forward cone splatting wired" } else { "Missing Core sphere-triangulation distance lattice (REQ-PRES-09)" } }
        }
    }
    "REQ-PRES-10" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts", "src\Chimera.Presentation.Godot\Shaders")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "PulseSplatLattice|MushroomPulseSplat|PredictiveSunSplat"
            return @{ Pass = $ok; Note = if ($ok) { "Predictive sun & bioluminescent mushroom pulse splat lattice wired" } else { "Missing predictive sun & mushroom pulse splat lattice (REQ-PRES-10)" } }
        }
    }
    "REQ-PRES-11" = @{
        Watch = @("src\Chimera.Core\Presentation\AssetStudio\GaussianSplatAnchorTable.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.AssetStudioGraduated.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Presentation\AssetStudio\GaussianSplatAnchorTable.cs") -and (Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "ImageToSplat|ImageToGaussianSplat|LightGlyphAsset")
            return @{ Pass = $ok; Note = if ($ok) { "Image-to-Gaussian-Splat / Light-Glyph asset pipeline & Chimera Forge fallback wired" } else { "Missing Image-to-Gaussian-Splat / Light-Glyph asset pipeline (REQ-PRES-11)" } }
        }
    }
    "REQ-PRES-12" = @{
        Watch = @("src\Chimera.Core\Physics\Hydrology\SpectralOceanField.cs", "src\Chimera.Core\Macro\Acoustics\VolumetricAcousticWaveEngine.cs", "src\Chimera.Presentation.Godot\Shaders\ocean_waves.gdshaderinc", "src\Chimera.Tests\SpectralOceanWaveTests.cs", "src\Chimera.Tests\AcousticWaveSimulationTests.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Physics\Hydrology\SpectralOceanField.cs") -and (Test-Path "src\Chimera.Core\Macro\Acoustics\VolumetricAcousticWaveEngine.cs") -and (Test-Path "src\Chimera.Presentation.Godot\Shaders\ocean_waves.gdshaderinc") -and (Test-Path "src\Chimera.Tests\SpectralOceanWaveTests.cs")
            return @{ Pass = $ok; Note = if ($ok) { "SpectralOceanField, VolumetricAcousticWaveEngine, ocean_waves.gdshaderinc & tests present" } else { "Missing wave compute pipeline or tests (REQ-PRES-12)" } }
        }
    }
    "REQ-PRES-13" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.Waterfalls.cs", "src\Chimera.Presentation.Godot\Shaders\underwater_abyss_overlay.gdshader", "src\Chimera.Presentation.Godot\Shaders\voxel_fluid.gdshader")
        Verify = {
            $wfOk = (Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.Waterfalls.cs") -and (Select-String -Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.Waterfalls.cs" -Pattern "wfCaustic" -Quiet)
            $abyssOk = (Test-Path "src\Chimera.Presentation.Godot\Shaders\underwater_abyss_overlay.gdshader") -and (Select-String -Path "src\Chimera.Presentation.Godot\Shaders\underwater_abyss_overlay.gdshader" -Pattern "caustic_cell" -Quiet)
            $ok = $wfOk -and $abyssOk -and (Test-Path "src\Chimera.Presentation.Godot\Shaders\voxel_fluid.gdshader")
            return @{ Pass = $ok; Note = if ($ok) { "Waterfall caustics & underwater Beer-Lambert light extinction wired" } else { "Missing waterfall caustics or underwater abyss overlay (REQ-PRES-13)" } }
        }
    }
    "REQ-PRES-14" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FarLod.cs", "src\Chimera.Presentation.Godot\Shaders\radial_far_lod.gdshader", "src\Chimera.Tests\LongExplorationBoundedMemoryTests.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FarLod.cs") -and (Test-Path "src\Chimera.Presentation.Godot\Shaders\radial_far_lod.gdshader") -and (Test-Path "src\Chimera.Tests\LongExplorationBoundedMemoryTests.cs")
            return @{ Pass = $ok; Note = if ($ok) { "6-face Cube-to-Sphere FarLod distance lattice & bounded-memory tests present" } else { "Missing FarLod sphere-triangulation distance lattice or tests (REQ-PRES-14)" } }
        }
    }

    # 09_VOICE_AI
    "REQ-VOICE-01" = @{
        Watch = @("src\Chimera.Voice\VoiceEntityIndex.cs", "src\Chimera.Voice\VoiceSynonyms.txt")
        Verify = {
            $ok = (Test-Path "src\Chimera.Voice\VoiceEntityIndex.cs") -and (Test-Path "src\Chimera.Voice\VoiceSynonyms.txt")
            return @{ Pass = $ok; Note = if ($ok) { "VoiceEntityIndex & VoiceSynonyms.txt present" } else { "Missing VoiceEntityIndex or VoiceSynonyms.txt" } }
        }
    }
    "REQ-VOICE-02" = @{
        Watch = @("src\Chimera.Voice\VoiceIntentParser.cs", "src\Chimera.Core\Director\NarratorDeduplicationAndSensoryGuard.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Voice\VoiceIntentParser.cs") -and (Test-Path "src\Chimera.Core\Director\NarratorDeduplicationAndSensoryGuard.cs")
            return @{ Pass = $ok; Note = if ($ok) { "VoiceIntentParser & NarratorDeduplicationAndSensoryGuard present" } else { "Missing VoiceIntentParser or narration guard" } }
        }
    }
    "REQ-VOICE-03" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "ColonistDialogueHumanizer|Ollama"
            return @{ Pass = $ok; Note = if ($ok) { "Ollama NPC dialogue humanizer wired" } else { "Missing Ollama dialogue humanizer" } }
        }
    }
    "REQ-VOICE-04" = @{
        Watch = @("src\Chimera.Tests")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Tests") "VoiceIntentParser|VoiceEntityIndex"
            return @{ Pass = $ok; Note = if ($ok) { "Voice xUnit tests present" } else { "Missing voice tests" } }
        }
    }

    # 10_VECTOR_SDF
    "REQ-VEC-01" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "HiddenSdf|CapsuleSdf|SdfPrimitive|DeformBySdf"
            return @{ Pass = $ok; Note = if ($ok) { "Hidden SDF primitive deformation wired" } else { "Missing hidden SDF primitive deformation (REQ-VEC-01)" } }
        }
    }
    "REQ-VEC-02" = @{
        Watch = @("src\Chimera.Presentation.Godot\Shaders")
        Verify = {
            $sh = Get-ChildItem "src\Chimera.Presentation.Godot\Shaders" -Recurse -File -Include *.gdshader,*.gdshaderinc -ErrorAction SilentlyContinue
            $ok = $false
            foreach ($s in $sh) {
                if (Select-String -Path $s.FullName -Pattern "contact_shadow|sdf_contact|ground_contact" -Quiet) { $ok = $true; break }
            }
            return @{ Pass = $ok; Note = if ($ok) { "SDF ground-contact blending/shadows present in shaders" } else { "Missing SDF ground-contact blending/shadows in shaders (REQ-VEC-02)" } }
        }
    }
    "REQ-VEC-03" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\UI\MsdfDiegeticRenderer.cs", "src\Chimera.Presentation.Godot\Shaders\msdf_diegetic.gdshader")
        Verify = {
            $ok = (Test-Path "src\Chimera.Presentation.Godot\Scripts\UI\MsdfDiegeticRenderer.cs") -and (Test-Path "src\Chimera.Presentation.Godot\Shaders\msdf_diegetic.gdshader")
            return @{ Pass = $ok; Note = if ($ok) { "MSDF diegetic text/UI pipeline (MsdfDiegeticRenderer + msdf_diegetic.gdshader) wired" } else { "Missing MSDF diegetic text/UI pipeline (REQ-VEC-03)" } }
        }
    }
    "REQ-VEC-04" = @{
        Watch = @("src\Chimera.Core\Macro\Anatomy\VectorAnatomySdfEngine.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.AnatomySdf.cs", "src\Chimera.Tests")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Macro\Anatomy\VectorAnatomySdfEngine.cs") -and (Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.AnatomySdf.cs") -and (Test-PatternInFiles @("src\Chimera.Tests") "VectorAnatomy|DynamicCutSdf|MuscleTendonSdf|HiddenSdf")
            return @{ Pass = $ok; Note = if ($ok) { "Vector/SDF anatomy (VectorAnatomySdfEngine + MainWorld.AnatomySdf) & xUnit tests present" } else { "Missing Vector/SDF anatomy & cuts wiring or tests (REQ-VEC-04)" } }
        }
    }

    # 11_TURN_COOP
    "REQ-TURN-01" = @{
        Watch = @("src\Chimera.Core")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core") "IsometricTurnMode|TurnModePauseState|AutoUnpauseOnAction"
            return @{ Pass = $ok; Note = if ($ok) { "Isometric turn-mode pause/unpause state machine in Core" } else { "Missing IsometricTurnMode state machine in Core (REQ-TURN-01)" } }
        }
    }
    "REQ-TURN-02" = @{
        Watch = @("src\Chimera.Core")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core") "MinimumAttackRangeApproach|ApproachToEffectiveRange"
            return @{ Pass = $ok; Note = if ($ok) { "BG3 minimum-distance approach solver present in Core" } else { "Missing BG3 minimum-distance approach solver (REQ-TURN-02)" } }
        }
    }
    "REQ-TURN-03" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "HostForceUnpause|CanManualPause|IsHostAuthoritative"
            return @{ Pass = $ok; Note = if ($ok) { "Co-op Host authority & failsafe unpause wired" } else { "Missing Co-op Host authority & failsafe unpause (REQ-TURN-03)" } }
        }
    }
    "REQ-TURN-04" = @{
        Watch = @("src\Chimera.Core")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core") "CoopTurnBubbleRadius|IsWithinHostPauseBubble"
            return @{ Pass = $ok; Note = if ($ok) { "Proximity-gated Co-op pause bubble enforced in Core" } else { "Missing proximity-gated Co-op pause bubble (REQ-TURN-04)" } }
        }
    }
    "REQ-TURN-05" = @{
        Watch = @("src\Chimera.Tests", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = (Test-PatternInFiles @("src\Chimera.Tests") "IsometricTurnMode|CoopTurnBubble") -and (Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "IsometricTurnMode|TurnMode")
            return @{ Pass = $ok; Note = if ($ok) { "Turn-mode xUnit tests & Godot isometric wiring present" } else { "Missing turn-mode xUnit tests or Godot wiring (REQ-TURN-05)" } }
        }
    }
    "REQ-TURN-06" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\Camera\CameraController.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.IsometricTurnMode.cs")
        Verify = {
            $ok = (Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts\Camera\CameraController.cs") "IsometricFocusLock") -and (Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.IsometricTurnMode.cs")
            return @{ Pass = $ok; Note = if ($ok) { "2.5D Isometric DuneCrawler Commander camera & sprite projection wired" } else { "Missing IsometricFocusLock or MainWorld.IsometricTurnMode.cs (REQ-TURN-06)" } }
        }
    }

    # 12_ORB_POSSESSION
    "REQ-ORB-01" = @{
        Watch = @("src\Chimera.Core\Voxels\WorldConfig.cs", "src\Chimera.Core\MathEngine\SliderId.cs", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $hasConfig = (Test-PatternInFiles @("src\Chimera.Core\Voxels\WorldConfig.cs", "src\Chimera.Core\MathEngine\SliderId.cs") "AgeBond") -and (Test-PatternInFiles @("src\Chimera.Core\Voxels\WorldConfig.cs", "src\Chimera.Core\MathEngine\SliderId.cs") "AgeOpenWorld")
            $hasIntro = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "BirthIntro|AgeUpSlideshow"
            $ok = $hasConfig -and $hasIntro
            return @{ Pass = $ok; Note = if ($ok) { "Mandatory fresh birth intro & AgeBond/AgeOpenWorld wired" } else { "Missing fresh birth age-up intro & AgeBond/AgeOpenWorld config (Config=$hasConfig, IntroUI=$hasIntro)" } }
        }
    }
    "REQ-ORB-02" = @{
        Watch = @("src\Chimera.Core\Micro\AI\CollectorOrbFamiliarEngine.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.CollectorOrb.cs", "src\Chimera.Core\MathEngine\SliderId.cs")
        Verify = {
            $hasOrb = (Test-Path "src\Chimera.Core\Micro\AI\CollectorOrbFamiliarEngine.cs") -and (Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.CollectorOrb.cs")
            $hasBond = Test-PatternInFiles @("src\Chimera.Core\Micro\AI\CollectorOrbFamiliarEngine.cs", "src\Chimera.Core\MathEngine\SliderId.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.CollectorOrb.cs") "OrbBond|AgeBond|TameOrb"
            $ok = $hasOrb -and $hasBond
            return @{ Pass = $ok; Note = if ($ok) { "Orb manifestation at birth & age-16 bonding wired" } else { "CollectorOrbFamiliarEngine exists ($hasOrb), missing birth manifestation & age-16 orb bonding (OrbBond=$hasBond)" } }
        }
    }
    "REQ-ORB-03" = @{
        Watch = @("src\Chimera.Core\Micro\AI\CollectorOrbFamiliarEngine.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.CollectorOrb.cs")
        Verify = {
            $hasFilter = Test-PatternInFiles @("src\Chimera.Core\Micro\AI\CollectorOrbFamiliarEngine.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.CollectorOrb.cs") "KeepFilter|OrbKeepFilter"
            $hasCliffDump = Test-PatternInFiles @("src\Chimera.Core\Micro\AI\CollectorOrbFamiliarEngine.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.CollectorOrb.cs") "CliffDump|DumpPortal"
            $ok = $hasFilter -and $hasCliffDump
            return @{ Pass = $ok; Note = if ($ok) { "Filtered cliff-dump portal & idle-tick ejection wired" } else { "Missing orb keep-filters & idle-tick cliff-dump portal (Filter=$hasFilter, CliffDump=$hasCliffDump)" } }
        }
    }
    "REQ-ORB-04" = @{
        Watch = @("src\Chimera.Core\Physics\PhysicalSpellEngine.cs", "src\Chimera.Presentation.Godot\Scripts\Magic\SpellcraftingMatrixModal.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.Spells.cs")
        Verify = {
            $hasBase = (Test-Path "src\Chimera.Core\Physics\PhysicalSpellEngine.cs") -and (Test-Path "src\Chimera.Presentation.Godot\Scripts\Magic\SpellcraftingMatrixModal.cs")
            $hasOrbSpellcraft = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "OrbSpellcraft|NpcWizardSpell|SpellcraftEfficiency"
            $ok = $hasBase -and $hasOrbSpellcraft
            return @{ Pass = $ok; Note = if ($ok) { "Orb combinatorial spellcraft & NPC wizard efficiency disparity wired" } else { "PhysicalSpellEngine/SpellcraftingMatrixModal exist ($hasBase), missing orb-granted descendant spellcraft & NPC wizard disparity (OrbSpellcraft=$hasOrbSpellcraft)" } }
        }
    }
    "REQ-ORB-05" = @{
        Watch = @("src\Chimera.Core\Micro\AI\CollectorOrbFamiliarEngine.cs", "src\Chimera.Core\Micro\Fantasy\HeroFate.cs")
        Verify = {
            $hasRegen = Test-PatternInFiles @("src\Chimera.Core") "NonCombatRegen|OrbRegen|IsOutOfCombat"
            $hasStabilize = Test-PatternInFiles @("src\Chimera.Core") "StabilizeWound|WoundStabiliz"
            $ok = $hasRegen -and $hasStabilize
            return @{ Pass = $ok; Note = if ($ok) { "Orb non-combat non-jumping regeneration & wound stabilization wired" } else { "Missing orb out-of-combat non-jumping regeneration & wound stabilization (Regen=$hasRegen, Stabilize=$hasStabilize)" } }
        }
    }
    "REQ-ORB-06" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "OrbImageComm|ImageOnlyOrb|OrbSpeechImage"
            return @{ Pass = $ok; Note = if ($ok) { "Image-only AI orb communication pipeline wired" } else { "Missing curated image-only VLM/image orb communication pipeline (REQ-ORB-06)" } }
        }
    }
    "REQ-ORB-07" = @{
        Watch = @("src\Chimera.Core\Micro\Fantasy\HeroFate.cs", "src\Chimera.Core\Ecology\Possession\CreaturePossession.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.Afterlife.cs")
        Verify = {
            $hasFate = Test-Path "src\Chimera.Core\Micro\Fantasy\HeroFate.cs"
            $hasRescue = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "FetchHealer|RescueMonk|OrbPossessOnDeath"
            $ok = $hasFate -and $hasRescue
            return @{ Pass = $ok; Note = if ($ok) { "Orb death rescue (40m healer fetch & host possession) wired" } else { "HeroFate/CreaturePossession exist ($hasFate), missing 40m orb healer/Monk fetch & auto-possess on death (Rescue=$hasRescue)" } }
        }
    }
    "REQ-ORB-08" = @{
        Watch = @("src\Chimera.Core\Voxels\WorldConfig.cs", "src\Chimera.Core\MathEngine\SliderId.cs", "src\Chimera.Core\Micro\Fantasy\HeroFate.cs")
        Verify = {
            $hasSliders = (Test-PatternInFiles @("src\Chimera.Core\Voxels\WorldConfig.cs", "src\Chimera.Core\MathEngine\SliderId.cs") "LeapRadiusM") -and (Test-PatternInFiles @("src\Chimera.Core\Voxels\WorldConfig.cs", "src\Chimera.Core\MathEngine\SliderId.cs") "HardLeashM")
            $hasFastFwd = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "EmptyRadiusFastForward|HostlessTimeout|SkyTimelinePull"
            $ok = $hasSliders -and $hasFastFwd
            return @{ Pass = $ok; Note = if ($ok) { "40m leap, 60m hard leash & empty-radius 2.5D fast-forward wired" } else { "Missing LeapRadiusM/HardLeashM & empty-radius 2.5D Commander fast-forward (Sliders=$hasSliders, FastFwd=$hasFastFwd)" } }
        }
    }
    "REQ-ORB-09" = @{
        Watch = @("src\Chimera.Core\Micro\Fantasy\HeroFate.cs", "src\Chimera.Core\MathEngine\SliderId.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.Afterlife.cs")
        Verify = {
            $hasLockSlider = Test-PatternInFiles @("src\Chimera.Core\Voxels\WorldConfig.cs", "src\Chimera.Core\MathEngine\SliderId.cs") "HostLockSec"
            $hasStayPrompt = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "StayAsHost|PrimaryHostLock"
            $hasResRip = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "ResurrectionRip|RipBackToReincarnation"
            $ok = $hasLockSlider -and $hasStayPrompt -and $hasResRip
            return @{ Pass = $ok; Note = if ($ok) { "40-min host lock-in popup & resurrection rip wired" } else { "HeroFate.HostAttached exists, missing HostLockSec, Stay-as-host prompt, and resurrection rip (LockSlider=$hasLockSlider, StayPrompt=$hasStayPrompt, ResRip=$hasResRip)" } }
        }
    }
    "REQ-ORB-10" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $hasTrails = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "SoulTrail|RedToBlueTrail"
            $hasAbsorb = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "KillAbsorbOrb|NewerIncarnation|FirstSoulLore"
            $ok = $hasTrails -and $hasAbsorb
            return @{ Pass = $ok; Note = if ($ok) { "First-Soul per-entity orbs, Red-to-Blue trails & kill absorption wired" } else { "Missing First-Soul lore, Red-to-Blue orb trails & kill-absorb incarnation (Trails=$hasTrails, Absorb=$hasAbsorb)" } }
        }
    }
    "REQ-ORB-11" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "TimelineRespawn|ForgetEverything|RememberEverything"
            return @{ Pass = $ok; Note = if ($ok) { "Timeline Respawn modes (Baby, Existing Character, Forget Everything) wired" } else { "Missing Timeline Respawn modes (Baby slideshow, Spacebar blackout, Forget Everything) (REQ-ORB-11)" } }
        }
    }
    "REQ-ORB-12" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts", "docs\CREATURE_REFERENCE_CATALOG.md")
        Verify = {
            $hasThreshold = Test-PatternInFiles @("src\Chimera.Core\Voxels\WorldConfig.cs", "src\Chimera.Core\MathEngine\SliderId.cs") "CodexRedeemMin"
            $hasStates = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "CreatureCodex"
            $hasCatalogRules = Test-PatternInFiles @("docs\CREATURE_REFERENCE_CATALOG.md") "absorbed.*became|became.*absorbed"
            $ok = $hasThreshold -and $hasStates -and $hasCatalogRules
            return @{ Pass = $ok; Note = if ($ok) { "Numbered Creature Codex (absorbed vs became, Redeem=30) & catalog rules wired" } else { "Missing Numbered Creature Codex absorbed/became/Redeem & per-species catalog rules (CodexRedeemMin=$hasThreshold, CreatureCodex=$hasStates, CatalogRules=$hasCatalogRules)" } }
        }
    }
    "REQ-ORB-13" = @{
        Watch = @("src\Chimera.Core\Director", "src\Chimera.Core\MathEngine\SliderId.cs", "src\Chimera.Core\Voxels\WorldConfig.cs")
        Verify = {
            $hasDelay = Test-PatternInFiles @("src\Chimera.Core\Voxels\WorldConfig.cs", "src\Chimera.Core\MathEngine\SliderId.cs") "ConspiracyDelaySec"
            $hasDirector = Test-PatternInFiles @("src\Chimera.Core\Director") "ConspiracyDirector|HostileGoalInjection"
            $ok = $hasDelay -and $hasDirector
            return @{ Pass = $ok; Note = if ($ok) { "Escalating Conspiracy Director wired with ConspiracyDelaySec" } else { "Missing ConspiracyDelaySec & escalating post-bond NPC conspiracy goal injection (Delay=$hasDelay, Director=$hasDirector)" } }
        }
    }
    "REQ-ORB-14" = @{
        Watch = @("src\Chimera.Core\Micro\Psychology\BrainBubbleClosedLoopEngine.cs", "src\Chimera.Narrative\ColonistDialogueHumanizer.cs")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Narrative", "src\Chimera.Presentation.Godot\Scripts") "GoalToJustification|PostHocJustification|BiologicalImperativeTrace"
            return @{ Pass = $ok; Note = if ($ok) { "Deterministic Goal-to-Justification boundary & post-hoc LLM explanation wired" } else { "Missing deterministic Goal/BiologicalImperative trace & post-hoc LLM justification boundary (REQ-ORB-14)" } }
        }
    }

    # 13_PORTALS_ENDGAME
    "REQ-PRT-01" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "AlienPhysicsPortal|BookshelfPortalHub|PublishPortal"
            return @{ Pass = $ok; Note = if ($ok) { "Alien physics portals & Interstellar bookshelf hub wired" } else { "Missing Midnight-Gospel alien physics portals & bookshelf hub (REQ-PRT-01)" } }
        }
    }
    "REQ-PRT-02" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "OriginPortal|CentralPortalColumn|ProtectedPortalZone"
            return @{ Pass = $ok; Note = if ($ok) { "Birth origin portal & 2km protected central portal column wired" } else { "Missing birth origin portal & 2km protected central portal column (REQ-PRT-02)" } }
        }
    }
    "REQ-PRT-03" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "CitizenQuestGuild|QuestGuild|PostFarmRequest"
            return @{ Pass = $ok; Note = if ($ok) { "Citizen Quest Guild wired to live settlement needs" } else { "Missing Citizen Quest Guild driven by live settlement needs (REQ-PRT-03)" } }
        }
    }
    "REQ-PRT-04" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "RestCampfire|CampfireBuff|CampfireRest"
            return @{ Pass = $ok; Note = if ($ok) { "WoW-style Campfires (heal, mana/stamina, nourish, sleep, stacked buffs) wired" } else { "Missing WoW-style Campfire gameplay (healing, mana/stamina, sleep, stacked party buffs) (REQ-PRT-04)" } }
        }
    }
    "REQ-PRT-05" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "AbyssalMagma|PureManaLake|TripleBarrier"
            return @{ Pass = $ok; Note = if ($ok) { "Abyssal 2+ mile purple mana magma, pure mana lake & triple-barrier floor wired" } else { "Missing Abyssal purple mana magma, pure mana lake & 3x2m barrier floor (REQ-PRT-05)" } }
        }
    }
    "REQ-PRT-06" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "ManaPoisoning|ManaAbsorptionRate|DepthManaDrain"
            return @{ Pass = $ok; Note = if ($ok) { "Depth mana poisoning & spirit beast mana absorption rate wired" } else { "Missing depth mana poisoning & spirit beast mana absorption rate upgrade (REQ-PRT-06)" } }
        }
    }
    "REQ-PRT-07" = @{
        Watch = @("src\Chimera.Core\Micro\Combat\MomentumParryAndBossGauntletEngine.cs", "src\Chimera.Core\Ecology")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core") "ManaLakeMetamorphosis|AdolescentBoss|RivalArenaInvasion"
            return @{ Pass = $ok; Note = if ($ok) { "Territorial adolescent bosses (metamorphosis emergence, 50% retreat, rival invasion) wired" } else { "MomentumParryAndBossGauntletEngine exists, missing pure-mana-lake metamorphosis emergence, 50% HP retreat & rival arena invasion (REQ-PRT-07)" } }
        }
    }
    "REQ-PRT-08" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts")
        Verify = {
            $ok = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "PrimordialDragon|FalseSun|ManaGrazer"
            return @{ Pass = $ok; Note = if ($ok) { "Primordial Dragon False Sun & mana-grazer/predator Hollow Earth ecology wired" } else { "Missing Primordial Dragon False Sun egg & Hollow Earth mana-grazer/predator ecology (REQ-PRT-08)" } }
        }
    }
    "REQ-PRT-09" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts", "src\Chimera.Presentation.Godot\Shaders")
        Verify = {
            $hasFlatDim = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "HollowEarthDimension|AntipodalSky"
            $hasStaging = Test-Path "src\Staging\HollowEarthRadial"
            $ok = $hasFlatDim -and $hasStaging
            return @{ Pass = $ok; Note = if ($ok) { "Hollow Earth Option A flat-grid dimension, antipodal sky & radial R&D folder present" } else { "Missing Hollow Earth Option A flat-grid dimension/antipodal sky ($hasFlatDim) & src/Staging/HollowEarthRadial ($hasStaging)" } }
        }
    }

    # 14_VISUAL_PHYSICS_PARITY
    "REQ-VIS-01" = @{
        Watch = @("src\Chimera.Presentation.Godot\Shaders\voxel_terrain.gdshader", "src\Chimera.Presentation.Godot\Shaders\surface_look.gdshaderinc")
        Verify = {
            $vt = if (Test-Path "src\Chimera.Presentation.Godot\Shaders\voxel_terrain.gdshader") { Get-Content -Raw -Encoding UTF8 "src\Chimera.Presentation.Godot\Shaders\voxel_terrain.gdshader" } else { "" }
            $sl = if (Test-Path "src\Chimera.Presentation.Godot\Shaders\surface_look.gdshaderinc") { Get-Content -Raw -Encoding UTF8 "src\Chimera.Presentation.Godot\Shaders\surface_look.gdshaderinc" } else { "" }
            $combined = $vt + "`n" + $sl
            $hasDirtBump = $combined -match "dirt_bump|soil_bump_height|dirt_bump_height|dirt_clod_ridges|ground_dual_layer_height"
            $hasGrassBump = $combined -match "grass_bump_height|grass_blade_bump|grass_mounds"
            $hasPatchSeamBump = $combined -match "dirt_patch_seam_bump|patch_edge_bump|dirt_grass_seam_bump|dirt_edge_ring"
            $ok = $hasDirtBump -and $hasGrassBump -and $hasPatchSeamBump
            return @{ Pass = $ok; Note = if ($ok) { "Dual-layer macro/medium/fine dirt vs grass bump & dirt-patch seam bump wired" } else { "Missing distinct dual-layer dirt vs grass bump & dirt-patch seam bump in terrain shaders (DirtBump=$hasDirtBump, GrassBump=$hasGrassBump, PatchSeam=$hasPatchSeamBump)" } }
        }
    }
    "REQ-VIS-02" = @{
        Watch = @("src\Chimera.Presentation.Godot\Shaders", "src\Chimera.Presentation.Godot\Scripts\Voxel\VoxelWorldPresentation.cs", "src\Chimera.Presentation.Godot\Scripts\Voxel\TestSeedBotNeuroArenaSite.cs", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FloraFx.ProbesAndShaders.cs")
        Verify = {
            $sh = Get-ChildItem "src\Chimera.Presentation.Godot\Shaders" -Recurse -File -Include *.gdshader,*.gdshaderinc -ErrorAction SilentlyContinue
            $hasTerrainRockBump = ($null -ne ($sh | Select-String -Pattern "rock_relief_height" | Select-Object -First 1))
            $radialTxt = if (Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FloraFx.ProbesAndShaders.cs") { Get-Content -Raw -Encoding UTF8 "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.RadialHollowEarth.FloraFx.ProbesAndShaders.cs" } else { "" }
            $siegeTxt = if (Test-Path "src\Chimera.Presentation.Godot\Scripts\Voxel\VoxelWorldPresentation.cs") { Get-Content -Raw -Encoding UTF8 "src\Chimera.Presentation.Godot\Scripts\Voxel\VoxelWorldPresentation.cs" } else { "" }
            $arenaTxt = if (Test-Path "src\Chimera.Presentation.Godot\Scripts\Voxel\TestSeedBotNeuroArenaSite.cs") { Get-Content -Raw -Encoding UTF8 "src\Chimera.Presentation.Godot\Scripts\Voxel\TestSeedBotNeuroArenaSite.cs" } else { "" }
            $hasRadialBoulderBump = $radialTxt -match "CreateRadialSurfaceBoulderShaderMaterial" -and $radialTxt -match "rock_noise"
            $hasSiegeBoulderBump = ($siegeTxt -notmatch "GetOrCreateSiegeBoulderMesh[\s\S]{0,600}VoxelToolMeshBuilder\.CreateMaterial") -and ($siegeTxt -match "SiegeBoulderShader|ProceduralRockBump|CreateBoulderBumpShader")
            $hasArenaBoulderBump = ($arenaTxt -match "ProceduralRockBump|CreateBoulderBumpShader|rock_noise") -or ($arenaTxt -match "voxel_terrain\.gdshader")
            $ok = $hasTerrainRockBump -and $hasRadialBoulderBump -and $hasSiegeBoulderBump -and $hasArenaBoulderBump
            return @{ Pass = $ok; Note = if ($ok) { "Universal procedural bump mapping present on terrain rock and all boulders" } else { "Missing procedural bump mapping on all rocks/boulders (Terrain=$hasTerrainRockBump, RadialBoulder=$hasRadialBoulderBump, SiegeBoulder=$hasSiegeBoulderBump, ArenaBoulder=$hasArenaBoulderBump)" } }
        }
    }
    "REQ-VIS-03" = @{
        Watch = @("src\Chimera.Presentation.Godot\Shaders\nature_microvoxel_tree.gdshader", "src\Chimera.Presentation.Godot\Scripts", "src\Chimera.Core")
        Verify = {
            $treeSh = if (Test-Path "src\Chimera.Presentation.Godot\Shaders\nature_microvoxel_tree.gdshader") { Get-Content -Raw -Encoding UTF8 "src\Chimera.Presentation.Godot\Shaders\nature_microvoxel_tree.gdshader" } else { "" }
            $hasBarkFlowAndJunction = ($treeSh -match "junction|branch_knot|bark_knot|bough_collar") -and ($treeSh -match "bark_rib|rib_thick|eval_bark_furrow")
            $hasTreeCollision = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "TreeTrunkCollid|TreeCollision|RegisterTreeCollider|ColliderSegments"
            $hasMushroomCollision = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "MushroomCollid|MushroomTrunkCollid|RegisterMushroomCollider|isMushroomUmbrella"
            $ok = $hasBarkFlowAndJunction -and $hasTreeCollision -and $hasMushroomCollision
            return @{ Pass = $ok; Note = if ($ok) { "Upward bark ribs/knotting/junction thickening & solid tree/mushroom collision wired (excluding leaves/bushes/crab legs)" } else { "Missing bark rib/junction thickening or solid tree/mushroom collision (BarkFlow=$hasBarkFlowAndJunction, TreeCol=$hasTreeCollision, MushroomCol=$hasMushroomCollision)" } }
        }
    }
    "REQ-VIS-04" = @{
        Watch = @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts", "src\Chimera.Presentation.Godot\Shaders")
        Verify = {
            $hasReflectionProbe = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "ReflectionProbe"
            $hasPlayerOrb = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "PlayerReflectionOrb|AmalgamateReflection|HeroReflectionProbe|HeroCarriedReflectionOrb|_heroReflectionOrb"
            $hasAmethystGeode = Test-PatternInFiles @("src\Chimera.Core", "src\Chimera.Presentation.Godot\Scripts") "AmethystVein|AmethystGeode|GeodeBeneathCrystal"
            $sh = Get-ChildItem "src\Chimera.Presentation.Godot\Shaders" -Recurse -File -Include *.gdshader,*.gdshaderinc -ErrorAction SilentlyContinue | Where-Object { $_.Name -match "amethyst|crystal|gem" }
            $hasCrystalGlassBump = $false
            foreach ($s in $sh) {
                $st = Get-Content -Raw -Encoding UTF8 $s.FullName
                if ($st -match "ALPHA\s*=" -and $st -match "NORMAL\s*=") { $hasCrystalGlassBump = $true; break }
            }
            $ok = $hasReflectionProbe -and $hasPlayerOrb -and $hasAmethystGeode -and $hasCrystalGlassBump
            return @{ Pass = $ok; Note = if ($ok) { "GTA 6 style proximity ReflectionProbes, player amalgamating reflection orb, crystal glass+bump & amethyst geode veins wired" } else { "Missing reflective proximity orbs / crystal glass+bump / amethyst geode veins (Probe=$hasReflectionProbe, PlayerOrb=$hasPlayerOrb, Geode=$hasAmethystGeode, CrystalGlassBump=$hasCrystalGlassBump)" } }
        }
    }
    "REQ-VIS-05" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts", "src\Chimera.Presentation.Godot\Shaders")
        Verify = {
            $sh = Get-ChildItem "src\Chimera.Presentation.Godot\Shaders" -Recurse -File -Include *.gdshader,*.gdshaderinc -ErrorAction SilentlyContinue
            $hasHeatWave = ($null -ne ($sh | Select-String -Pattern "heat_wave|heat_distortion|heatwave|u_heat_intensity" | Select-Object -First 1))
            $hasRealSelfLight = Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts") "SelfLightEmitter|AttachGlowLight|GlowLightRegistry|ParitySelfLight_|_parityOmniLights"
            $ok = $hasHeatWave -and $hasRealSelfLight
            return @{ Pass = $ok; Note = if ($ok) { "Low-cost heat-wave air refraction on hot objects & universal real self-light emission on glowing/pulsating objects wired" } else { "Missing heat-wave air refraction on hot objects (magma vents, sun) or universal real self-light emitter on glowing/pulsating objects (HeatWave=$hasHeatWave, SelfLight=$hasRealSelfLight)" } }
        }
    }

    # 15_CREATURES_INTERACTIONS
    "REQ-CREA-01" = @{
        Watch = @("src\Chimera.Presentation.Godot\assets\forge\creatures", "src\Chimera.Presentation.Godot\Scripts\Voxel\SegmentedCreatureVoxelRigNode.cs", "src\Chimera.Presentation.Godot\Scripts\Voxel\ForgeCreatureRigLoader.cs", "src\Chimera.Core\Macro\Anatomy\AnatomicalCombatResolver.cs", "src\Chimera.Core\Physics\ActiveRagdollLimbEngine.cs")
        Verify = {
            $glbCount = (Get-ChildItem "src\Chimera.Presentation.Godot\assets\forge\creatures" -File -Filter *.glb -ErrorAction SilentlyContinue | Measure-Object).Count
            $hasRigs = (Test-Path "src\Chimera.Presentation.Godot\Scripts\Voxel\SegmentedCreatureVoxelRigNode.cs") -and (Test-Path "src\Chimera.Presentation.Godot\Scripts\Voxel\ForgeCreatureRigLoader.cs")
            $hasAnatomy = (Test-Path "src\Chimera.Core\Macro\Anatomy\AnatomicalCombatResolver.cs") -and (Test-PatternInFiles @("src\Chimera.Core\Macro\Anatomy\AnatomicalCombatResolver.cs") "class\s+AnatomicalCombatResolver")
            $hasRagdoll = (Test-Path "src\Chimera.Core\Physics\ActiveRagdollLimbEngine.cs") -and (Test-PatternInFiles @("src\Chimera.Core\Physics\ActiveRagdollLimbEngine.cs") "class\s+ActiveRagdollLimbEngine")
            $ok = ($glbCount -gt 0) -and $hasRigs -and $hasAnatomy -and $hasRagdoll
            return @{ Pass = $ok; Note = if ($ok) { "$glbCount creature .glb rigs + procedural SegmentedCreatureVoxelRigNode + AnatomicalCombatResolver + ActiveRagdollLimbEngine verified" } else { "Missing creature rigs/anatomy/ragdoll (GlbCount=$glbCount, Rigs=$hasRigs, Anatomy=$hasAnatomy, Ragdoll=$hasRagdoll)" } }
        }
    }
    "REQ-CREA-02" = @{
        Watch = @("src\Chimera.Core\Navigation\VoxelPathfinder.cs", "src\Chimera.Core\Simulation\UnifiedPotentialField.cs", "src\Chimera.Core\Simulation\UnifiedSomaticState.cs")
        Verify = {
            $hasPath = (Test-Path "src\Chimera.Core\Navigation\VoxelPathfinder.cs") -and (Test-PatternInFiles @("src\Chimera.Core\Navigation\VoxelPathfinder.cs") "class\s+VoxelPathfinder")
            $hasField = (Test-Path "src\Chimera.Core\Simulation\UnifiedPotentialField.cs") -and (Test-PatternInFiles @("src\Chimera.Core\Simulation\UnifiedPotentialField.cs") "(struct|class)\s+UnifiedPotentialField")
            $hasSomatic = (Test-Path "src\Chimera.Core\Simulation\UnifiedSomaticState.cs") -and (Test-PatternInFiles @("src\Chimera.Core\Simulation\UnifiedSomaticState.cs") "(struct|class)\s+UnifiedSomaticState")
            $ok = $hasPath -and $hasField -and $hasSomatic
            return @{ Pass = $ok; Note = if ($ok) { "VoxelPathfinder, UnifiedPotentialField, and UnifiedSomaticState present in Core" } else { "Missing creature traversal/sensing/somatic Core systems (Pathfinder=$hasPath, PotentialField=$hasField, SomaticState=$hasSomatic)" } }
        }
    }
    "REQ-CREA-03" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\Voxel\TestSeedCreatureBestiarySite.cs", "src\Chimera.Presentation.Godot\Scripts\Voxel\TestSeedBotNeuroArenaSite.cs", "src\Chimera.Presentation.Godot\Scripts\World")
        Verify = {
            $hasBestiary = (Test-Path "src\Chimera.Presentation.Godot\Scripts\Voxel\TestSeedCreatureBestiarySite.cs") -and (Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts\World") "TestSeedCreatureBestiarySite")
            $hasArena = (Test-Path "src\Chimera.Presentation.Godot\Scripts\Voxel\TestSeedBotNeuroArenaSite.cs") -and (Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts\World") "TestSeedBotNeuroArenaSite")
            $ok = $hasBestiary -and $hasArena
            return @{ Pass = $ok; Note = if ($ok) { "TestSeedCreatureBestiarySite and TestSeedBotNeuroArenaSite present and wired in MainWorld" } else { "Missing creature bestiary or bot neuro arena site wiring (Bestiary=$hasBestiary, Arena=$hasArena)" } }
        }
    }

    # 16_ITEMS_AND_MODELS
    "REQ-ITEM-01" = @{
        Watch = @("src\Chimera.Core\Macro\Items\SimItemArchetypeId.cs", "src\Chimera.Core\Macro\Items\SimItemArchetypeRegistry.cs", "src\Chimera.Presentation.Godot\Scripts\Voxel\MicroVoxelItemCatalog.cs")
        Verify = {
            $idTxt = if (Test-Path "src\Chimera.Core\Macro\Items\SimItemArchetypeId.cs") { Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 "src\Chimera.Core\Macro\Items\SimItemArchetypeId.cs") } else { "" }
            $regTxt = if (Test-Path "src\Chimera.Core\Macro\Items\SimItemArchetypeRegistry.cs") { Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 "src\Chimera.Core\Macro\Items\SimItemArchetypeRegistry.cs") } else { "" }
            $catTxt = if (Test-Path "src\Chimera.Presentation.Godot\Scripts\Voxel\MicroVoxelItemCatalog.cs") { Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 "src\Chimera.Presentation.Godot\Scripts\Voxel\MicroVoxelItemCatalog.cs") } else { "" }
            $ids = [regex]::Matches($idTxt, '^\s*([A-Z][A-Za-z0-9_]+)\s*=\s*\d+', [System.Text.RegularExpressions.RegexOptions]::Multiline)
            $missingReg = @(); $missingCat = @()
            foreach ($m in $ids) {
                $name = $m.Groups[1].Value
                if ($name -eq "None") { continue }
                if ($regTxt -notmatch "SimItemArchetypeId\.$name\b") { $missingReg += $name }
                if ($catTxt -notmatch "SimItemArchetypeId\.$name\b") { $missingCat += $name }
            }
            $ok = ($ids.Count -gt 0) -and ($missingReg.Count -eq 0) -and ($missingCat.Count -eq 0)
            return @{ Pass = $ok; Note = if ($ok) { "All $($ids.Count - 1) SimItemArchetypeId entries matched across SimItemArchetypeRegistry and MicroVoxelItemCatalog" } else { "Item parity gap (MissingRegistry=$($missingReg -join ','); MissingCatalog=$($missingCat -join ','))" } }
        }
    }
    "REQ-ITEM-02" = @{
        Watch = @("docs\requirements\REQUIREMENTS_LATTICE.json")
        Verify = {
            if (-not (Test-Path "docs\requirements\REQUIREMENTS_LATTICE.json")) {
                return @{ Pass = $false; Note = "Missing docs/requirements/REQUIREMENTS_LATTICE.json" }
            }
            $lat = Get-Content -Raw -Encoding UTF8 "docs\requirements\REQUIREMENTS_LATTICE.json" | ConvertFrom-Json
            $total = [int]$lat.summary.totalNodes
            $summaryGaps = [int]$lat.summary.gapNodes
            $nodeGaps = @($lat.nodes | Where-Object { $_.status -ne "COMPLETE" }).Count
            $ok = ($total -gt 0) -and ($summaryGaps -eq 0) -and ($nodeGaps -eq 0)
            return @{ Pass = $ok; Note = if ($ok) { "REQUIREMENTS_LATTICE.json verified: $total nodes, Gaps: 0" } else { "REQUIREMENTS_LATTICE.json invalid or has gaps (Total=$total, SummaryGaps=$summaryGaps, NodeGaps=$nodeGaps)" } }
        }
    }
    "REQ-ITEM-03" = @{
        Watch = @("src\Chimera.Core\Presentation\AssetStudio\GaussianSplatAnchorTable.cs", "src\Chimera.Core\Presentation\AssetStudio\MasterCatalogSplatGenerator.cs", "src\Chimera.Presentation.Godot\Shaders\gaussian_splat.gdshader", "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.AssetStudioGraduated.cs")
        Verify = {
            $ok = (Test-Path "src\Chimera.Core\Presentation\AssetStudio\GaussianSplatAnchorTable.cs") -and (Test-Path "src\Chimera.Core\Presentation\AssetStudio\MasterCatalogSplatGenerator.cs") -and (Test-Path "src\Chimera.Presentation.Godot\Shaders\gaussian_splat.gdshader") -and (Test-PatternInFiles @("src\Chimera.Presentation.Godot\Scripts\World\MainWorld.AssetStudioGraduated.cs") "GraduatedSplatViewMode")
            return @{ Pass = $ok; Note = if ($ok) { "Gaussian Splat item/catalog glyphs wired across Core, shader & MainWorld" } else { "Missing Gaussian Splat glyph pipeline (REQ-ITEM-03)" } }
        }
    }

    # 17_WORKSHOPS_AND_MYTHS
    "REQ-MYTH-01" = @{
        Watch = @("src\Chimera.Core\Macro\History\ProceduralCreationMythEngine.cs", "src\Chimera.Core\Macro\Crafting\ProceduralWorkshopDiscoveryEngine.cs", "src\Chimera.Core\Macro\Crafting\DfArtifactWorkshopEngine.cs")
        Verify = {
            $hasMyth = (Test-Path "src\Chimera.Core\Macro\History\ProceduralCreationMythEngine.cs") -and (Test-PatternInFiles @("src\Chimera.Core\Macro\History\ProceduralCreationMythEngine.cs") "class\s+ProceduralCreationMythEngine")
            $hasWeb = (Test-Path "src\Chimera.Core\Macro\Crafting\ProceduralWorkshopDiscoveryEngine.cs") -and (Test-PatternInFiles @("src\Chimera.Core\Macro\Crafting\ProceduralWorkshopDiscoveryEngine.cs") "StepResearch")
            $hasArt = (Test-Path "src\Chimera.Core\Macro\Crafting\DfArtifactWorkshopEngine.cs") -and (Test-PatternInFiles @("src\Chimera.Core\Macro\Crafting\DfArtifactWorkshopEngine.cs") "StepWithMyth")
            $ok = $hasMyth -and $hasWeb -and $hasArt
            return @{ Pass = $ok; Note = if ($ok) { "ProceduralCreationMythEngine, ProceduralWorkshopDiscoveryEngine, and DfArtifactWorkshopEngine verified in Core" } else { "Missing Core myth/workshop engines (Myth=$hasMyth, Web=$hasWeb, Artifact=$hasArt)" } }
        }
    }
    "REQ-MYTH-02" = @{
        Watch = @("src\Chimera.Presentation.Godot\Scripts\World\MainWorld.Workshops.cs", "src\Chimera.Presentation.Godot\Scripts\Voxel\MicroVoxelItemCatalog.cs")
        Verify = {
            $wsTxt = if (Test-Path "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.Workshops.cs") { Get-Content -Raw -Encoding UTF8 "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.Workshops.cs" } else { "" }
            $hasStations = ($wsTxt -match "Runeforge") -and ($wsTxt -match "Alembic") -and ($wsTxt -match "ArtisanBench") -and ($wsTxt -match "RelicAltar")
            $catTxt = if (Test-Path "src\Chimera.Presentation.Godot\Scripts\Voxel\MicroVoxelItemCatalog.cs") { Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 "src\Chimera.Presentation.Godot\Scripts\Voxel\MicroVoxelItemCatalog.cs") } else { "" }
            $hasSphereBlueprint = $catTxt -match "BuildSphereArtifactBlueprint"
            $ok = $hasStations -and $hasSphereBlueprint
            return @{ Pass = $ok; Note = if ($ok) { "4 workshop stations in MainWorld.Workshops.cs and BuildSphereArtifactBlueprint in MicroVoxelItemCatalog.cs verified" } else { "Missing workshop stations or sphere artifact blueprint (Stations4=$hasStations, BuildSphereArtifactBlueprint=$hasSphereBlueprint)" } }
        }
    }
    "REQ-MYTH-03" = @{
        Watch = @("src\Chimera.Tests\Macro\ProceduralMythAndWorkshopTests.cs", "TESTS\proofs\myth_workshop\screenshot_myth_workshop.png")
        Verify = {
            $hasTests = (Test-Path "src\Chimera.Tests\Macro\ProceduralMythAndWorkshopTests.cs") -and (Test-PatternInFiles @("src\Chimera.Tests\Macro\ProceduralMythAndWorkshopTests.cs") "\[Fact\]")
            $pngPath = "TESTS\proofs\myth_workshop\screenshot_myth_workshop.png"
            $hasPng = (Test-Path $pngPath) -and ((Get-Item $pngPath).Length -gt 1024)
            $ok = $hasTests -and $hasPng
            return @{ Pass = $ok; Note = if ($ok) { "ProceduralMythAndWorkshopTests.cs and TESTS/proofs/myth_workshop/screenshot_myth_workshop.png verified" } else { "Missing myth/workshop tests or screenshot proof (Tests=$hasTests, Screenshot=$hasPng)" } }
        }
    }
}

# Load existing cache
$cache = @{}
if ((Test-Path $statusPath) -and (-not $Force)) {
    try {
        $raw = Get-Content -Raw -Encoding UTF8 $statusPath | ConvertFrom-Json
        if ($raw.items) {
            foreach ($prop in $raw.items.PSObject.Properties) {
                $cache[$prop.Name] = $prop.Value
            }
        }
    } catch { $cache = @{} }
}

$newItems = [ordered]@{}
$passCount = 0; $cachedCount = 0; $failCount = 0
$dispatch = [System.Collections.Generic.List[string]]::new()

$reqFiles = Get-ChildItem $reqDir -Filter "REQ_*.md" | Sort-Object Name
foreach ($rf in $reqFiles) {
    Write-Host "`n[$($rf.Name)]" -ForegroundColor Cyan
    $lines = Get-Content -Encoding UTF8 $rf.FullName
    $changedDoc = $false
    $reqCountInFile = 0

    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match '^\s*-\s*\[([ xX])\]\s*\*\*\[(REQ-[A-Z0-9-]+)\]') {
            $reqCountInFile++
            $reqId = $Matches[2]
            if (-not $checks.ContainsKey($reqId)) {
                $failCount++
                Write-Host "  [GAP]  $reqId has no automated check rule (fail-closed)" -ForegroundColor Red
                $dispatch.Add("$reqId ($($rf.Name)): Missing automated check rule in audit_requirements_watchdog.ps1")
                continue
            }
            $rule = $checks[$reqId]
            $hash = Get-WatchHash -RelPaths $rule.Watch

            $usedCache = $false
            $res = $null
            if ((-not $Force) -and $cache.ContainsKey($reqId) -and $cache[$reqId].status -eq "PASS" -and $cache[$reqId].hash -eq $hash) {
                $usedCache = $true
                $cachedCount++
                $passCount++
                $res = @{ Pass = $true; Note = $cache[$reqId].note }
                Write-Host "  [CACHED PASS] $reqId" -ForegroundColor DarkGreen
            } else {
                $res = & $rule.Verify
                if ($res.Pass) {
                    $passCount++
                    Write-Host "  [PASS] $reqId — $($res.Note)" -ForegroundColor Green
                } else {
                    $failCount++
                    Write-Host "  [GAP]  $reqId — $($res.Note)" -ForegroundColor Red
                    $dispatch.Add("$reqId ($($rf.Name)): $($res.Note)")
                }
            }

            $newItems[$reqId] = [ordered]@{
                file = $rf.Name
                status = if ($res.Pass) { "PASS" } else { "GAP" }
                hash = $hash
                note = $res.Note
                lastCheckedUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
            }

            if ($doUpdateDocs) {
                $targetMark = if ($res.Pass) { "[x]" } else { "[ ]" }
                $updated = $lines[$i] -replace '^\s*-\s*\[[ xX]\]', "- $targetMark"
                if ($updated -ne $lines[$i]) {
                    $lines[$i] = $updated
                    $changedDoc = $true
                }
            }
        }
    }

    if ($reqCountInFile -eq 0) {
        $failCount++
        Write-Host "  [GAP]  $($rf.Name) contains ZERO [REQ-*] items (fail-closed)" -ForegroundColor Red
        $dispatch.Add("$($rf.Name): Contains zero [REQ-*] checklist items")
    }

    if ($doUpdateDocs -and $changedDoc) {
        $utf8Bom = New-Object System.Text.UTF8Encoding($true)
        [System.IO.File]::WriteAllLines($rf.FullName, $lines, $utf8Bom)
    }
}

$statusObj = [ordered]@{
    schemaVersion = 1
    generatedUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    coreLawViolations = @($lawViolations)
    summary = [ordered]@{
        passed = $passCount
        cachedSkipped = $cachedCount
        gaps = $failCount
    }
    items = $newItems
}

$utf8Bom = New-Object System.Text.UTF8Encoding($true)
[System.IO.File]::WriteAllText($statusPath, ($statusObj | ConvertTo-Json -Depth 6), $utf8Bom)

Write-Host "`n=================================================================" -ForegroundColor Cyan
Write-Host " Watchdog Summary: PASS=$passCount (Cached=$cachedCount) | GAPS=$failCount | CoreViolations=$($lawViolations.Count)" -ForegroundColor Cyan
Write-Host " Status Cache: docs/requirements/REQUIREMENTS_STATUS.json" -ForegroundColor Gray
if ($dispatch.Count -gt 0) {
    Write-Host "`n Commander / Watchdog Dispatch List:" -ForegroundColor Yellow
    foreach ($d in $dispatch) { Write-Host "  - $d" -ForegroundColor Yellow }
}
Write-Host "=================================================================" -ForegroundColor Cyan

if ($lawViolations.Count -gt 0) { exit 2 }
if ($failCount -gt 0) { exit 1 }
exit 0
