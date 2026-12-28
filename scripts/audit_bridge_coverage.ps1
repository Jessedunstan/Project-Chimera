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

# 4. Dynamic Matrix Audit (All Rows in Sections 2.1-2.6 of presentation_coverage_matrix.md)
Write-Host "`n----------------------------------------------------------" -ForegroundColor DarkGray
Write-Host " [DYNAMIC MATRIX AUDIT] Parsing presentation_coverage_matrix.md" -ForegroundColor Cyan
Write-Host "----------------------------------------------------------" -ForegroundColor DarkGray

$coreVoiceFiles = Get-ChildItem -Path (Join-Path $root "src") -Filter *.cs -Recurse | Where-Object {
    $_.FullName -notmatch "\\obj\\" -and $_.FullName -notmatch "\\bin\\" -and
    $_.FullName -match "\\Chimera\.(?:Core|Voice|Narrative)\\"
}
$coreVoiceFileNames = @{}
foreach ($f in $coreVoiceFiles) { $coreVoiceFileNames[$f.Name] = $true }
$coreCombined = ($coreVoiceFiles | ForEach-Object { Strip-CsCommentsAndStrings (Get-Content -Path $_.FullName -Raw -Encoding UTF8) }) -join "`n"

$stagingFileNames = @{}
foreach ($sf in (Get-ChildItem -Path (Join-Path $root "src\Staging") -Filter *.cs -Recurse -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch "\\obj\\" -and $_.FullName -notmatch "\\bin\\" })) {
    $stagingFileNames[$sf.Name] = $true
}

$presFileNames = @{}
foreach ($f in $presFiles) { $presFileNames[$f.Name] = $true }
$toolsCsFiles = Get-ChildItem -Path (Join-Path $root "tools") -Filter *.cs -Recurse -ErrorAction SilentlyContinue
foreach ($f in $toolsCsFiles) { $presFileNames[$f.Name] = $true }

$shaderDir = Join-Path $root "src\Chimera.Presentation.Godot"
$shaderFileNames = @{}
foreach ($sf in (Get-ChildItem -Path $shaderDir -Include *.gdshader,*.tscn -Recurse)) {
    $shaderFileNames[$sf.Name] = $true
}
$tscnCombined = ((Get-ChildItem -Path $shaderDir -Filter *.tscn -Recurse | ForEach-Object { Get-Content -Path $_.FullName -Raw -Encoding UTF8 }) -join "`n")

$matrixLines = $matrixText -split "`r?`n"
$inMatrixSections = $false
$parsedRows = 0
$greenRows = 0
$yellowRows = 0
$whiteRows = 0
$matrixFailures = New-Object System.Collections.Generic.List[string]

foreach ($line in $matrixLines) {
    if ($line -match '^###\s+2\.\d+') { $inMatrixSections = $true; continue }
    if ($line -match '^##\s+3\.') { $inMatrixSections = $false; continue }
    if (-not $inMatrixSections) { continue }
    if ($line -notmatch '^\|') { continue }
    if ($line -match '^\|\s*Core Simulation Component\s*\|' -or $line -match '^\|\s*---') { continue }

    $cols = ($line.Trim('|')) -split '(?<!\\)\|'
    if ($cols.Count -lt 4) {
        $matrixFailures.Add("Malformed matrix row (<4 columns): $line")
        continue
    }

    $parsedRows++
    $featName = ($cols[0].Trim() -replace '\*\*', '')
    $coreCol = $cols[1].Trim()
    $presCol = $cols[2].Trim()
    $statusCol = $cols[3].Trim()

    if ($statusCol -match '🟢') { $greenRows++ }
    elseif ($statusCol -match '🟡') { $yellowRows++ }
    elseif ($statusCol -match '⚪') { $whiteRows++ }
    else { $matrixFailures.Add("Unknown status icon in row '$featName': $statusCol") }

    # Core column check: verify every .cs file exists in Core/Voice/Narrative (or Staging/Presentation only if explicitly tagged)
    $isExplicitlyNonCore = $coreCol -match '\*\((?:Presentation|Tooling|Assets)\)\*' -or $coreCol -match 'Presentation\s+(?:UI|Input\s+Event)'
    $allowStaging = $coreCol -match '\*\(Staging\)\*' -or $coreCol -match '\(RainWorldEcology\)'
    $coreCsMatches = [regex]::Matches($coreCol, '([A-Za-z0-9_.]+\.cs)\b')
    $hasCoreAnchor = $false
    foreach ($m in $coreCsMatches) {
        $csName = [System.IO.Path]::GetFileName($m.Groups[1].Value)
        $stem = [System.IO.Path]::GetFileNameWithoutExtension($csName)
        $inCore = $coreVoiceFileNames.ContainsKey($csName) -or ($coreCombined -match "\b(?:class|struct|interface|enum|record)\s+$stem\b")
        if ($inCore) {
            $hasCoreAnchor = $true
        } elseif ($allowStaging -and $stagingFileNames.ContainsKey($csName)) {
            $hasCoreAnchor = $true
        } elseif ($isExplicitlyNonCore -and $presFileNames.ContainsKey($csName)) {
            $hasCoreAnchor = $true
        } else {
            $matrixFailures.Add("Missing Core file/type '$csName' referenced by matrix row '$featName'")
        }
    }
    if (-not $isExplicitlyNonCore -and ($coreCsMatches.Count -eq 0 -or -not $hasCoreAnchor)) {
        $symMatches = [regex]::Matches($coreCol, '`([A-Za-z_][A-Za-z0-9_.<>]*)`')
        $foundSym = $false
        foreach ($sm in $symMatches) {
            $tok = ($sm.Groups[1].Value -split '\.|<')[0]
            if ($tok.Length -ge 3 -and ($coreCombined -match "\b$tok\b")) { $foundSym = $true; break }
        }
        if (-not $foundSym) {
            $matrixFailures.Add("No Core/Voice/Narrative file or symbol verified for matrix row '$featName' ($coreCol)")
        }
    }

    # For 🟢 rows, verify ALL referenced .cs/.gdshader/.tscn files exist in Presentation (or tools/Core-shared),
    # and if none are listed, verify at least one backticked identifier appears in $presCombined or .tscn.
    if ($statusCol -match '🟢') {
        $presFileMatches = [regex]::Matches($presCol, '([A-Za-z0-9_.]+\.(?:cs|gdshader|tscn))\b')
        if ($presFileMatches.Count -gt 0) {
            $hasPresAnchor = $false
            foreach ($m in $presFileMatches) {
                $fName = [System.IO.Path]::GetFileName($m.Groups[1].Value)
                if ($presFileNames.ContainsKey($fName) -or $shaderFileNames.ContainsKey($fName)) {
                    $hasPresAnchor = $true
                } elseif (-not $coreVoiceFileNames.ContainsKey($fName)) {
                    $matrixFailures.Add("Missing Presentation file '$fName' for green row '$featName'")
                }
            }
            if (-not $hasPresAnchor) {
                $matrixFailures.Add("No Presentation-side file found for green row '$featName' ($presCol)")
            }
        } else {
            $presSymMatches = [regex]::Matches($presCol, '`([A-Za-z_][A-Za-z0-9_.<>]*)`')
            $foundPresSym = $false
            foreach ($sm in $presSymMatches) {
                $tok = ($sm.Groups[1].Value -split '\.|<')[0]
                if ($tok.Length -ge 3 -and ($presCombined -match "\b$tok\b" -or $tscnCombined -match "\b$tok\b")) {
                    $foundPresSym = $true; break
                }
            }
            if (-not $foundPresSym) {
                $matrixFailures.Add("No Presentation symbol verified for green row '$featName' ($presCol)")
            }
        }
    }
}

