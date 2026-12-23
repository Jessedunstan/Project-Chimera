# Project Chimera - Unfinished & Forgotten Work Tracker

> **Generated:** 2026-12-24 02:07 | **Generator:** `scripts/audit_unfinished_work.ps1`
> **Method:** Parses `Chimera.Presentation.Godot.csproj` `<ProjectReference>` / `<Compile Include>` targets and computes a fixed-point transitive type-reference closure over comment/string-stripped C# sources into `src/Chimera.Core/` and `src/Staging/`.
> **Honest Limit:** Static text-token type-reference closure (not a Roslyn semantic call-graph); dead-method references still count as reachable.

## 1. Summary Counts

| Bucket | Count | Meaning |
|---|---:|---|
| **Godot-Reachable Core Type Files** | 508 | Referenced by Godot/Narrative/Voice or transitively via live Core |
| **Tool / Runner-Only Core Type Files** | 2 | Referenced by `tools/` only, not Godot-reachable |
| **Core-Orphaned (Unwired in Game)** | 1 | Built in `src/Chimera.Core/` with 0 Godot-reachable type refs |
| **Staging Linked Into Godot (0 Live/Godot Refs)** | 35 | In `Chimera.Presentation.Godot.csproj` (may have internal Staging refs) with 0 Godot/Live-Core refs |
| **Staging-Only (Never Graduated)** | 12 | Not linked in Godot `.csproj` and 0 Godot/Live-Core refs |

## 2. Core-Orphaned Systems (Built in Core, Not Wired Into the Game)

- `src/Chimera.Core/Micro/Psychology/BrainBubbleClosedLoopEngine.cs`

## 3. Tool / Runner-Only Core Type Files

- `src/Chimera.Core/Simulation/ChimeraObservatoryEngine.cs`
- `src/Chimera.Core/Simulation/LatentBotHarness.cs`

## 4. Staging Linked Into Godot With 0 Godot/Live-Core Refs

- `src/Staging/AssetStudio/HumanoidAnatomy/ApparelContainers.cs`
- `src/Staging/AssetStudio/HumanoidAnatomy/FacialSensoryFeatures.cs`
- `src/Staging/AssetStudio/HumanoidAnatomy/HandAndExtremities.cs`
- `src/Staging/AssetStudio/HumanoidAnatomy/InternalVitalsGore.cs`
- `src/Staging/AssetStudio/SplattingAvatar/BlockbenchModelExporter.cs`
- `src/Staging/AssetStudio/SplattingAvatar/DwarvenArmamentSculptor.cs`
- `src/Staging/AssetStudio/SplattingAvatar/DwarvenBattleaxeSculptor.cs`
- `src/Staging/AssetStudio/SplattingAvatar/DwarvenPickaxeSculptor.cs`
- `src/Staging/AssetStudio/SplattingAvatar/DwarvenRelicsSculptor.cs`
- `src/Staging/AssetStudio/SplattingAvatar/DwarvenSwordSculptor.cs`
- `src/Staging/AssetStudio/SplattingAvatar/DwarvenWarhammerSculptor.cs`
- `src/Staging/AssetStudio/SplattingAvatar/Scenes/GaussianSplatAssetViewer.cs`
- `src/Staging/ContinuousVoxelSliders/Scenes/ContinuousVoxelSlidersProvingGround.cs`
- `src/Staging/GranularMechanics/GranularContinuumGrid.cs`
- `src/Staging/GranularMechanics/GranularMeshBridge.cs`
- `src/Staging/HypergraphGenetics/EpigeneticState.cs`
- `src/Staging/HypergraphGenetics/EvolutionaryPhenotypeCreatureAI.cs`
- `src/Staging/HypergraphGenetics/MorphologicalFlags.cs`
- `src/Staging/HypergraphGenetics/MultiSpeciesGenome.cs`
- `src/Staging/HypergraphGenetics/MultiSpeciesSensoryPerceptionEngine.cs`
- `src/Staging/HypergraphGenetics/MutagenRadiationField.cs`
- `src/Staging/HypergraphGenetics/PleiotropicCouplingTensor.cs`
- `src/Staging/RainWorldEcology/Behavior/AntiDenDisasterBehavior.cs`
- `src/Staging/RainWorldEcology/Hazards/CreatureHazardSensor.cs`
- `src/Staging/RainWorldEcology/Hazards/InvertedUBendBurrow.cs`
- `src/Staging/RainWorldEcology/Hazards/NaturalDisasterEngine.cs`
- `src/Staging/RimWorldPsychology/Anatomy/FantasyProstheticCraftingRecipes.cs`
- `src/Staging/RimWorldPsychology/Fantasy/AlchemicalPharmacokineticsEngine.cs`
- `src/Staging/RimWorldPsychology/Storyteller/IdeoligionStorytellerCoupler.cs`
- `src/Staging/SubterraneanFauna/TroglodyteSensoryEvaluator.cs`
- `src/Staging/UnifiedPhysics/Core/MaterialYieldTensor.cs`
- `src/Staging/UnifiedPhysics/Core/UnifiedCellularAutomatonEngine.cs`
- `src/Staging/UnifiedPhysics/Core/VoxelPhysicsState.cs`
- `src/Staging/UnifiedPhysics/Rendering/DeformableVoxelSleeveSolver.cs`
- `src/Staging/UnifiedPhysics/Rendering/SlopedSurfaceMesher.cs`

## 5. Staging-Only Systems (Not Linked in Godot, 0 Godot/Live-Core Refs)

- `src/Staging/AtmosphericWeather/Scenes/AtmosphericWeatherProvingGround.cs`
- `src/Staging/DualContouring/DualContourMesh.cs`
- `src/Staging/DwarfFortress/Atmosphere/Scenes/ThermalChimneyProvingGround.cs`
- `src/Staging/DwarfFortress/Atmosphere/ThermalStackAirwaySolver.cs`
- `src/Staging/DwarfFortress/Necromancy/DfNecromancyEngine.cs`
- `src/Staging/DwarfFortress/Thermal/GeothermalThermodynamicsEngine.cs`
- `src/Staging/DwarfFortress/Thermal/PhaseChangeRule.cs`
- `src/Staging/DwarfFortress/Thermal/SteamExplosionEvent.cs`
- `src/Staging/DwarfFortress/Thermal/VoxelThermalState.cs`
- `src/Staging/FluvialHydrology/Scenes/FluvialHydrologyProvingGround.cs`
- `src/Staging/GeothermalGeyser/Scenes/GeothermalGeyserProvingGround.cs`
- `src/Staging/ThermalThermodynamics/Scenes/ThermalThermodynamicsProvingGround.cs`

## 6. How to Use This Tracker
- Re-run `powershell -ExecutionPolicy Bypass -File scripts/audit_unfinished_work.ps1` after any sprint.
- Pick items from Section 2, 4, or 5 and hand them to `1 - COMMANDER` to wire into `MainWorld.cs` / `WorldRenderSnapshot.cs` (or delete if superseded).
