# Procedural Myths, Pantheon & Workshop Discovery — Requirements & Interaction Sheet

> **Status:** Active Vertical Slice (`TEST SEED 3249654f4f44954`)
> **Lattice Nodes:** `SYSTEM:ProceduralCreationMythEngine`, `SYSTEM:ProceduralWorkshopDiscoveryEngine`, `SYSTEM:DfArtifactWorkshopEngine`, `WORKSHOP:Runeforge`, `WORKSHOP:Alembic`, `WORKSHOP:ArtisanBench`, `WORKSHOP:RelicAltar`

## 1. Core Simulation Contracts (Pure C#, 0-Byte GC)
1. **Creation Myth (`ProceduralCreationMythEngine.cs`):**
   - Deterministically generates `WorldCreationMyth` from `worldSeed`: `PrimordialOriginKind`, `CreationActKind`, `DominantSphere`, `SecondarySphere`, `SacredMaterial`, `DominantFaith`, `RunicResonanceMultiplier`, `ArtifactQualityBias`, `FaithPowerMultiplier`, and 4 `PantheonDeityRecord`s.
2. **Workshop Knowledge Web (`ProceduralWorkshopDiscoveryEngine.cs`):**
   - Generates 8 seeded `ProceduralWorkshopReaction` nodes across `Runeforge`, `Alembic`, `ArtisanBench`, and `RelicAltar`.
   - `StepResearch(...)` advances discovery at 60Hz with 0-byte GC.
3. **Myth-Linked Strange Moods (`DfArtifactWorkshopEngine.cs`):**
   - `StepWithMyth(...)` links `DfStrangeMoodState` artifact naming (`BuildProceduralArtifactName`) and quality bias to `WorldCreationMyth`.

## 2. 3D Voxel & Micro-Voxel Model Requirements (Law III / Law IV / Law X)
- **4 Physical Voxel Workshop Stations in `TEST SEED 3249654f4f44954`:**
  1. **Runeforge (`WORKSHOP:Runeforge`):** `RockBasalt` hearth + `MetalAdamantine` anvil block + glowing `GemSapphire` rune inlay, with `AabbVoxelCollider` collision and right-click `[RMB]` interaction.
  2. **Alembic (`WORKSHOP:Alembic`):** Existing `DwarvenAlembicStation` copper retort, condenser, and runic hearth.
  3. **ArtisanBench (`WORKSHOP:ArtisanBench`):** `WoodOak` workbench + `MetalSteel` vise/tools + `GemDiamond` inlay, with `AabbVoxelCollider` collision and `[RMB]` interaction.
  4. **RelicAltar (`WORKSHOP:RelicAltar`):** `RockObsidian` + `SacredMaterial` pedestal + `GemSapphire` crown, with `AabbVoxelCollider` collision and `[RMB]` interaction.
- **Mythic Artifact 3D Micro-Voxel Models:**
  - `MicroVoxelItemCatalog.cs` must provide distinct micro-voxel sculpting for `CraftedArtifact` and sphere-themed relic variants (`BuildSphereArtifactBlueprint`) so forged artifacts render as detailed 3D micro-voxel items, not a single placeholder cube.

## 3. Game-Wide Interactions (Lattice Edges)
- `ProceduralCreationMythEngine` -> `ProceduralWorkshopDiscoveryEngine` (spheres & multipliers govern reaction affinities and research speed).
- `VoxelWorld` Workshop Adjacency (`ComputeVoxelResonanceBonus`) -> amplifies workshop discovery speed from real surrounding `SacredMaterial`, thermal (`RockObsidian`/`Magma`), and gem blocks.
- `ProceduralCreationMythEngine` + `DfArtifactWorkshopEngine` (`ComputeArtifactFaithSurge`) -> surges `FaithPowerReservoir` for `DominantFaith` when mythic artifacts are forged.
- `ProceduralWorkshopDiscoveryEngine` + `Alembic` temperature (`>9000°U`) -> unlocks reactions at 60Hz.
- `DfArtifactWorkshopEngine` -> `_heroBackpack` (`CraftedArtifact`) + `DwarvenTradeDepotStation` + `_commandChat` log.

## 4. Physical Bot & Visual Verification Gate
- `--capture-myth-workshop-proof` must:
  1. Physically walk/position near the 3D workshop stations,
  2. Physically open `_commandChat` via `Key.T`, type `/myth`, `/research advance`, `/mood trigger`, `/mood fulfill` and press `Key.Enter`,
  3. Physically interact (`[RMB]` / `TriggerWorkshopStationInteraction`) with the 3D `RelicAltar` / `ArtisanBench` / `Runeforge` stations,
  4. Capture `TESTS/proofs/myth_workshop/screenshot_myth_workshop.png` showing BOTH the 3D voxel workshop stations AND the forged artifact chat output,
  5. Pass the Hostile Anti-Cheat Monitor subagent (`SATISFIED`).

## 5. Verification Checklist

- [x] **[REQ-MYTH-01] Core Myth, Workshop Web & Strange Mood Engines:** `ProceduralCreationMythEngine`, `ProceduralWorkshopDiscoveryEngine` (`StepResearch`), and `DfArtifactWorkshopEngine` (`StepWithMyth`) are implemented in `Chimera.Core`.
- [x] **[REQ-MYTH-02] 4 Physical Workshop Stations & Sphere Artifact Blueprints:** `MainWorld.Workshops.cs` wires all 4 stations (`Runeforge`, `Alembic`, `ArtisanBench`, `RelicAltar`) and `MicroVoxelItemCatalog.cs` provides `BuildSphereArtifactBlueprint`.
- [x] **[REQ-MYTH-03] Myth & Workshop Behavioral Tests + Screenshot Proof:** `src/Chimera.Tests/Macro/ProceduralMythAndWorkshopTests.cs` contains active `[Fact]` tests and `TESTS/proofs/myth_workshop/screenshot_myth_workshop.png` exists with verified capture output.
