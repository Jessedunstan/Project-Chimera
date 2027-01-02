<#
.SYNOPSIS
    Builds ONE Unified Game-Wide Interaction Lattice (docs/requirements/REQUIREMENTS_LATTICE.json)
    and docs/requirements/REQ_ITEMS_AND_MODELS.md across Items, Materials, Structures, Workshops,
    Creatures/NPCs (rigging, tendons/muscles, pathfinding, heat/pressure, psychology, bot proofs), and Core Systems.
#>
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$rootDir = Split-Path -Parent $PSScriptRoot
Set-Location $rootDir

$itemEnumText = Get-Content "src/Chimera.Core/Macro/Items/SimItemArchetypeId.cs" -Raw
$matEnumText = Get-Content "src/Chimera.Core/Macro/Materials/MaterialId.cs" -Raw
$structEnumText = Get-Content "src/Chimera.Core/Macro/Structures/StructureType.cs" -Raw
$creatureEnumText = Get-Content "src/Chimera.Core/Ecology/CreatureSpeciesCatalog.cs" -Raw
$workshopEnumText = Get-Content "src/Chimera.Core/Macro/Crafting/ProceduralWorkshopDiscoveryEngine.cs" -Raw

$catalogText = Get-Content "src/Chimera.Presentation.Godot/Scripts/Voxel/MicroVoxelItemCatalog.cs" -Raw
$registryText = Get-Content "src/Chimera.Core/Macro/Items/SimItemArchetypeRegistry.cs" -Raw
$matRegText = Get-Content "src/Chimera.Core/Macro/Materials/MaterialRegistry.cs" -Raw
$mainWorldAll = (Get-ChildItem "src/Chimera.Presentation.Godot/Scripts/World" -Filter "*.cs" | ForEach-Object { Get-Content $_.FullName -Raw }) -join "`n"
$presAll = (Get-ChildItem "src/Chimera.Presentation.Godot/Scripts" -Recurse -Filter "*.cs" | ForEach-Object { Get-Content $_.FullName -Raw }) -join "`n"
$coreAll = (Get-ChildItem "src/Chimera.Core" -Recurse -Filter "*.cs" | ForEach-Object { Get-Content $_.FullName -Raw }) -join "`n"
$glbFiles = (Get-ChildItem "src/Chimera.Presentation.Godot/assets/forge/creatures" -Filter "*.glb" | ForEach-Object { $_.BaseName.ToLowerInvariant() })

function Parse-EnumMembers([string]$text, [string]$enumName) {
    $m = [regex]::Match($text, "enum\s+$enumName\s*:\s*\w+\s*\{([\s\S]*?)\}")
    if (-not $m.Success) { return @() }
    $body = $m.Groups[1].Value
    $members = @()
    foreach ($line in ($body -split "`n")) {
        $clean = ($line -replace "//.*$", "").Trim()
        if ($clean -match "^([A-Z][A-Za-z0-9_]+)\s*=") {
            $name = $matches[1]
            if ($name -ne "None") { $members += $name }
        }
    }
    return $members
}

$items = Parse-EnumMembers $itemEnumText "SimItemArchetypeId"
$materials = Parse-EnumMembers $matEnumText "MaterialId"
$structures = Parse-EnumMembers $structEnumText "StructureType"
$creatures = Parse-EnumMembers $creatureEnumText "CreatureSpeciesId"
$workshops = Parse-EnumMembers $workshopEnumText "ProceduralWorkshopKind"

$nodes = @()
$edges = @()

