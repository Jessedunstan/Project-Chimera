# Project Chimera - Unfinished & Forgotten Work Tracker

> **Generated:** 2026-12-08 20:22 | **Generator:** `scripts/audit_unfinished_work.ps1`
> **Method:** Parses `Chimera.Presentation.Godot.csproj` `<ProjectReference>` / `<Compile Include>` targets and computes a fixed-point transitive type-reference closure over comment/string-stripped C# sources into `src/Chimera.Core/` and `src/Staging/`.
> **Honest Limit:** Static text-token type-reference closure (not a Roslyn semantic call-graph); dead-method references still count as reachable.

## 1. Summary Counts

| Bucket | Count | Meaning |
|---|---:|---|
| **Godot-Reachable Core Type Files** | 268 | Referenced by Godot/Narrative/Voice or transitively via live Core |
| **Tool / Runner-Only Core Type Files** | 2 | Referenced by `tools/` only, not Godot-reachable |
| **Core-Orphaned (Unwired in Game)** | 106 | Built in `src/Chimera.Core/` with 0 Godot-reachable type refs |
| **Staging Linked Into Godot (0 Live/Godot Refs)** | 62 | In `Chimera.Presentation.Godot.csproj` (may have internal Staging refs) with 0 Godot/Live-Core refs |
| **Staging-Only (Never Graduated)** | 39 | Not linked in Godot `.csproj` and 0 Godot/Live-Core refs |

## 2. Core-Orphaned Systems (Built in Core, Not Wired Into the Game)

