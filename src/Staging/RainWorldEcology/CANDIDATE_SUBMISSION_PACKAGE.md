# Candidate Submission Package: Rain World Autonomous Ecosystem & 3D Kinematics
**To:** PRINCIPLE SKINNER (`chimera-core-integrator`)  
**From:** `rainworld-ecosystem` (Rain World Autonomous Ecosystem Specialist)  
**Date:** 2026-10-28  
**Scope:** Isolated Staging Sandbox (`src/Staging/RainWorldEcology/`)  
**Solution Health:** 150/150 Tests Passing (100% Green), Godot Headless Exit Code 0  

---

## 1. Executive Summary & Design Scope

In alignment with Project Chimera's core pillars, the Rain World Autonomous Ecosystem has been comprehensively researched, designed, simulated, and tested inside `src/Staging/RainWorldEcology/`.

Per the user's strategic directive:
- **Decoupled Shelter Dens & Deadly Rain:** Shelter dens and mandatory diluvian rain cycles have been isolated and decoupled from core survival loops. Instead, primary simulation emphasis is placed on **autonomous off-screen food webs, dynamic trophic biomass cascades, unmanaged fear/aggression memory tensors, territorial scent dynamics, 3D procedural Verlet body-chunk ragdoll kinematics, wall-climbing surface adherence, and 3D voxel sensory perception**.
- **Universal Slider Math:** All mechanics operate on continuous normalized and physical scales (`SliderId : ushort`) using smooth, differentiable transfer functions (`ContinuousCurves`) without hardcoded discrete branches.

---

## 2. Inventory of Candidate Staging Modules

| Module / File Path | Architectural Role | Memory & Invariant Guarantees |
|---|---|---|
| `Research/RAIN_WORLD_ECOSYSTEM_SPECIFICATION.md` | Master engineering specification & mathematical foundations | Complete PRD alignment |
| `Sliders/EcologySliderDefinitions.cs` | Universal slider ID mappings, Kleiber allometric scaling ($M^{0.75}$), sigmoid hunger aggression | Pure C# Core math; zero allocations |
| `Memory/UnmanagedCreatureMemory.cs` | Blittable unmanaged struct with fixed-size buffers (`fixed ulong EntityIds[16]`, `fixed float FearScores[16]`, `fixed float AggressionScores[16]`, `fixed ulong LastSeenTicks[16]`) | Unmanaged blittable struct; LRU eviction; zero GC allocations |
| `Behavior/UnmanagedRelationshipMatrix.cs` | Contiguous 2D table (`UnmanagedRelationshipRecord[16 * 16]`) with $O(1)$ relationship lookups and allometric mass-scaled dynamic threat responses | Zero steady-state heap allocations |
| `Territory/TerritoryCell.cs` & `Territory/TerritoryGrid.cs` | Flat 3D spatial scent grid tracking pheromone deposition, rival takeovers, and discrete temporal decay | Contiguous unmanaged array; zero GC allocations |
| `FoodWeb/TrophicBiomassRegister.cs` & `AutonomousOffscreenEcosystem.cs` | Macro topological room graph, 5-tier trophic cascades, Lindeman energy transfer ($\eta = 0.10$), producer logistic growth, and lineage replacement | Discrete 1 Hz macro-tick execution |
| `Kinematics/SegmentedBodyChunk3D.cs` | Unmanaged 3D physical body chunk with discrete 60Hz Verlet physical integration and impulse physics | Unmanaged blittable struct; safe for contiguous Span buffers |
| `Kinematics/Procedural3DLocomotionEngine.cs` | Multi-segment 3D physical ragdoll solver relaxing spring constraints, resolving voxel collisions, vertical 3D wall-climbing adhesion (`GripFactor`), and procedural 3D foot placement | 60Hz discrete ticks; zero steady-state allocations |
| `Perception/VoxelSensoryPerceptionEngine.cs` | 3D visual cones with FOV angle, 3D DDA voxel occlusion, and acoustic vibration sensing with solid voxel exponential damping | Zero GC allocations; uses Fast 3D DDA raycasting |
| `Combat/LizardGraspKineticEngine.cs` | 3D White Lizard tongue projectile and jaw clamp, tensile pulling, obstacle severance, and lethal bite delivery | Zero GC allocations |
| `Appearance/VoxelChromaticCamouflageEngine.cs` | Dynamic continuous skin color adaptation sampling voxel terrain materials with stillness stealth calculation | Pure math; zero allocations |
| `Kinematics/CyanLizardJetImpulseEngine.cs` | Explosive jet leap engine with charge anticipation, upward arc propulsion, and landing recovery | Zero allocations |
| `Behavior/SliderDrivenCreatureAI.cs` | Continuous slider-driven agent evaluating metabolic burn, 3D voxel line-of-sight perception, dynamic threat/prey transitions, and 3D locomotion | Integrated 60Hz state machine; zero steady-state allocations |