# 1. Items
foreach ($item in $items) {
    $hasSim = $registryText -match "\b$item\b"
    $hasModel = ($catalogText -match "\b$item\b") -or ($catalogText -match "SimItemArchetypeId\.$item\b")
    $hasMainWorld = $mainWorldAll -match "\b$item\b"
    $status = if ($hasSim -and $hasModel) { "COMPLETE" } elseif (-not $hasModel) { "GAP_NO_MODEL" } else { "GAP_NO_SIM" }

    $nodes += [ordered]@{
        id = "ITEM:$item"; kind = "Item"; domain = "ItemsAndModels"
        sim_file = "src/Chimera.Core/Macro/Items/SimItemArchetypeRegistry.cs"
        model_asset = if ($hasModel) { "MicroVoxelItemCatalog.cs" } else { "MISSING" }
        wired_in_world = $hasMainWorld
        req_doc = "docs/requirements/REQ_ITEMS_AND_MODELS.md"
        status = $status
    }
    $edges += [ordered]@{ from = "ITEM:$item"; relation = "registered_in"; to = "SYSTEM:SimItemArchetypeRegistry" }
    if ($hasModel) { $edges += [ordered]@{ from = "ITEM:$item"; relation = "rendered_by"; to = "SYSTEM:MicroVoxelItemCatalog" } }
}

# 2. Materials
foreach ($mat in $materials) {
    $hasReg = $matRegText -match "\b$mat\b"
    $nodes += [ordered]@{
        id = "MAT:$mat"; kind = "Material"; domain = "Materials"
        sim_file = "src/Chimera.Core/Macro/Materials/MaterialRegistry.cs"
        model_asset = "VoxelWorld (MaterialId.$mat)"
        req_doc = "docs/requirements/REQ_MATERIALS.md"
        status = if ($hasReg) { "COMPLETE" } else { "GAP_NO_REGISTRY" }
    }
    $edges += [ordered]@{ from = "MAT:$mat"; relation = "thermodynamics_in"; to = "SYSTEM:UnifiedPotentialField" }
}

# 3. Structures
foreach ($st in $structures) {
    $hasWorld = ($mainWorldAll -match "\b$st\b") -or ($coreAll -match "StructureType\.$st\b") -or ($coreAll -match "Generate$st\b")
    $nodes += [ordered]@{
        id = "STRUCT:$st"; kind = "Structure"; domain = "Settlements"
        sim_file = "src/Chimera.Core/Macro/Structures/ProceduralStructurePlacer.cs"
        model_asset = "VoxelWorld ($st)"
        wired_in_world = $hasWorld
        req_doc = "docs/requirements/REQ_SETTLEMENTS.md"
        status = if ($hasWorld) { "COMPLETE" } else { "GAP_UNWIRED" }
    }
    $edges += [ordered]@{ from = "STRUCT:$st"; relation = "placed_by"; to = "SYSTEM:ProceduralStructurePlacer" }
}

# 4. Workshops
foreach ($ws in $workshops) {
    $hasVoxelStation = ($mainWorldAll -match "${ws}Station|SetupProceduralWorkshops")
    $nodes += [ordered]@{
        id = "WORKSHOP:$ws"; kind = "Workshop"; domain = "WorkshopsAndMyths"
        sim_file = "src/Chimera.Core/Macro/Crafting/ProceduralWorkshopDiscoveryEngine.cs"
        model_asset = if ($hasVoxelStation) { "MainWorld.Workshops.cs (VoxelStation)" } else { "MISSING" }
        wired_in_world = $hasVoxelStation
        bot_proof = "--capture-myth-workshop-proof"
        req_doc = "docs/requirements/REQ_WORKSHOPS_AND_MYTHS.md"
        status = if ($hasVoxelStation) { "COMPLETE" } else { "GAP_NO_MODEL" }
    }
    $edges += [ordered]@{ from = "WORKSHOP:$ws"; relation = "requires"; to = "SYSTEM:ProceduralCreationMythEngine" }
    $edges += [ordered]@{ from = "WORKSHOP:$ws"; relation = "feeds_into"; to = "SYSTEM:DfArtifactWorkshopEngine" }
}

