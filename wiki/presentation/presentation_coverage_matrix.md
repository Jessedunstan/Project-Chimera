---
title: "Project Chimera — Simulation-to-Presentation Coverage Matrix"
category: "presentation"
status: "stable"
last_updated: "2026-10-30"
owner_role: "reference-coordinator"
source_files:
  - "src/Chimera.Core/Presentation/WorldRenderSnapshot.cs"
  - "src/Chimera.Core/Presentation/DoubleBufferedSnapshot.cs"
  - "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs"
  - "src/Chimera.Presentation.Godot/Scripts/Camera/CameraController.cs"
depends_on:
  - "wiki/architecture/application_block_diagram.md"
  - "wiki/presentation/godot_voxel_rendering.md"
---

# Project Chimera — Simulation-to-Presentation Coverage Matrix

[Wiki Home](../README.md) > Presentation > Coverage Matrix

This living matrix tracks the **bi-directional actualization** between pure C# simulation engines in `Chimera.Core` and the Godot 4.7.2 Mono presentation layer. It ensures that every mechanical breakthrough in Core is visible, tangible, and interactable in the game view.

---

## 1. Systemic Coverage Dashboard

```mermaid
pie title Presentation Actualization Status
    "🟢 Fully Rendered & Verified" : 15
    "🟡 Core Ready (Presentation Hook In Flight)" : 3
    "⚪ Simulation Staged / Planned" : 4
```

---

## 2. Granular Feature Coverage Matrix

### 2.1 Minecraft Java Voxel Sandboxing & Kinematics
| Core Simulation Component | Core Authority File | Presentation Hook / Visual Node | Status | Notes / Next Sprint |
|---|---|---|---|---|
| **Sparse 16x16x16 Voxel Chunks** | `VoxelWorld.cs`, `VoxelChunk.cs` | `VoxelWorldPresentation.cs`, `VoxelChunkNode.cs` | 🟢 Fully Rendered | Meshed via `GreedyVoxelMesher` ($85\%$ polygon reduction). |
| **Fast 3D DDA & Kinetic Striker Mining** | `VoxelRaycast.cs`, `UniversalKineticStrikerEngine.cs` | `MainWorld._UnhandledInput`, `MainWorld.cs` | 🟢 Fully Rendered | Continuous `StrikerGeometry` mining via `MineVoxelWithStriker`, shear stress checks, and DF cave-ins. |
| **Swept AABB Kinematics** | `AabbVoxelCollider.cs` | `CameraController.cs`, `MainWorld.cs` | 🟢 Fully Rendered | Simulation-authoritative movement bridge active at 60 Hz. |
| **1-Block Auto-Step-Up** | `AabbVoxelCollider.cs` | `CameraController.cs` | 🟢 Fully Rendered | Swept obstacle detection elevates body onto 1-block steps. |
| **Minecraft Java Bounding Box** | `KinematicBodyState.cs` | `CameraController.HeroAvatar` | 🟢 Fully Rendered | $0.58\text{m} \times 1.55\text{m}$, $1.38\text{m}$ eye level, $28\text{ m/s}^2$ gravity. |
| **Subterranean Cavern Stratigraphy (Y: -4 to 4)** | `DfCavernStratigraphyGenerator.cs`, `VoxelWorld.cs` | `MainWorld.cs`, `VoxelWorldPresentation.cs` | 🟢 Fully Rendered | Multi-tier procedural caverns (Spore Forest, Sunken Sea, Adamantine Abyss) with hollow interior ceilings rendered via outward-normal greedy meshing. |
| **Interactive Right-Click Fort Construction** | `VoxelRaycast.cs`, `VoxelWorld.cs` | `MainWorld._UnhandledInput` | 🟢 Fully Rendered | Mouse right-click places solid stone blocks mapped from active tool hotbar slot into `PlacementVoxel` coordinates across Commander and Hero modes. |
| **Z-Level Cutaway Slicing** | `VoxelWorld.cs` | `voxel_terrain.gdshader`, `MainWorld.cs` | 🟢 Fully Rendered | GPU-based discard slicing (`u_slice_y`) and horizontal top-face dark caps (`Q/E`, `Ctrl+Wheel`). |
| **Bayer 4x4 Dithered Roof Cutaway** | `VoxelWorld.cs` | `voxel_terrain.gdshader`, `MainWorld.cs` | 🟢 Fully Rendered | Ray tube dither dissolve with strictly protected floor and back walls. |
| **Hero Possession & Ride-Along AI** | `PawnJobDriver3D.cs` | `CameraController.cs` | 🟢 Fully Rendered | Seamless possession with ride-along AI and Isometric focus lock (`L` key). |

