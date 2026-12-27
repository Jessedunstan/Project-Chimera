---
title: "Application Block Diagram & Class Hierarchy"
category: "architecture"
status: "stable"
last_updated: "2026-11-10"
owner_role: "reference-coordinator"
source_files:
  - "src/Chimera.Core/Voxels/VoxelWorld.cs"
  - "src/Chimera.Core/Navigation/VoxelPathfinder.cs"
  - "src/Chimera.Core/Physics/AabbVoxelCollider.cs"
  - "src/Chimera.Core/Macro/Materials/UniversalKineticStrikerEngine.cs"
  - "src/Chimera.Core/Macro/Geology/DfStructuralIntegrityScanner.cs"
  - "src/Chimera.Core/Ecology/Realization/EcologyRealizer.cs"
  - "src/Chimera.Core/Presentation/DoubleBufferedSnapshot.cs"
  - "src/Chimera.Core/Macro/Anatomy/DfBodyPartAnatomy.cs"
  - "src/Chimera.Core/Macro/Mechanisms/DfMechanicalPowerGrid.cs"
  - "src/Chimera.Core/Macro/Atmosphere/DfAtmosphericWeatherEngine.cs"
  - "src/Chimera.Core/Macro/Hydrology/DfFluvialBasinEngine.cs"
  - "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs" # TEST SEED 3249654f4f44954
  - "src/Chimera.Presentation.Godot/Scripts/Voxel/VoxelWorldPresentation.cs"
  - "src/Chimera.Presentation.Godot/Scripts/Voxel/VoxelSliceCapRenderer.cs"
  - "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.Startup.WorldGen.cs"
depends_on:
  - "wiki/architecture/model_view_isolation.md"
---

# Application Block Diagram & Software Protocols

[Wiki Home](../README.md) > Architecture > Application Block Diagram

---

## 1. High-Level System Architecture (C4 Level 2: Container Diagram)

Project Chimera strictly enforces pure separation between the deterministic simulation engine and the visual client presentation layer.

```mermaid
flowchart TD
    subgraph PresentationContainer["Chimera.Presentation.Godot (View & Input)"]
        MW["MainWorld.cs (Bootstrap & Scene Orchestrator)"]
        VWP["VoxelWorldPresentation.cs (Mesh Instances & Chunk Nodes)"]
        VSC["VoxelSliceCapRenderer.cs (Solid Cutaway Top Caps & Darkening)"]
        FIP["FluidImmersionPresenter.cs (Full-Screen Immersion & Breath HUD)"]
        CC["CameraController.cs (RTS & Hero First/Third-Person)"]
        GVM["GreedyVoxelMesher.cs (Client Dual-Surface Meshing)"]
        VR["VoxelRaycast.cs (Interactive Mining & Placing DDA)"]
        Shaders["voxel_terrain.gdshader & voxel_fluid.gdshader (cull_back, Thermal, Depth-Fade)"]
        TSPG["MainWorld.cs (TEST SEED 3249654f4f44954 Proving Grounds)"]
        SQAC["SafeQuitAutomatedCapture (DisplayServer.TtsStop + System.Environment.Exit)"]
        ALEM["DwarvenAlembicStation (Dual-Retort In-World Distillation)"]
    end

    subgraph ThreadBoundary["Lock-Free Concurrency Boundary"]
        DBS["DoubleBufferedSnapshot<WorldRenderSnapshot>\n(Interlocked.Exchange / Volatile.Read)"]
    end

    subgraph SimulationContainer["Chimera.Core (.NET 8 Pure C# Backend)"]
        VW["VoxelWorld.cs\n(Sparse 16x16x16 Chunk Manager)"]
        VP["VoxelPathfinder.cs\n(3D A* Euclidean Grid Navigation)"]
        AVC["AabbVoxelCollider.cs\n(Swept 60Hz Kinematic Collisions)"]
        UKSE["UniversalKineticStrikerEngine.cs\n(Physical Striker Kinetic & Fracture Tensors)"]
        DSIS["DfStructuralIntegrityScanner.cs\n(Cantilever Overhang Stress & Cave-Ins)"]
        SSIE["SubterraneanSporeInhalationEngine.cs\n(60Hz Respiratory Density & Gas Mask Filtration)"]
        SSH["SunkenSeaHydraulicField.cs\n(Directional Hydraulic Current Vectors)"]
    end
        DPHE["DfPressurizedHydrologyEngine.cs\n(Hydrostatic Head Pressure & Dam Blowouts)"]
        ER["EcologyRealizer.cs\n(Autonomous Food Webs & Threat Memory)"]
        NHS["NaturalHazardSensing\n(Flood High-Ground Ascent & Tremor Evacuation)"]
        GSG["GeologicalStratigraphyGenerator.cs\n(DF Cavern Stratigraphy & Biomes)"]
        HL["HistoricalLedger.cs\n(Native Memory Unmanaged Chronicle)"]
        SME["SliderMathEngine & ReactionMatrix.cs\n(Thermodynamics & Scaling)"]
    end

    subgraph ToolchainContainer["Standalone Toolchain (Pure C#)"]
        CCLI["ChimeraCartographer (CLI & GUI)\n(Chunkbase/Amidst Seed Parity, 24k chunks/sec)"]
    end

    %% Flow connections
    CCLI -->|Direct Zero-Alloc Sampling| GSG
    CCLI -->|Evaluates Caverns & Spires| CRC["CavernRegionCarver.cs"]
    MW -->|Polls current snapshot| DBS
    MW -->|Raycasts against| VW
    MW -->|Renders cutaway caps via| VSC
    MW -->|Samples fluid hazards via| FIP
    SimulationContainer -->|Publishes completed tick| DBS
    MW -->|Renders chunks via| VWP
    VWP -->|Applies shaders| Shaders
    VW -->|Voxel collision checks| AVC
    VW -->|Cell query & walkable floor| VP
    VW -->|Evaluates structural integrity| DSIS
    VW -->|Steps hydrostatic fluid cells| DPHE
    ER -->|Dispatches movement & flee| VP
    ER -->|Evaluates flood/tremor gradients| NHS
```