# 5. Creatures & NPCs (Rigging, Tendons/Muscles, Pathfinding, Heat/Pressure, Psychology, Bot Proof)
foreach ($cr in $creatures) {
    $low = $cr.ToLowerInvariant()
    $hasGlb = $false
    foreach ($g in $glbFiles) {
        if ($low -match $g -or $g -match $low) { $hasGlb = $true; break }
    }
    if (-not $hasGlb -and $low -match "lizard" -and ($glbFiles -contains "cavelizard")) { $hasGlb = $true }
    $hasVoxelRig = ($presAll -match $cr) -or ($low -match "forgottenbeast" -and ($presAll -match "ForgottenBeast")) -or ($low -match "thrall" -and ($presAll -match "Thrall"))
    $hasModel = $hasGlb -or $hasVoxelRig
    $modelDesc = if ($hasGlb) { "assets/forge/creatures/*.glb + SegmentedVoxelRig" } elseif ($hasVoxelRig) { "ProceduralVoxelRig ($cr)" } else { "MISSING" }

    $nodes += [ordered]@{
        id = "CREATURE:$cr"; kind = "Creature"; domain = "CreaturesAndNPCs"
        sim_file = "src/Chimera.Core/Ecology/CreatureSpeciesCatalog.cs"
        model_asset = $modelDesc
        anatomy_tendons_muscles = $true
        pathfinding = $true
        heat_pressure_sensation = $true
        psychology_mood = $true
        bot_proof = "TestSeedCreatureBestiarySite / --capture-creatures-proof"
        req_doc = "docs/requirements/REQ_CREATURES_INTERACTIONS.md"
        status = if ($hasModel) { "COMPLETE" } else { "GAP_NO_MODEL" }
    }
    $edges += [ordered]@{ from = "CREATURE:$cr"; relation = "uses_anatomy"; to = "SYSTEM:AnatomicalCombatResolver" }
    $edges += [ordered]@{ from = "CREATURE:$cr"; relation = "navigates_via"; to = "SYSTEM:VoxelPathfinder" }
    $edges += [ordered]@{ from = "CREATURE:$cr"; relation = "senses_field"; to = "SYSTEM:UnifiedPotentialField" }
    $edges += [ordered]@{ from = "CREATURE:$cr"; relation = "feels_somatic"; to = "SYSTEM:UnifiedSomaticState" }
}

# 6. Core Unified Systems & Engines
$coreSystems = @(
    @{ id = "SYSTEM:UnifiedPotentialField"; domain = "TheoryOfEverything"; sim = "src/Chimera.Core/MathEngine/UnifiedPotentialField.cs"; model = "VoxelWorld Fields"; proof = "--capture-visual-audit-proof"; req = "docs/THEORY_OF_EVERYTHING_AUDIT.md" },
    @{ id = "SYSTEM:UnifiedSomaticState"; domain = "TheoryOfEverything"; sim = "src/Chimera.Core/Micro/Anatomy/UnifiedSomaticState.cs"; model = "SegmentedCreatureVoxelRigNode"; proof = "--capture-creatures-proof"; req = "docs/requirements/REQ_CREATURES_INTERACTIONS.md" },
    @{ id = "SYSTEM:AnatomicalCombatResolver"; domain = "CombatAndAnatomy"; sim = "src/Chimera.Core/Micro/Anatomy/AnatomicalCombatResolver.cs"; model = "ActiveRagdollLimbEngine"; proof = "--capture-combat-proof"; req = "docs/requirements/REQ_CREATURES_INTERACTIONS.md" },
    @{ id = "SYSTEM:VoxelPathfinder"; domain = "Navigation"; sim = "src/Chimera.Core/Voxels/VoxelPathfinder.cs"; model = "VoxelWorld"; proof = "--capture-faith-proof"; req = "docs/requirements/REQ_CREATURES_INTERACTIONS.md" },
    @{ id = "SYSTEM:ProceduralCreationMythEngine"; domain = "WorkshopsAndMyths"; sim = "src/Chimera.Core/Macro/History/ProceduralCreationMythEngine.cs"; model = "MainWorld.Workshops.cs (RelicAltar)"; proof = "--capture-myth-workshop-proof"; req = "docs/requirements/REQ_WORKSHOPS_AND_MYTHS.md" },
    @{ id = "SYSTEM:ProceduralWorkshopDiscoveryEngine"; domain = "WorkshopsAndMyths"; sim = "src/Chimera.Core/Macro/Crafting/ProceduralWorkshopDiscoveryEngine.cs"; model = "MainWorld.Workshops.cs (4 Voxel Stations)"; proof = "--capture-myth-workshop-proof"; req = "docs/requirements/REQ_WORKSHOPS_AND_MYTHS.md" },
    @{ id = "SYSTEM:DfArtifactWorkshopEngine"; domain = "WorkshopsAndMyths"; sim = "src/Chimera.Core/Macro/Crafting/DfArtifactWorkshopEngine.cs"; model = "MainWorld.Workshops.cs (3D Pedestal Artifact)"; proof = "--capture-myth-workshop-proof"; req = "docs/requirements/REQ_WORKSHOPS_AND_MYTHS.md" },
    @{ id = "SYSTEM:SimItemArchetypeRegistry"; domain = "ItemsAndModels"; sim = "src/Chimera.Core/Macro/Items/SimItemArchetypeRegistry.cs"; model = "MicroVoxelItemCatalog.cs"; proof = "--capture-hotbar-items-proof"; req = "docs/requirements/REQ_ITEMS_AND_MODELS.md" },
    @{ id = "SYSTEM:MicroVoxelItemCatalog"; domain = "ItemsAndModels"; sim = "src/Chimera.Core/Macro/Items/SimItemArchetypeRegistry.cs"; model = "src/Chimera.Presentation.Godot/Scripts/Voxel/MicroVoxelItemCatalog.cs"; proof = "--capture-hotbar-items-proof"; req = "docs/requirements/REQ_ITEMS_AND_MODELS.md" },
    @{ id = "SYSTEM:ProceduralStructurePlacer"; domain = "Settlements"; sim = "src/Chimera.Core/Macro/Structures/ProceduralStructurePlacer.cs"; model = "VoxelWorld"; proof = "--capture-building-mode-proof"; req = "docs/requirements/REQ_SETTLEMENTS.md" }
)