---

### 2.2 Dwarf Fortress Macro-Physics & Engineering
| Core Simulation Component | Core Authority File | Presentation Hook / Visual Node | Status | Notes / Next Sprint |
|---|---|---|---|---|
| **Material Tensors & Manifest** | `DfMaterialTensor.cs`, `DfMaterialManifest.cs` | `voxel_terrain.gdshader` (Albedo/Roughness) | 🟢 Fully Rendered | Material colors and physical roughness mapped onto voxels. |
| **Universal Kinetic Striker & Hotbar Wear** | `UniversalKineticStrikerEngine.cs`, `StrikerGeometry.cs` | `MainWorld.cs` (Tool Hotbar Keys [1-4], [R] Hone Edge, [F] Anvil Reforge, HUD Telemetry) | 🟢 Fully Rendered | Continuous mass/velocity/tip/sharpness tools with Newton's 3rd law edge blunting against hard rocks, abrasive mass erosion on honing (0.05% loss/hone), anvil reforging consuming metal ingots to restore full pristine mass, and live physical telemetry. |
| **Structural Integrity & Cave-Ins** | `DfStructuralIntegrityScanner.cs` | `MainWorld._pendingEdits`, `WorldRenderSnapshot.CaveInEvents` | 🟢 Fully Rendered | Connected to interactive mining; no-floating-blocks invariant enforced; falling debris simulation with kinetic energy $E_k = m g h$ landed on floor as rubble pile and emitted in `WorldRenderSnapshot`. |
| **Subterranean Hydrology & Fluid Shaders** | `DfCavernStratigraphyGenerator.cs`, `DfSubterraneanHydrologyEngine.cs` | `VoxelChunkNode.FluidMeshInstance`, `voxel_fluid.gdshader` | 🟢 Fully Rendered | Translucent Sunken Sea water basins (0.80 alpha, animated sinusoidal wave ripples, specular highlights) and molten Magma Sea flows with procedural cooling crust noise and pulsating thermal emission. |
| **Thermodynamics & Heat Diffusion** | `DfThermodynamicsEngine.cs` | `voxel_terrain.gdshader` (Emission) | 🟢 Fully Rendered | Thermal radiance and incandescent glow active in shader. |
| **Tissue Anatomy & Damage Tensors** | `DfBodyPartAnatomy.cs`, `DfAnatomicalDamageEvaluator.cs` | `HumanoidVoxelRigNode.cs`, `SeveredVoxelLimbNode.cs`, `severed_tissue_cap.gdshader` | 🟢 Fully Rendered | Procedural contact combat IK, dismemberment unparenting, and concentric tissue cap shader active. |
| **Atmospheric Weather & Precipitations** | `DfAtmosphericWeatherEngine.cs`, `DfAtmosphericCell.cs` | `GPUParticles3D` (`_weatherParticles`), HUD Telemetry (`MainWorld.cs`), `[T]` Cycle Toggle | 🟢 Fully Rendered | 60Hz weather engine projected into `WorldRenderSnapshot.Environment`; dynamic GPU particle color/velocity/spread updates for Rain, Snow (< 10,000 Urist), Blood Rain, and Thrilling Sludge. |
| **Rotational Power Grids & Minecarts** | `DfMechanicalPowerGrid.cs`, `DfMinecart.cs`, `DfMinecartKinematicsEngine.cs` | Presentation Node Pending | 🟡 Core Ready | 3D swept AABB entity collisions, momentum transfer, vertical ragdoll loft, beast derailments, and voxel obstacle rebound live in Core. |

---