---

## 2. Core Class & Interface Block Diagram (C4 Level 3: Component Diagram)

The diagram below maps concrete classes, unmanaged structs, and interfaces across the simulation layers.

```mermaid
classDiagram
    direction TB

    %% Contracts
    class ISimulationTickable {
        <<interface>>
        +StepMicroTick(float deltaTime) void
        +StepSimulationTick(long currentTick) void
        +StepMacroTick(long currentMacroCycle) void
    }

    class ISliderModifiable {
        <<interface>>
        +GetSliderValue(string key) float
        +SetSliderValue(string key, float value) void
    }

    class IVoxelVolume {
        <<interface>>
        +GetVoxel(int x, int y, int z) Voxel
        +SetVoxel(int x, int y, int z, Voxel voxel) bool
    }

    %% Voxel Subsystem
    class VoxelWorld {
        -Dictionary~ChunkCoord, VoxelChunk~ _chunks
        -List~ChunkCoord~ _dirtyScratch
        +ChunkCount int
        +WorldToChunk(x, y, z, out lx, out ly, out lz)$ ChunkCoord
        +GetVoxel(x, y, z) Voxel
        +SetVoxel(x, y, z, voxel) bool
        +RemeshDirty(mesher, outMeshes) int
    }

    class VoxelChunk {
        +int SizeX$
        +int SizeY$
        +int SizeZ$
        -Voxel[] _voxels
        +IsDirty bool
        +GetVoxel(lx, ly, lz) Voxel
        +SetVoxel(lx, ly, lz, voxel) void
    }

    class Voxel {
        <<struct, 12 bytes>>
        +MaterialId Material
        +ushort TemperatureK
        +byte Bioluminescence
        +VoxelFlags Flags
        +byte LightLevel
        +byte FluidVolume
        +VoxelSliderVector Sliders
        +float FluidSlider
        +byte FluidDepth1To7
        +VoxelCustomData CustomData
        +bool IsSolid
        +bool IsAir
        +bool IsFluid
    }

    class VoxelSliderVector {
        <<struct, 4 bytes>>
        +byte MoistureByte
        +byte FloraTurfGrowthByte
        +byte AggregateGravelByte
        +byte StructuralStrainAndSiltByte
        +float MoistureSlider
        +float FloraTurfGrowthSlider
        +float AggregateGravelSlider
        +byte StrainQuantum
        +float StrainNormalized
        +byte MudSiltLevel
    }

    %% Navigation & Physics Subsystem
    class VoxelPathfinder {
        -VoxelWorld _world
        -PathNodePool _pool
        +FindPath(start, target, maxAscent, maxDrop) PathResult
        -HeuristicEuclidean(a, b) float
        -IsWalkableCell(x, y, z) bool
    }

    class PathResult {
        <<struct>>
        +bool Success
        +int WaypointCount
        +ReadOnlySpan~Vector3~ Waypoints
    }

    class AabbVoxelCollider {
        +StepSweptKinematics(ref KinematicBodyState body, IVoxelVolume world, float dt) void
        +CheckOverlap(in Aabb box, IVoxelVolume world) bool
    }

    class KinematicBodyState {
        <<struct>>
        +Vector3 Position
        +Vector3 Velocity
        +Aabb BoundingBox
        +bool IsGrounded
    }

    class PhysicalGrappleJoint {
        <<struct>>
        +ulong AttackerEntityId
        +ulong DefenderEntityId
        +float RestDistanceMeters
        +float SpringStiffnessK
        +float DampingCoefficient
        +EvaluateTension(posA, velA, posD, velD, out tension) Vector3
        +CalculateDisplacements(force, massA, massD, dt, out dispA, out dispD) void
    }

    class DfTwistingBiteEvaluator {
        +EvaluateBiteTorque(ref bodyPart, biteForceN, twistTorqueNm, radiusM, toughness) DfWoundOutcome$
    }

    class SeveredVoxelGibEntity {
        <<struct>>
        +ulong FormerOwnerEntityId
        +byte PartId
        +Vector3 Position
        +Vector3 Velocity
        +StepPhysics(world, dt, gravity) float
    }

    %% Ecology & Natural Hazard Sensing Subsystem (Anti-Den Mandate Incident #020)
    class EcologyRealizer {
        -RealizedBehaviorState[] _internalStates
        +float HuntingHungerThreshold
        +float PerceptionRadius
        +EvaluateCreatureTick(ref CreatureAgent agent, ReadOnlySpan~CreatureAgent~ others, in NaturalHazardGradient hazard) RealizedBehaviorState
        +SenseHazardGradient(in NaturalHazardGradient hazard, Vector3 position)$ Vector3
    }

    class NaturalHazardSensingEngine {
        +float FloodWaterElevation
        +float TremorIntensity
        +Vector3 CalculateEscapeVector(Vector3 entityPos, HazardType hazardKind)
        +EvaluateOverhangInstability(VoxelWorld world, Vector3 entityPos) float
    }

    class DfPressurizedHydrologyEngine {
        +StepHydrology(VoxelWorld world, ulong tick) void
        +InjectFluid(int x, int y, int z, byte fluidLevel) bool
        +GetFluidPressure(int x, int y, int z) byte
    }

    class DfStructuralIntegrityScanner {
        +ScanChunkStability(VoxelWorld world, ChunkCoord coord) StabilityReport
        +TriggerCollapseIfUnsupported(VoxelWorld world, int x, int y, int z) bool
    }

    %% Dwarf Fortress Macro Subsystems
    class DfMinecart {
        <<struct>>
        +ushort CartId
        +ushort MaterialCode
        +float EmptyMassKg
        +float CargoMassKg
        +Vector3 Position
        +Vector3 Velocity
        +bool IsDerailed
        +float KineticEnergyJoules
    }

    class DfMinecartKinematicsEngine {
        +StepCart(ref DfMinecart cart, DfTrackType track, bool isRollerPowered, float frictionMultiplier) void
    }

    %% RimWorld Micro Subsystems
    class UnifiedHumanoidLocomotionEngine {
        -ZeroAllocPathfinderSteering _steering
        +bool HasActivePath
        +RequestPath(pathfinder, volume, start, dest, tick) bool
        +StepMicroTick(microTick, volume, in health, ref pos, ref vel, out legSwing, out armSwing) bool
    }

    class PawnJobDriver3D {
        +PawnJobKind CurrentJob
        +Vector3 CurrentGoalPosition
        +ArchitectDesignationOrder ActiveOrder
        +int QueuedDesignationCount
        +bool IsInteractingAtGoal
        +EnqueueDesignation(in ArchitectDesignationOrder order) bool
        +TryStartNextQueuedDesignation(pathfinder, volume, pos, tick) bool
        +EvaluateHighestPriorityJob(needTracker, breakSystem, out utility) PawnJobKind
        +StartJob(job, goal, pathfinder, volume, pos, tick) bool
        +StepJobMicroTick(tick, volume, voxelWorld, in health, needTracker, ref pos, ref vel, out legSwing, out armSwing, out worldModified) void
    }

    class ArchitectDesignationOrder {
        <<struct>>
        +PawnJobKind JobKind
        +int TargetX
        +int TargetY
        +int TargetZ
        +MaterialId BuildMaterial
        +Vector3 TargetVoxelCenter
    }

    class PawnSensoryPerception {
        +CanPawnSeeTarget(volume, eyePos, forward, targetPos, in health, lux, hasDragonEye)$ bool
        +CanPawnHearSound(volume, earPos, soundOrigin, loudness, in health)$ bool
        +ObserveEvents(volume, eyePos, forward, events, in health, in profile, pool, tick)$ void
    }

    class RunicAugmentationRegistry {
        +GetDef(RunicAugmentationKind kind)$ RunicAugmentationDef
    }

    class AdventureSocialDialogueEngine {
        +EvaluateDialogue(in DialogueEvaluationContext ctx, in TraitPsychologyProfile profile)$ DialogueInteractionResult
    }

    class TraumaAndCatharsisSystem {
        +CreateTrauma(ChronicTraumaKind kind, in TraitPsychologyProfile profile, long startTick)$ ChronicTraumaRecord
        +CreateCatharsis(MentalBreakTier intensity, long startTick)$ CatharsisState
        +EvaluateAggregateTraumaPenalty(ReadOnlySpan~ChronicTraumaRecord~, long)$ float
    }

    class FantasyProstheticCraftingAndSurgeryEngine {
        +GetRecipe(RunicAugmentationKind kind)$ ProstheticCraftingRequirement
        +EvaluateSurgicalInstallation(RunicAugmentationKind, float, float, float, float, float, bool, float)$ SurgicalProcedureResult
    }

    class AlchemicalPharmacokineticsEngine {
        +IngestDose(ref PawnAlchemicalState state, FantasySubstanceKind substance, float dose, long tick)$ void
        +Step(ref PawnAlchemicalState state, float deltaSeconds)$ void
        +EvaluateActiveEffects(in PawnAlchemicalState, out float, out float, out float, out float, out float)$ void
    }

    class IdeoligionStorytellerCoupler {
        +ComputeCensus(ReadOnlySpan~PawnFaithProfile~ profiles)$ ColonyIdeologyCensus
        +EvaluateStorytellerModifiers(in ColonyIdeologyCensus census)$ IdeologyStorytellerModifiers
    }

    class SocialBrawlCombatResolver {
        +ResolveBrawlStrike(in BrawlStrikeAttempt attempt, ref DfBodyPartAnatomy targetPart)$ BrawlStrikeOutcome
    }

    %% Presentation Bridge
    class DoubleBufferedSnapshot~T~ {
        -T _publishedSnapshot
        +T Current
        +Publish(T newSnapshot) T
    }

    %% Macro Anatomy & Mechanisms Subsystem
    class DfBodyPartAnatomy {
        <<struct>>
        +byte PartId
        +byte ParentPartId
        +DfTissueLayer Layer0
        +DfTissueLayer Layer1
        +DfTissueLayer Layer2
        +DfTissueLayer Layer3
        +float CurrentBleedRateMlPerTick
        +bool IsAmputated
        +bool HasBone
    }

    class DfAnatomicalDamageEvaluator {
        +EvaluateStrike(ref DfBodyPartAnatomy, in DfMaterialTensor, float, float, float, bool)$ DfWoundOutcome
    }

    class DfMechanicalPowerGrid {
        +int TotalPowerGenerated
        +int TotalPowerLoad
        +bool IsGridOperational
        +TryAddComponent(in DfMachineComponent) bool
        +TrySetGearClutch(ushort, bool) bool
        +EvaluatePowerGrid() void
        +StepScrewPumps(DfSubterraneanHydrologyEngine) int
    }

    class DfCaveInEvent {
        <<struct>>
        +int X
        +int Y
        +int Z
        +ushort MaterialCode
        +float KineticEnergyJoules
        +bool TriggeredCollapse
        +int ImpactY
        +float FallDistanceMeters
    }

    class DfStructuralIntegrityScanner {
        +CalculateMaxUnsupportedSpan(in DfMaterialTensor, float)$ float
        +CalculateMaxUnsupportedSpan(MaterialId, float)$ float
        +CheckStructuralIntegrity(IVoxelVolume, int, int, int, out int, out float, int)$ bool
        +ScanAndExecuteCaveIns(VoxelWorld, int, int, int, Span~DfCaveInEvent~, int, int)$ int
    }

    class StrikerGeometry {
        <<struct>>
        +float MassKg
        +float VelocityMs
        +float ContactAreaMm2
        +float SharpnessRatio
        +float BallisticDragCoefficient
        +float SectionalDensity
        +float Momentum
        +float KineticEnergyJoules
        +CalculateDragDeceleration(float)$ float
    }

    class ShrapnelFragment {
        <<struct>>
        +Vector3 Position
        +Vector3 Velocity
        +float MassKg
        +float ContactAreaMm2
        +float SharpnessRatio
        +float BallisticDragCoefficient
        +float SectionalDensity
        +ushort SourceMaterialId
        +ToStrikerGeometry() StrikerGeometry
        +Step(float, float, float) ShrapnelFragment
    }

    class UniversalKineticStrikerEngine {
        +CalculateShearStressKpa(in StrikerGeometry, float)$ float
        +EvaluateVoxelExcavation(in StrikerGeometry, in DfMaterialTensor, float, float, float)$ VoxelExcavationOutcome
        +EvaluateAnatomicalStrike(ref DfBodyPartAnatomy, in StrikerGeometry, float, float, float)$ DfWoundOutcome
        +GenerateRockShatterShrapnel(in StrikerGeometry, in DfMaterialTensor, Vector3, Vector3, Span~ShrapnelFragment~, ushort, float, float)$ int
        +EvaluateShrapnelAnatomicalStrike(ref DfBodyPartAnatomy, in ShrapnelFragment, float, float)$ DfWoundOutcome
    }

    class DfSiegeProjectile {
        <<struct>>
        +uint ProjectileId
        +DfSiegeEngineType Type
        +ushort MaterialId
        +float MassKg
        +Vector3 Position
        +Vector3 Velocity
        +bool IsActive
        +ToStrikerGeometry() StrikerGeometry
    }

    class DfSiegeBallisticsEngine {
        +Windup(ref DfSiegeEngineState)$ bool
        +Fire(ref DfSiegeEngineState, out DfSiegeProjectile, uint, float)$ bool
        +Step(Span~DfSiegeProjectile~, float, float, float)$ void
        +SimulatePiercing(ref DfSiegeProjectile, float, float)$ bool
        +ImpactSolidRock(ref DfSiegeProjectile, in DfMaterialTensor, in Vector3, Span~ShrapnelFragment~, Span~DfBodyPartAnatomy~, ReadOnlySpan~Vector3~, Span~DfWoundOutcome~, out VoxelExcavationOutcome)$ int
    }

    %% Graduated Dwarf Fortress Macro Systems
    class DfAtmosphericCell {
        <<struct>>
        +DfPrecipitationType Precipitation
        +float PrecipitationIntensity
        +float CloudDensity
        +float WindSpeedX
        +float WindSpeedZ
        +float EvilTaint
        +float SurfaceAccumulationMm
    }

    class DfAtmosphericWeatherEngine {
        +int Width
        +int Length
        +GetCell(x, z) ref DfAtmosphericCell
        +Step(ambientTempUrist, densitySliderVal, evilFrequencySliderVal, dtSeconds) void
    }

    class DfFluvialCell {
        <<struct>>
        +float Elevation
        +float FlowAccumulation
        +float ChannelDepth
        +int DownhillDirection
        +bool IsRiver
    }

    class DfFluvialBasinEngine {
        +int Width
        +int Length
        +GetCell(x, z) ref DfFluvialCell
        +ComputeDrainageBasins(basinThresholdSliderVal) void
        +StepErosion(erosionSliderVal, dtYears) void
    }

    class DfPressurePlate {
        <<struct>>
        +uint PlateId
        +Vector3 Position
        +DfPressurePlateTriggerType TriggerType
        +float ThresholdValue
        +bool IsTriggered
        +uint LinkedTargetId
    }

    class DfBridgeComponent {
        <<struct>>
        +uint BridgeId
        +DfBridgeType Type
        +DfBridgeState State
        +Vector3 Origin
        +uint TransitionProgressTicks
        +bool AtomSmashCrushExecuted
    }

    class DfBridgeEngine {
        +EvaluatePlate(ref DfPressurePlate, currentInputValue, sensitivitySliderVal)$ bool
        +StepBridge(ref DfBridgeComponent, signalActive, speedSliderVal)$ void
    }

    class DfBeastDescriptor {
        <<struct>>
        +uint BeastId
        +DfBeastMaterialClass MaterialClass
        +DfBeastMorphology Morphology
        +DfBeastAttackVector AttackVector
        +float MassKg
        +float TemperatureUrist
        +CalculateKineticStrikeImpulse(strikingVelocityMps) float
        +CalculateContactShearStressKPa(strikingVelocityMps, contactDurationSeconds) float
    }

    class DfBeastGenerator {
        +GenerateBeast(seed, threatMultiplier)$ DfBeastDescriptor
    }

    class DfSmeltingCrucible {
        <<struct>>
        +uint CrucibleId
        +DfAlloyType TargetAlloy
        +float CurrentTemperatureUrist
        +float RequiredTemperatureUrist
        +float ReactionProgress
        +float FluxPurity
        +byte OutputBarYield
    }

    class DfMetallurgyEngine {
        +CreateCrucible(id, alloy, currentTempUrist, fluxPurity, baseRatePerSecond)$ DfSmeltingCrucible
        +StepCrucible(ref DfSmeltingCrucible, dtSeconds, sliderMultiplier)$ void
    }

    class DfFermentationVat {
        <<struct>>
        +uint VatId
        +DfBeverageType BeverageType
        +float CurrentTemperatureUrist
        +float FermentationProgress
        +byte OutputDrinkUnits
        +byte OutputSeedUnits
    }

    class DfBrewingEngine {
        +CreateVat(vatId, beverage, currentTempUrist, inputCrops)$ DfFermentationVat
        +StepVat(ref DfFermentationVat, dtSeconds, sliderMultiplier)$ void
        +CalculateDwarvenWorkModifier(bloodAlcoholPercent, secondsSinceLastDrink)$ float
        +StepBloodAlcoholClearance(currentBac, dtSeconds, liverEfficiency)$ float
    }

    class DfEntityEthicProfile {
        <<struct>>
        +float NatureSanctity
        +float SlaveryTolerance
        +float AnthropophagyAcceptance
        +float MercantileHonesty
    }

    class DfCaravanRecord {
        <<struct>>
        +uint CaravanId
        +DfCaravanSeason Season
        +float TotalWagonCapacityKg
        +float CurrentCarriedWeightKg
        +float AccumulatedTradeValue
        +float DiplomaticFriction
    }

    class DfTradeAndDiplomacyEngine {
        +CalculateCommodityPrice(baseValue, qualityMultiplier, demandMultiplier, tariffMultiplier)$ float
        +TryExecuteTrade(ref DfCaravanRecord, ref DfTradeAgreement, merchantEthics, itemBaseValue, itemWeightKg, itemUnits, isWoodenGood)$ bool
        +AccumulateLoggingFriction(ref float, neighborEthics, felledTreesCount, allowedTreeQuota)$ void
        +IsStateOfWar(diplomaticFriction)$ bool
    }

    %% Relationships
    VoxelWorld ..|> IVoxelVolume
    VoxelWorld *-- VoxelChunk
    VoxelChunk *-- Voxel
    VoxelPathfinder --> VoxelWorld : Queries voxels
    VoxelPathfinder ..> PathResult : Produces
    AabbVoxelCollider --> IVoxelVolume : Sweeps voxels
    AabbVoxelCollider ..> KinematicBodyState : Updates
    EcologyRealizer ..> NaturalHazardSensingEngine : Queries hazard vectors
    DfPressurizedHydrologyEngine ..> VoxelWorld : Advances continuous 0-7 fluid flow
    DfAnatomicalDamageEvaluator ..> DfBodyPartAnatomy : Updates
    DfMechanicalPowerGrid ..> DfSubterraneanHydrologyEngine : Pumps fluid
    DfStructuralIntegrityScanner ..> VoxelWorld : Evaluates support & executes collapses
    DfStructuralIntegrityScanner ..> DfCaveInEvent : Emits
    UniversalKineticStrikerEngine ..> StrikerGeometry : Evaluates shear stress
    UniversalKineticStrikerEngine ..> ShrapnelFragment : Generates on tau >= Fracture
    DfSiegeProjectile ..> StrikerGeometry : Converts to continuous continuum
    DfSiegeBallisticsEngine ..> UniversalKineticStrikerEngine : Evaluates rock impacts and shrapnel
    DfAtmosphericWeatherEngine *-- DfAtmosphericCell : Cellular grid
    DfFluvialBasinEngine *-- DfFluvialCell : Flow accumulation grid
    DfBridgeEngine ..> DfBridgeComponent : Drives state machine
    DfBridgeEngine ..> DfPressurePlate : Evaluates triggers
    DfBeastGenerator ..> DfBeastDescriptor : Deterministic synthesis
    DfMetallurgyEngine ..> DfSmeltingCrucible : Advances thermal reaction
    DfBrewingEngine ..> DfFermentationVat : Advances yeast kinetics
    DfTradeAndDiplomacyEngine ..> DfCaravanRecord : Processes trades
    DfTradeAndDiplomacyEngine ..> DfEntityEthicProfile : Checks taboos
```