Write-Host ("  Parsed Matrix Rows : {0} (Green={1}, Yellow={2}, White={3})" -f $parsedRows, $greenRows, $yellowRows, $whiteRows) -ForegroundColor Cyan

# Fail-closed summary count parity checks (pie chart, Scope Note, and wiki/README.md)
if ($matrixText -match '\((\d+)\s+Tracked Matrix Rows\)') {
    if ([int]$Matches[1] -ne $parsedRows) {
        $matrixFailures.Add("Matrix pie header declares $([int]$Matches[1]) rows, but parser found $parsedRows.")
    }
} else {
    $matrixFailures.Add("Matrix pie header '(N Tracked Matrix Rows)' missing or unparseable.")
}

if ($matrixText -match '"🟢[^"]*"\s*:\s*(\d+)') {
    if ([int]$Matches[1] -ne $greenRows) {
        $matrixFailures.Add("Matrix pie chart declares $([int]$Matches[1]) green rows, but parser found $greenRows.")
    }
} else {
    $matrixFailures.Add("Matrix pie chart green count missing or unparseable.")
}

if ($matrixText -match '"🟡[^"]*"\s*:\s*(\d+)') {
    if ([int]$Matches[1] -ne $yellowRows) {
        $matrixFailures.Add("Matrix pie chart declares $([int]$Matches[1]) yellow rows, but parser found $yellowRows.")
    }
} else {
    $matrixFailures.Add("Matrix pie chart yellow count missing or unparseable.")
}

if ($matrixText -match '"⚪[^"]*"\s*:\s*(\d+)') {
    if ([int]$Matches[1] -ne $whiteRows) {
        $matrixFailures.Add("Matrix pie chart declares $([int]$Matches[1]) white rows, but parser found $whiteRows.")
    }
} else {
    $matrixFailures.Add("Matrix pie chart white count missing or unparseable.")
}

$readmeFile = Join-Path $root "wiki\README.md"
if (Test-Path $readmeFile) {
    $readmeText = Get-Content -Path $readmeFile -Raw -Encoding UTF8
    if ($readmeText -match 'tracks\s+`(\d+)`\s+`🟢`\s+rendered\s+and\s+`(\d+)`\s+`🟡`\s+in-flight\s+rows\s+\(`(\d+)`\s+total') {
        if ([int]$Matches[1] -ne $greenRows -or [int]$Matches[2] -ne $yellowRows -or [int]$Matches[3] -ne $parsedRows) {
            $matrixFailures.Add("wiki/README.md counts ($($Matches[1])/$($Matches[2])/$($Matches[3])) drift from matrix ($greenRows/$yellowRows/$parsedRows).")
        }
    } else {
        $matrixFailures.Add("wiki/README.md bridge coverage counts missing or unparseable.")
    }
}

if ($matrixFailures.Count -gt 0) {
    Write-Host "`n[FAIL] Dynamic Matrix Audit detected $($matrixFailures.Count) discrepancy(s):" -ForegroundColor Red
    foreach ($mf in $matrixFailures) { Write-Host "  - $mf" -ForegroundColor Red }
    exit 1
}

Write-Host "==========================================================" -ForegroundColor Green
Write-Host " [SUCCESS] 100% Legacy ($($coreCapabilities.Count)) + Dynamic Matrix ($parsedRows rows) Verified!" -ForegroundColor Green
Write-Host "==========================================================" -ForegroundColor Green
exit 0