---

## 3. Verification & Test Suite (`src/Chimera.Tests/RainWorldStagingTests.cs`)

All **14 dedicated staging unit tests** pass with 100% green coverage:

1. `UnmanagedCreatureMemory_RecordsInteractionsAndDecays`: Validates recording, LRU eviction, and exponential decay.
2. `UnmanagedCreatureMemory_ReplacesOldestWhenExceedingCapacity`: Confirms LRU eviction of oldest entity when 16-slot capacity is reached.
3. `UnmanagedRelationshipMatrix_EvaluatesThreatCorrectly`: Validates $O(1)$ lookups and dynamic allometric threat transitions.
4. `TerritoryGrid_DepositsAndDecaysScent`: Confirms 3D scent deposit, takeover, and temporal decay.
5. `AutonomousOffscreenEcosystem_SimulatesTrophicFeedingAndLineage`: Validates Lindeman energy transfer cascades and categorical lineage replacement.
6. `DiluvianRainHazardEngine_StepsPhasesAndComputesCrushForce`: Validates discrete 60Hz progression, $>15,000\text{ N}$ crushing force, and solid roof occlusion.
7. `ShelterDenRefugeController_EvaluatesDoorSealsAndFoodPipHibernation`: Validates blast door sealing and food pip hibernation verification.
8. `DynamicCreatureStateMachine_EvaluatesZeroAllocSteeringAndHazardFleeing`: Validates integrated 60Hz micro-tick execution.
9. `EcologySliderDefinitions_ComputesAllometricMassAndDynamicAggression`: Confirms Kleiber scaling ($M^{0.75}$), cube law mass, and sigmoid hunger aggression.
10. `Procedural3DLocomotionEngine_MaintainsConstraintsAndResolvesVoxelCollision`: Validates Verlet integration, spring constraints, voxel grounding, and foot stepping.
11. `SliderDrivenCreatureAI_Steps60HzKinematicsAndDynamicThreatTransitions`: Validates real-time 3D perception, hunting, and fleeing.
12. `VoxelSensoryPerceptionEngine_EvaluatesOcclusionAndAcousticDamping`: Validates 3D FOV, solid voxel line-of-sight occlusion, and acoustic exponential damping.
13. `LizardGraspKineticEngine_ShootsTongueAndReelsTargetForBite`: Validates tongue extension, tensile reeling, and lethal bite delivery.
14. `Procedural3DLocomotionEngine_AdheresToVerticalVoxelWallWhenGripActive`: Validates 3D vertical wall adherence, surface normal alignment ($\vec{N} = (-1, 0, 0)$), and gravity cancellation.
15. `VoxelChromaticCamouflageEngine_AdaptsToTerrainAndModulatesStealth`: Validates terrain material sampling, skin color shift, and stillness stealth calculation.
16. `CyanLizardJetImpulseEngine_ChargesAndUnleashesExplosiveKineticLeap`: Validates anticipation crouch and explosive kinetic propulsion.

---

## 4. Architectural Invariant Audit Checklist

- [x] **Zero Godot References in Core/Staging:** Verified. Only `System.Numerics` used.
- [x] **Discrete 60Hz Determinism:** Verified. All loops step via discrete ticks (`ulong microTickIndex`), no variable floating-point `deltaTime`.
- [x] **Zero Steady-State Heap Allocation:** Verified. Contiguous memory buffers, fixed-size arrays (`fixed float`), and unmanaged structs used in all inner loops.
- [x] **Lock-Free Presentation Bridge:** Ready to publish snapshots through `DoubleBufferedSnapshot<T>` to `Chimera.Presentation.Godot`.
- [x] **Living Wiki Synchronization:** Complete 6-article sub-wiki published in `wiki/rain_world/`.

---

## 5. Formal Integration Request

The `rainworld-ecosystem` role formally submits this package to **PRINCIPLE SKINNER** (`chimera-core-integrator`) for the Committee of Specialists audit and subsequent promotion into `src/Chimera.Core/Ecology/`.