---

## 3. Presentation Layer Block Diagram

The Godot C# presentation layer operates entirely outside the Core domain:

```mermaid
classDiagram
    direction TB

    class MainWorld {
        -VoxelWorld _voxelWorld
        -GreedyVoxelMesher _mesher
        -DoubleBufferedSnapshot~WorldRenderSnapshot~ _snapshotBuffer
        -VoxelWorldPresentation _voxelPresentation
        -VoxelSliceCapRenderer _sliceCapRenderer
        -FluidImmersionPresenter _fluidImmersionPresenter
        -CameraController _cameraController
        -NaturalHazardSensingEngine _hazardSensing
        -EcologyRealizer _ecologyRealizer
        +override _Ready() void
        +override _Process(double delta) void
        -SetupEnvironment() void
        -HandleMiningInteraction() void
    }

    class VoxelSliceCapRenderer {
        -MeshInstance3D _capMeshInstance
        +UpdateSliceCap(VoxelWorld world, int sliceY) void
        +ClearCapMesh() void
    }

    class FluidImmersionPresenter {
        +DoubleBufferedSnapshot~WorldRenderSnapshot~ SnapshotBuffer
        +override _Process(double delta) void
    }

    class VoxelWorldPresentation {
        -Dictionary~ChunkCoord, VoxelChunkNode~ _chunkNodes
        -ShaderMaterial _terrainMaterial
        +UpdateFromSnapshot(WorldRenderSnapshot snapshot) void
    }

    class CameraController {
        +CameraMode CurrentMode
        +float MovementSpeed
        +float MouseSensitivity
        +override _UnhandledInput(InputEvent @event) void
        +override _Process(double delta) void
    }

    class GreedyVoxelMesher {
        +MeshChunk(VoxelChunk chunk, ChunkNeighborhood neighbors) ChunkMeshData
    }

    MainWorld --> VoxelWorldPresentation
    MainWorld --> VoxelSliceCapRenderer
    MainWorld --> FluidImmersionPresenter
    MainWorld --> CameraController
    MainWorld --> GreedyVoxelMesher
    VoxelWorldPresentation --> GreedyVoxelMesher
```