- `src/Chimera.Core/Common/ContiguousBuffer.cs`
- `src/Chimera.Core/Ecology/Appearance/VoxelChromaticCamouflageEngine.cs`
- `src/Chimera.Core/Ecology/Behavior/DynamicCreatureStateMachine.cs`
- `src/Chimera.Core/Ecology/Behavior/DynamicRelationshipMatrix.cs`
- `src/Chimera.Core/Ecology/Behavior/SliderDrivenCreatureAI.cs`
- `src/Chimera.Core/Ecology/Behavior/UnmanagedRelationshipMatrix.cs`
- `src/Chimera.Core/Ecology/Combat/LizardGraspKineticEngine.cs`
- `src/Chimera.Core/Ecology/Cycle/AbstractCreature.cs`
- `src/Chimera.Core/Ecology/Cycle/LineageNode.cs`
- `src/Chimera.Core/Ecology/Cycle/RoomPreference.cs`
- `src/Chimera.Core/Ecology/EcosystemSimulation.cs`
- `src/Chimera.Core/Ecology/FoodWeb/AutonomousOffscreenEcosystem.cs`
- `src/Chimera.Core/Ecology/FoodWeb/FoodWebEcosystem.cs`
- `src/Chimera.Core/Ecology/FoodWeb/SwarmDepletionTracker.cs`
- `src/Chimera.Core/Ecology/FoodWeb/TrophicBiomassNode.cs`
- `src/Chimera.Core/Ecology/FoodWeb/TrophicBiomassRegister.cs`
- `src/Chimera.Core/Ecology/Hazards/DiluvianRainHazardEngine.cs`
- `src/Chimera.Core/Ecology/Kinematics/CyanLizardJetImpulseEngine.cs`
- `src/Chimera.Core/Ecology/Kinematics/Procedural3DLocomotionEngine.cs`
- `src/Chimera.Core/Ecology/Memory/CreatureSocialMemory.cs`
- `src/Chimera.Core/Ecology/Memory/TerritoryDisputeResolver.cs`
- `src/Chimera.Core/Ecology/Memory/TerritoryZone.cs`
- `src/Chimera.Core/Ecology/Memory/UnmanagedCreatureMemory.cs`
- `src/Chimera.Core/Ecology/Perception/VoxelSensoryPerceptionEngine.cs`
- `src/Chimera.Core/Ecology/Shelter/ShelterDenRefugeController.cs`
- `src/Chimera.Core/Ecology/Sliders/EcologySliderDefinitions.cs`
- `src/Chimera.Core/Ecology/Territory/TerritoryCell.cs`
- `src/Chimera.Core/Ecology/Territory/TerritoryGrid.cs`
- `src/Chimera.Core/Macro/Anatomy/DfTwistingBiteEvaluator.cs`
- `src/Chimera.Core/Macro/Beasts/DfBeastDescriptor.cs`
- `src/Chimera.Core/Macro/Beasts/DfBeastGenerator.cs`
- `src/Chimera.Core/Macro/Brewing/DfBrewingEngine.cs`
- `src/Chimera.Core/Macro/Brewing/DfFermentationVat.cs`
- `src/Chimera.Core/Macro/Crafting/DfArtifactRecord.cs`
- `src/Chimera.Core/Macro/Crafting/DfArtifactWorkshopEngine.cs`
- `src/Chimera.Core/Macro/Crafting/DfStrangeMoodState.cs`
- `src/Chimera.Core/Macro/Crafting/DfStrangeMoodType.cs`
- `src/Chimera.Core/Macro/Diplomacy/DfCivilizationDiplomacyGraph.cs`
- `src/Chimera.Core/Macro/Diplomacy/DfEntityEthicProfile.cs`
- `src/Chimera.Core/Macro/Diplomacy/DfTradeAndDiplomacyEngine.cs`
- `src/Chimera.Core/Macro/Engineering/DfBridgeComponent.cs`
- `src/Chimera.Core/Macro/Engineering/DfBridgeEngine.cs`
- `src/Chimera.Core/Macro/Engineering/DfBridgeType.cs`
- `src/Chimera.Core/Macro/Engineering/DfPressurePlate.cs`
- `src/Chimera.Core/Macro/Geology/DeterministicPrng.cs`
- `src/Chimera.Core/Macro/History/DfHistoricalChronicleTypes.cs`
- `src/Chimera.Core/Macro/History/DfHistoricalLedger.cs`
- `src/Chimera.Core/Macro/History/DfNecromancerGrimoireEngine.cs`
- `src/Chimera.Core/Macro/History/SynopticStreamgraphSampler.cs`
- `src/Chimera.Core/Macro/History/SynopticStreamSample.cs`
- `src/Chimera.Core/Macro/Hydrology/DfFluvialBasinEngine.cs`
- `src/Chimera.Core/Macro/Interiors/GranularDisplacementPipeline.cs`
- `src/Chimera.Core/Macro/Materials/InWorldWorkstationManager.cs`
- `src/Chimera.Core/Macro/Metallurgy/DfMetallurgyEngine.cs`
- `src/Chimera.Core/Macro/Metallurgy/DfSmeltingCrucible.cs`
- `src/Chimera.Core/Macro/Minecarts/DynamicTrackConnectionEngine.cs`
- `src/Chimera.Core/Macro/Siege/DfSiegeBallisticsEngine.cs`
- `src/Chimera.Core/Macro/Siege/DfSiegeEngineState.cs`
- `src/Chimera.Core/Macro/Siege/DfSiegeEngineType.cs`
- `src/Chimera.Core/Macro/Siege/DfSiegeProjectile.cs`
- `src/Chimera.Core/Macro/Sliders/DfUniversalSliderAdapter.cs`
- `src/Chimera.Core/Macro/Syndromes/DfActiveSyndrome.cs`
- `src/Chimera.Core/Macro/Syndromes/DfSyndromeDefinition.cs`
- `src/Chimera.Core/Macro/Syndromes/DfSyndromeEngine.cs`
- `src/Chimera.Core/Macro/Syndromes/DfSyndromeType.cs`
- `src/Chimera.Core/MathEngine/DeterministicPrng.cs`
- `src/Chimera.Core/MathEngine/Materials/MaterialMath.cs`
- `src/Chimera.Core/MathEngine/Social/SocialMath.cs`
- `src/Chimera.Core/MathEngine/Social/SocialOpinionParameters.cs`
- `src/Chimera.Core/MathEngine/Thermodynamics/ReactionMatrix.cs`
- `src/Chimera.Core/Micro/AI/EvolutionaryLevelTesterEngine.cs`
- `src/Chimera.Core/Micro/AI/EvolutionaryRobotState.cs`
- `src/Chimera.Core/Micro/Anatomy/PawnVoxelRigDescriptor.cs`
- `src/Chimera.Core/Micro/Fantasy/IdeoligionDogmaAndRituals.cs`
- `src/Chimera.Core/Micro/Genetics/AtavisticJunkDnaEngine.cs`
- `src/Chimera.Core/Micro/Mental/MentalBreakStateMachine.cs`
- `src/Chimera.Core/Micro/Mental/MentalBreakThresholds.cs`
- `src/Chimera.Core/Micro/Perception/PawnSensoryPerception.cs`
- `src/Chimera.Core/Micro/Physiology/PawnToxicoKineticProfile.cs`
- `src/Chimera.Core/Micro/Psychology/ActiveInferenceCuriosityEngine.cs`
- `src/Chimera.Core/Micro/Psychology/AffordanceConceptClassifier.cs`
- `src/Chimera.Core/Micro/Psychology/ColonyWisdomLedger.cs`
- `src/Chimera.Core/Micro/Psychology/EntityPsychologyTracker.cs`
- `src/Chimera.Core/Micro/Psychology/SomaticPolarSliderVector.cs`
- `src/Chimera.Core/Micro/Psychology/ThoughtMemory.cs`
- `src/Chimera.Core/Micro/Psychology/TraumaAndCatharsisSystem.cs`
- `src/Chimera.Core/Micro/Psychology/TriadicInnerSenate.cs`
- `src/Chimera.Core/Micro/Social/SocialAffinityEvaluator.cs`
- `src/Chimera.Core/Micro/Social/SocialRelationshipPool.cs`
- `src/Chimera.Core/Micro/SocialWeb/SocialInteractionSimulator.cs`
- `src/Chimera.Core/Micro/SocialWeb/SocialRelationshipRecord.cs`
- `src/Chimera.Core/Micro/SocialWeb/UnmanagedSocialMatrix.cs`
- `src/Chimera.Core/Micro/Storyteller/StorytellerTensionEngine.cs`
- `src/Chimera.Core/Micro/Thoughts/SituationalThoughtEvaluator.cs`
- `src/Chimera.Core/Physics/Affordance/PhysicalAffordanceTarget.cs`
- `src/Chimera.Core/Physics/Affordance/ProceduralAffordanceEngine.cs`
- `src/Chimera.Core/Physics/ContinuousStrikerWearModifier.cs`
- `src/Chimera.Core/Physics/GroundVibrationPhysicsEngine.cs`
- `src/Chimera.Core/Physics/Hydrology/ContinuousHydrologyEngine.cs`
- `src/Chimera.Core/Physics/Hydrology/DfPressurizedFluidCell.cs`
- `src/Chimera.Core/Physics/Hydrology/DfPressurizedHydrologyEngine.cs`
- `src/Chimera.Core/Physics/Hydrology/FluvialHydrologyEngine.cs`
- `src/Chimera.Core/Physics/PhysicalGrappleJoint.cs`
- `src/Chimera.Core/Physics/SeveredVoxelGibEntity.cs`
- `src/Chimera.Core/Voxels/ContinuousVoxelVolume.cs`
- `src/Chimera.Core/WorldGen/LandmarkDeClusteringEngine.cs`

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
- `src/Staging/ContinuousVoxelSliders/ContinuousHydrologyEngine.cs`
- `src/Staging/ContinuousVoxelSliders/ContinuousStrikerWearModifier.cs`
- `src/Staging/ContinuousVoxelSliders/ContinuousVoxelVolume.cs`
- `src/Staging/ContinuousVoxelSliders/Scenes/ContinuousVoxelSlidersProvingGround.cs`
- `src/Staging/DwarfFortress/Thermal/GeothermalThermodynamicsEngine.cs`
- `src/Staging/DwarfFortress/Thermal/PhaseChangeRule.cs`
- `src/Staging/DwarfFortress/Thermal/SteamExplosionEvent.cs`
- `src/Staging/DwarfFortress/Thermal/VoxelThermalState.cs`
- `src/Staging/GranularMechanics/GranularContinuumGrid.cs`
- `src/Staging/GranularMechanics/GranularMeshBridge.cs`
- `src/Staging/HypergraphGenetics/AtavisticGenomeState.cs`
- `src/Staging/HypergraphGenetics/EpigeneticState.cs`
- `src/Staging/HypergraphGenetics/EvolutionaryPhenotypeCreatureAI.cs`
- `src/Staging/HypergraphGenetics/MorphologicalFlags.cs`
- `src/Staging/HypergraphGenetics/MultiSpeciesGenome.cs`
- `src/Staging/HypergraphGenetics/MultiSpeciesSensoryPerceptionEngine.cs`
- `src/Staging/HypergraphGenetics/MutagenRadiationField.cs`
- `src/Staging/HypergraphGenetics/PleiotropicCouplingTensor.cs`
- `src/Staging/RainWorldEcology/Appearance/VoxelChromaticCamouflageEngine.cs`
- `src/Staging/RainWorldEcology/Behavior/AntiDenDisasterBehavior.cs`
- `src/Staging/RainWorldEcology/Behavior/DynamicCreatureStateMachine.cs`
- `src/Staging/RainWorldEcology/Behavior/SliderDrivenCreatureAI.cs`
- `src/Staging/RainWorldEcology/Behavior/UnmanagedRelationshipMatrix.cs`
- `src/Staging/RainWorldEcology/Combat/LizardGraspKineticEngine.cs`
- `src/Staging/RainWorldEcology/FoodWeb/AutonomousOffscreenEcosystem.cs`
- `src/Staging/RainWorldEcology/FoodWeb/TrophicBiomassRegister.cs`
- `src/Staging/RainWorldEcology/Hazards/CreatureHazardSensor.cs`
- `src/Staging/RainWorldEcology/Hazards/DiluvianRainHazardEngine.cs`
- `src/Staging/RainWorldEcology/Hazards/InvertedUBendBurrow.cs`
- `src/Staging/RainWorldEcology/Hazards/NaturalDisasterEngine.cs`
- `src/Staging/RainWorldEcology/Kinematics/CyanLizardJetImpulseEngine.cs`
- `src/Staging/RainWorldEcology/Kinematics/Procedural3DLocomotionEngine.cs`
- `src/Staging/RainWorldEcology/Memory/UnmanagedCreatureMemory.cs`
- `src/Staging/RainWorldEcology/Perception/VoxelSensoryPerceptionEngine.cs`
- `src/Staging/RainWorldEcology/Shelter/ShelterDenRefugeController.cs`
- `src/Staging/RainWorldEcology/Sliders/EcologySliderDefinitions.cs`
- `src/Staging/RainWorldEcology/Territory/TerritoryCell.cs`
- `src/Staging/RainWorldEcology/Territory/TerritoryGrid.cs`
- `src/Staging/RimWorldPsychology/Anatomy/FantasyProstheticCraftingRecipes.cs`
- `src/Staging/RimWorldPsychology/Fantasy/AlchemicalPharmacokineticsEngine.cs`
- `src/Staging/RimWorldPsychology/Fantasy/IdeoligionDogmaAndRituals.cs`
- `src/Staging/RimWorldPsychology/Perception/PawnSensoryPerception.cs`
- `src/Staging/RimWorldPsychology/Psychology/TraumaAndCatharsisSystem.cs`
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
- `src/Staging/DwarfFortress/Beasts/DfBeastDescriptor.cs`
- `src/Staging/DwarfFortress/Beasts/DfBeastGenerator.cs`
- `src/Staging/DwarfFortress/Brewing/DfBrewingEngine.cs`
- `src/Staging/DwarfFortress/Brewing/DfFermentationVat.cs`
- `src/Staging/DwarfFortress/Crafting/DfArtifactRecord.cs`
- `src/Staging/DwarfFortress/Crafting/DfArtifactWorkshopEngine.cs`
- `src/Staging/DwarfFortress/Crafting/DfStrangeMoodState.cs`
- `src/Staging/DwarfFortress/Crafting/DfStrangeMoodType.cs`
- `src/Staging/DwarfFortress/Diplomacy/DfEntityEthicProfile.cs`
- `src/Staging/DwarfFortress/Diplomacy/DfTradeAndDiplomacyEngine.cs`
- `src/Staging/DwarfFortress/Engineering/DfBridgeComponent.cs`
- `src/Staging/DwarfFortress/Engineering/DfBridgeEngine.cs`
- `src/Staging/DwarfFortress/Engineering/DfBridgeType.cs`
- `src/Staging/DwarfFortress/Engineering/DfPressurePlate.cs`
- `src/Staging/DwarfFortress/History/DfHistoricalChronicleTypes.cs`
- `src/Staging/DwarfFortress/History/DfHistoricalLedger.cs`
- `src/Staging/DwarfFortress/Hydrology/DfFluvialBasinEngine.cs`
- `src/Staging/DwarfFortress/Hydrology/DfPressurizedFluidCell.cs`
- `src/Staging/DwarfFortress/Hydrology/DfPressurizedHydrologyEngine.cs`
- `src/Staging/DwarfFortress/Metallurgy/DfMetallurgyEngine.cs`
- `src/Staging/DwarfFortress/Metallurgy/DfSmeltingCrucible.cs`
- `src/Staging/DwarfFortress/Necromancy/DfNecromancyEngine.cs`
- `src/Staging/DwarfFortress/Necromancy/DfReanimatedThrall.cs`
- `src/Staging/DwarfFortress/Siege/DfSiegeBallisticsEngine.cs`
- `src/Staging/DwarfFortress/Siege/DfSiegeEngineState.cs`
- `src/Staging/DwarfFortress/Siege/DfSiegeEngineType.cs`
- `src/Staging/DwarfFortress/Siege/DfSiegeProjectile.cs`
- `src/Staging/DwarfFortress/Sliders/DfUniversalSliderAdapter.cs`
- `src/Staging/DwarfFortress/Syndromes/DfActiveSyndrome.cs`
- `src/Staging/DwarfFortress/Syndromes/DfSyndromeDefinition.cs`
- `src/Staging/DwarfFortress/Syndromes/DfSyndromeEngine.cs`
- `src/Staging/DwarfFortress/Syndromes/DfSyndromeType.cs`
- `src/Staging/FluvialHydrology/Scenes/FluvialHydrologyProvingGround.cs`
- `src/Staging/GeothermalGeyser/Scenes/GeothermalGeyserProvingGround.cs`
- `src/Staging/ThermalThermodynamics/Scenes/ThermalThermodynamicsProvingGround.cs`

## 6. How to Use This Tracker
- Re-run `powershell -ExecutionPolicy Bypass -File scripts/audit_unfinished_work.ps1` after any sprint.
- Pick items from Section 2, 4, or 5 and hand them to `1 - COMMANDER` to wire into `MainWorld.cs` / `WorldRenderSnapshot.cs` (or delete if superseded).