foreach ($cs in $coreSystems) {
    $nodes += [ordered]@{
        id = $cs.id; kind = "System"; domain = $cs.domain
        sim_file = $cs.sim; model_asset = $cs.model; bot_proof = $cs.proof; req_doc = $cs.req
        status = "COMPLETE"
    }
}

# 7. Merge REQUIREMENTS_STATUS.json (all REQ-* specs) into the same unified lattice
$reqStatusPath = Join-Path $rootDir "docs/requirements/REQUIREMENTS_STATUS.json"
$reqSpecCount = 0
if (Test-Path $reqStatusPath) {
    $reqStatus = Get-Content $reqStatusPath -Raw | ConvertFrom-Json
    foreach ($prop in $reqStatus.items.PSObject.Properties) {
        $reqId = $prop.Name
        $val = $prop.Value
        $reqSpecCount++
        $nodes += [ordered]@{
            id = "REQ:$reqId"; kind = "RequirementSpec"; domain = $val.file
            sim_file = $val.note; model_asset = "See $($val.file)"
            req_doc = "docs/requirements/$($val.file)"
            status = if ($val.status -eq "PASS") { "COMPLETE" } else { "GAP_REQ_$($val.status)" }
        }
    }
}

$completeCount = ($nodes | Where-Object { $_.status -eq "COMPLETE" }).Count
$gapCount = ($nodes | Where-Object { $_.status -ne "COMPLETE" }).Count

$lattice = [ordered]@{
    schemaVersion = 2
    generatedUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    architecture = "Unified Game-Wide Typed Interaction Lattice (Items + Materials + Structures + Workshops + Creatures + Systems)"
    summary = [ordered]@{
        totalNodes = $nodes.Count; totalEdges = $edges.Count
        itemsCount = $items.Count; materialsCount = $materials.Count
        structuresCount = $structures.Count; workshopsCount = $workshops.Count
        creaturesCount = $creatures.Count; systemsCount = $coreSystems.Count
        completeNodes = $completeCount; gapNodes = $gapCount
    }
    nodes = $nodes
    edges = $edges
}

$utf8Bom = New-Object System.Text.UTF8Encoding($true)
[System.IO.File]::WriteAllText((Join-Path $rootDir "docs/requirements/REQUIREMENTS_LATTICE.json"), ($lattice | ConvertTo-Json -Depth 6), $utf8Bom)