---

## 4. Software Design Protocol & Invariants Checklist

When adding or refactoring classes across Project Chimera, enforce these software protocols:

1. **Zero-Polymorphic Allocations in DoD Loops:** No virtual methods or abstract dispatch inside micro-tick 60Hz loops. Use unmanaged structs (`readonly struct`) and static/inlined methods.
2. **Contract Boundaries:** Shared contracts live in `Chimera.Core.Contracts`. All simulation tickable systems implement `ISimulationTickable`.
3. **Double Buffered Thread Boundary:** Any data crossing from the 60 Hz simulation worker thread to the Godot rendering thread must pass through `DoubleBufferedSnapshot<T>`.
4. **Coordinate Conversions:** Always use `VoxelWorld.WorldToChunk(x, y, z, out lx, out ly, out lz)` to prevent negative coordinate off-by-one errors.
5. **Main-Thread Presentation Mutation Invariant:** Background 60Hz worker threads must NEVER call Godot scene tree mutations (`get_position()`, `set_color()`, `AddChild()`). Worker threads write exclusively to pure C# unmanaged state (e.g. `_pendingSporeLightPos`, `_pendingSporeLightColor`); presentation synchronization occurs exclusively during `_Process` on the main UI thread.

---

## 5. The Three-Tier Living Constitution & Offline Governance Architecture

