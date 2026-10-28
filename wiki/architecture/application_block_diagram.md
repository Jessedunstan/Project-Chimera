---
title: "Application Block Diagram & Class Hierarchy"
category: "architecture"
status: "stable"
last_updated: "2026-10-27"
owner_role: "reference-coordinator"
source_files:
  - "src/Chimera.Core/Voxels/VoxelWorld.cs"
  - "src/Chimera.Core/Navigation/VoxelPathfinder.cs"
  - "src/Chimera.Core/Physics/AabbVoxelCollider.cs"
  - "src/Chimera.Core/Ecology/Realization/EcologyRealizer.cs"
  - "src/Chimera.Core/Ecology/Realization/ShelterEvacuationController.cs"
  - "src/Chimera.Core/Presentation/DoubleBufferedSnapshot.cs"
  - "src/Chimera.Core/Macro/Anatomy/DfBodyPartAnatomy.cs"
  - "src/Chimera.Core/Macro/Mechanisms/DfMechanicalPowerGrid.cs"
  - "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs"
  - "src/Chimera.Presentation.Godot/Scripts/Voxel/VoxelWorldPresentation.cs"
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
        VWP["VoxelWorldPresentation.cs (Mesh Instances & Material)"]
        CC["CameraController.cs (RTS & Hero Orbit/First-Person)"]
        GVM["GreedyVoxelMesher.cs (Client Mesh Generation)"]
        VR["VoxelRaycast.cs (Interactive Mining & Placing DDA)"]
        Shaders["voxel_terrain.gdshader (Thermal, Biolum, Chromatic)"]
    end

    subgraph ThreadBoundary["Lock-Free Concurrency Boundary"]
        DBS["DoubleBufferedSnapshot<WorldRenderSnapshot>\n(Interlocked.Exchange / Volatile.Read)"]
    end

    subgraph SimulationContainer["Chimera.Core (.NET 8 Pure C# Backend)"]
        VW["VoxelWorld.cs\n(Sparse 16x16x16 Chunk Manager)"]
        VP["VoxelPathfinder.cs\n(3D A* Euclidean Grid Navigation)"]
        AVC["AabbVoxelCollider.cs\n(Swept 60Hz Kinematic Collisions)"]
        ER["EcologyRealizer.cs\n(Predator/Prey/Scavenger Behaviors)"]
        SEC["ShelterEvacuationController.cs\n(Den Lockdown & Flood Refuge)"]
        EHC["EnvironmentalHazardCycle.cs\n(Rain World Cycle & Downpour)"]
        GSG["GeologicalStratigraphyGenerator.cs\n(4-Tier DF Seeded Stratigraphy)"]
        HL["HistoricalLedger.cs\n(Native Memory Unmanaged Chronicle)"]
        SME["SliderMathEngine & ReactionMatrix.cs\n(Thermodynamics & Scaling)"]
    end

    %% Flow connections
    MW -->|Polls current snapshot| DBS
    MW -->|Raycasts against| VW
    SimulationContainer -->|Publishes completed tick| DBS
    MW -->|Renders chunks via| VWP
    VWP -->|Applies shader| Shaders
    VW -->|Voxel collision checks| AVC
    VW -->|Cell query & walkable floor| VP
    ER -->|Dispatches movement & flee| VP
    ER -->|Queries den refuge| SEC
    SEC -->|Checks downpour state| EHC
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
        <<struct>>
        +MaterialId Material
        +byte Shape
        +byte Flags
        +byte LightEmission
        +bool IsSolid
        +bool IsAir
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

    %% Ecology & Realization Subsystem
    class EcologyRealizer {
        -RealizedBehaviorState[] _internalStates
        +float HuntingHungerThreshold
        +float PerceptionRadius
        +EvaluateCreatureTick(ref CreatureAgent agent, ReadOnlySpan~CreatureAgent~ others, in EnvironmentalHazardCycle cycle) RealizedBehaviorState
        +IsShelterSeekingPhase(in EnvironmentalHazardCycle cycle)$ bool
    }

    class ShelterEvacuationController {
        -List~ShelterDen~ _dens
        +RegisterDen(ShelterDen den) void
        +RequestEvacuation(ulong entityId, Vector3 entityPos, float massKg, out ShelterDen? den) bool
        +TryExit(ulong entityId, out ShelterDen? den) bool
        +EnforceLockdown() void
    }

    class EnvironmentalHazardCycle {
        +int CycleDurationSeconds
        +RainHazardPhase CurrentPhase
        +bool SheltersLocked
        +StepCycle(float dt) void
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
        +bool IsInteractingAtGoal
        +EvaluateHighestPriorityJob(needTracker, breakSystem, out utility) PawnJobKind
        +StartJob(job, goal, pathfinder, volume, pos, tick) bool
        +StepJobMicroTick(tick, volume, in health, needTracker, ref pos, ref vel, out legSwing, out armSwing) void
    }

    class PawnSensoryPerception {
        +CanPawnSeeTarget(volume, eyePos, forward, targetPos, in health, lux, hasDragonEye)$ bool
        +CanPawnHearSound(volume, earPos, soundOrigin, loudness, in health)$ bool
        +ObserveEvents(volume, eyePos, forward, events, in health, in profile, pool, tick)$ void
    }

    class RunicAugmentationRegistry {
        +GetDef(RunicAugmentationKind kind)$ RunicAugmentationDef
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

    %% Relationships
    VoxelWorld ..|> IVoxelVolume
    VoxelWorld *-- VoxelChunk
    VoxelChunk *-- Voxel
    VoxelPathfinder --> VoxelWorld : Queries voxels
    VoxelPathfinder ..> PathResult : Produces
    AabbVoxelCollider --> IVoxelVolume : Sweeps voxels
    AabbVoxelCollider ..> KinematicBodyState : Updates
    EcologyRealizer ..> EnvironmentalHazardCycle : Evaluates
    ShelterEvacuationController ..> EnvironmentalHazardCycle : Responds to
    DfAnatomicalDamageEvaluator ..> DfBodyPartAnatomy : Updates
    DfMechanicalPowerGrid ..> DfSubterraneanHydrologyEngine : Pumps fluid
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
        -CameraController _cameraController
        -EnvironmentalHazardCycle _hazardCycle
        -ShelterEvacuationController _evacuationController
        -EcologyRealizer _ecologyRealizer
        +override _Ready() void
        +override _Process(double delta) void
        -SetupEnvironment() void
        -HandleMiningInteraction() void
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