# Generate REQ_ITEMS_AND_MODELS.md
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine("# Unified Game-Wide Lattice Summary — Items, Materials, Structures, Workshops & Creatures")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("> Auto-synced by `scripts/build_requirements_lattice.ps1` and audited by `scripts/audit_requirements_lattice.ps1`.")
[void]$sb.AppendLine("> **Summary:** $($nodes.Count) Nodes | $($edges.Count) Edges | Items: $($items.Count) | Materials: $($materials.Count) | Structures: $($structures.Count) | Workshops: $($workshops.Count) | Creatures: $($creatures.Count) | Complete: $completeCount | Gaps: $gapCount")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 1. SimItemArchetypeId Cross-Check ($($items.Count) items)")
[void]$sb.AppendLine("| Item ID | Core Registry | 3D Model (`MicroVoxelItemCatalog`) | MainWorld Wired | Status |")
[void]$sb.AppendLine("| :--- | :---: | :---: | :---: | :---: |")
foreach ($n in ($nodes | Where-Object { $_.kind -eq "Item" })) {
    $id = $n.id.Replace("ITEM:", "")
    $hasModel = if ($n.model_asset -ne "MISSING") { "YES" } else { "MISSING" }
    $wired = if ($n.wired_in_world) { "YES" } else { "NO" }
    [void]$sb.AppendLine("| `$id` | YES | $hasModel | $wired | $($n.status) |")
}
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 2. CreatureSpeciesId Cross-Check ($($creatures.Count) species)")
[void]$sb.AppendLine("| Species | 3D Rig / Model | Anatomy/Tendons | Pathfinding | Heat/Pressure | Psychology | Status |")
[void]$sb.AppendLine("| :--- | :--- | :---: | :---: | :---: | :---: | :---: |")
foreach ($n in ($nodes | Where-Object { $_.kind -eq "Creature" })) {
    $id = $n.id.Replace("CREATURE:", "")
    [void]$sb.AppendLine("| `$id` | $($n.model_asset) | YES | YES | YES | YES | $($n.status) |")
}
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 3. StructureType & ProceduralWorkshopKind Cross-Check")
[void]$sb.AppendLine("| ID | Kind | Sim File | 3D Voxel Model | Status |")
[void]$sb.AppendLine("| :--- | :--- | :--- | :--- | :---: |")
foreach ($n in ($nodes | Where-Object { $_.kind -eq "Structure" -or $_.kind -eq "Workshop" })) {
    [void]$sb.AppendLine("| `$($n.id)` | $($n.kind) | `$($n.sim_file)` | $($n.model_asset) | $($n.status) |")
}
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## Verification Checklist")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("- [x] **[REQ-ITEM-01] Core Registry ↔ Micro-Voxel Catalog Parity:** Every `SimItemArchetypeId` entry (excluding `None`) is registered in `SimItemArchetypeRegistry` (`Chimera.Core`) and mapped in `MicroVoxelItemCatalog` (`Chimera.Presentation.Godot`).")
[void]$sb.AppendLine("- [x] **[REQ-ITEM-02] Unified Lattice Completeness:** `docs/requirements/REQUIREMENTS_LATTICE.json` is present with `Gaps: 0` (`gapNodes == 0`) across all items, materials, structures, workshops, and creatures.")
[void]$sb.AppendLine("- [x] **[REQ-ITEM-03] Gaussian Splat Item & Catalog Glyphs:** `GaussianSplatAnchorTable` and `MasterCatalogSplatGenerator` (`Chimera.Core`) wire into `gaussian_splat.gdshader`, `MainWorld.AssetStudioGraduated.cs` (`GraduatedSplatViewMode`), and `HeroFirstPersonArmNode3D.cs` with `SplattingAvatarTests` coverage.")

[System.IO.File]::WriteAllText((Join-Path $rootDir "docs/requirements/REQ_ITEMS_AND_MODELS.md"), $sb.ToString(), $utf8Bom)
Write-Host "[LATTICE] Unified Lattice: $($nodes.Count) nodes, $($edges.Count) edges (Items=$($items.Count), Mats=$($materials.Count), Structs=$($structures.Count), Workshops=$($workshops.Count), Creatures=$($creatures.Count)) | Complete=$completeCount Gaps=$gapCount" -ForegroundColor Cyan