To eliminate LLM context degradation, instruction amnesia, and prompt bloat, Project Chimera partitions its rules, skills, and safeguards into three functional tiers:

| Constitution Tier | Storage & Format | Enforcement Mechanism | Token Overhead |
|---|---|---|---|
| **Tier 1: Compact Rules Diet** | `AGENTS.md` (<= 115 lines, <= 20 KB) | Mandatory Line 1 prompt header, standard controls, and lane ownership boundaries | Minimal (<2,000 tokens on boot) |
| **Tier 2: Progressive Disclosure Skills** | `.agents/skills/<skill>/SKILL.md` (23 modular skills) | Loaded on-demand only when a task explicitly references the domain | 0 tokens until activated |
| **Tier 3: Programmatic Machine Gates** | `src/Chimera.Tests/ContractsAndArchitectureTests.cs` & `.git/hooks/pre-commit` | Deterministic C# unit tests and offline Git hooks | **0 tokens permanently** (Sub-second offline verification) |

### 5.1 Universal Deterministic Proof Harvester (`scripts/capture_scene_proof.ps1`)
To ensure compliance with **Law XII (Zero-Blind-Handoff)** without risking process hangs or CLI timeouts:
- **Asynchronous File-Backed Streams:** Standard output and error redirect to disk (`logs/proof_stdout.log`), preventing Windows 4KB OS pipe deadlocks.
- **Freshness Verification:** Checks pre-existing file timestamps to ensure proof images are generated by the active run.
- **Watchdog Timeout:** Terminates lingering child process handles after a configurable timeout (default: 30s).
- **SAPI COM Thread Rescue:** If the image is written before SAPI COM audio cleanup hangs, the watchdog verifies file bytes and safely rescues the execution with `exit 0`.

### 5.2 Single-Seed Authentic Proving Grounds Standard (`Seed 3249654f4f44954`)
Per **Law IV** and **Law V**, isolated synthetic box-room proving scenes (`Math.Abs(x) == 16`) are permanently retired. All testing executes within authentic whole-world streaming terrain:
- **Seed Standard:** Hardened deterministic whole-world Seed `3249654f4f44954` (`0x03249654F4F44954` / `226475459341404500`).
- **Dynamic Test Scenario & Spawn Routing:** `MainWorld._Ready()` parses CLI flags `--test <name>` and `--spawn <x,y,z>`, automatically resolving 16 canonical geological landmarks with solid footing and 2-block open-air headroom.
- **In-Game Chat Command Teleportation:** In-game Minecraft command chat (`[T]`/`[/]`) supports `/test <name>` to instantaneously transition avatars between test facilities without engine restarts.
- **Cyber-Industrial Proving Grounds Console:** `docs/dashboard/test_grounds.html` provides a 1-click launcher and clipboard card directory with auto-prepended project paths.