### 2.3 RimWorld Micro-Psychology & Social Dynamics
| Core Simulation Component | Core Authority File | Presentation Hook / Visual Node | Status | Notes / Next Sprint |
|---|---|---|---|---|
| **Continuous Needs & Mood ODE** | `PawnNeedTracker.cs`, `ContinuousMoodModel.cs` | Tactical HUD Banner (`MainWorld.cs`) | 🟢 Fully Rendered | Real-time Food, Rest, Joy, and Mood displayed on HUD. |
| **Mental Break State Machine** | `AdvancedMentalBreakSystem.cs` | Emissive Alert & Rig Animation | 🟢 Fully Rendered | Displays break state in HUD; triggers procedural agitated swing. |
| **3D Need-Driven Job Driver** | `PawnJobDriver3D.cs` | `MainWorld.cs` (60Hz Worker Loop) | 🟢 Fully Rendered | Colonist autonomously walks between dining table, bed, shrine. |
| **Compound Voxel Humanoid Rig** | `PawnVoxelRigDescriptor.cs` | `HumanoidVoxelRigNode.cs` | 🟢 Fully Rendered | 6 articulated cuboid boxes with shoulder/hip procedural swings. |
| **Procedural Contact IK & Dismemberment** | `WorldRenderSnapshot.cs`, `DfAnatomicalDamageEvaluator.cs` | `ProceduralContactIkSolver.cs`, `HumanoidVoxelRigNode.cs`, `SeveredVoxelLimbNode.cs` | 🟢 Fully Rendered | Two-bone analytical IK for hands, cranial/jaw bite aiming to defender sockets, dynamic unparenting with swept AABB tumbling. |
| **Runic Grafts & Fantasy Alchemy** | `RunicAugmentationRegistry.cs` | Rig Shader & Telemetry | 🟡 Core Ready | Efficiency multipliers live; visual graft models staged. |

---

### 2.4 Rain World Autonomous Ecosystem & Hazards
| Core Simulation Component | Core Authority File | Presentation Hook / Visual Node | Status | Notes / Next Sprint |
|---|---|---|---|---|
| **Trophic Food Web & Spawning** | `AutonomousOffscreenEcosystem.cs` | `CreatureRenderProjector.cs` | 🟢 Fully Rendered | Spawns Apex Predator, Preys, Scavenger into active world. |
| **Diluvian Rain Hazard Cycle** | `DiluvianRainHazardEngine.cs` | Tactical Banner & Pressure Door | 🟢 Fully Rendered | Tremor, accumulation, lethal downpour, and hibernation active. |
| **Procedural Seismic Tremor Sound** | `DiluvianRainHazardEngine.cs` | `AudioStreamGeneratorPlayback` | 🟢 Fully Rendered | Real-time modulated brownian rumble scaled to crush force. |
| **Shelter Den Evacuation & Lockdown** | `ShelterEvacuationController.cs` | Dynamic Door Material (`MainWorld.cs`) | 🟢 Fully Rendered | Emissive green open $\to$ crimson sealed bunker lockdown. |
| **3D VoxelPathfinder Waypoint Steering** | `VoxelPathfinder.cs`, `ZeroAllocSteering.cs` | Creature Capsule Transforms | 🟢 Fully Rendered | Creatures navigate around cliffs, obstacles, and up 1-block steps. |
| **Segmented Creature Verlet Ragdoll** | `SegmentedCreatureVoxelRigNode.cs` | Godot 3D Multi-Chunk Rig | 🟢 Fully Rendered | Derives segment yaw/pitch from adjacent body chunks. |

---

### 2.5 Audio, Music & Immersion
| Core Simulation Component | Core Authority File | Presentation Hook / Visual Node | Status | Notes / Next Sprint |
|---|---|---|---|---|
| **Procedural Ambient Music Synthesizer** | `RecreationKind.Music` | `AmbientMusicManager.cs` (`AudioStreamGenerator`) | 🟢 Fully Rendered | Real-time C418/Rain World style modal pentatonic ambient synth; adaptive to surface/cavern/shelter/storm. |
| **Custom Music Track Loader** | `Audio/Music/*.ogg, *.mp3, *.wav` | `AmbientMusicManager.cs` (`AudioStreamPlayer`) | 🟢 Fully Rendered | Auto-scans and loops custom soundtrack files with crossfading and fallback to procedural synth. |
| **Zero-Starvation Audio Watchdog** | `AmbientMusicManager.cs` | Buffer Priming & Silence Pushing | 🟢 Fully Rendered | Feeds zero-amplitude frames during rests to eliminate WASAPI device re-activation cycles. |
| **Interactive Music Controls** | Presentation Input Event | `AmbientMusicManager.HandleInput` | 🟢 Fully Rendered | [M] Mute, [N] Skip/Next, [[] Vol-, []] Vol+ with live tactical HUD telemetry. |

---

## 3. Protocol for Maintaining this Matrix

1. **Before Closing Any Session:** The agent runs `chimera-bridge-sentinel` to review any new methods or fields added to `Chimera.Core`.
2. **Flagging Gaps:** If Core has a feature with no presentation projection, it must be logged above with an explicit next sprint assignment.
3. **Purity Verification:** Run `dotnet test Chimera.sln` to confirm zero compiler errors and zero Godot dependencies in Core.
