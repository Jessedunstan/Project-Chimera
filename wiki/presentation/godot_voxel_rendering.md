---
title: "Godot 4 Voxel Rendering, Shaders & Camera Presentation"
category: "presentation"
status: "stable"
last_updated: "2026-10-27"
owner_role: "df-simulation"
source_files:
  - "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs"
  - "src/Chimera.Presentation.Godot/Scripts/Voxel/VoxelWorldPresentation.cs"
  - "src/Chimera.Presentation.Godot/Scripts/Voxel/VoxelChunkNode.cs"
  - "src/Chimera.Presentation.Godot/Scripts/Camera/CameraController.cs"
  - "src/Chimera.Presentation.Godot/Shaders/voxel_terrain.gdshader"
depends_on:
  - "wiki/architecture/application_block_diagram.md"
  - "wiki/architecture/model_view_isolation.md"
---

# Godot 4 Voxel Rendering, Shaders & Camera Presentation

[Wiki Home](../README.md) > Presentation > Godot Voxel Rendering

---

## 1. Overview & Rendering Pipeline

`Chimera.Presentation.Godot` provides the visual viewport and user input handling for the simulation. It consumes snapshots published by the simulation worker thread via `DoubleBufferedSnapshot<WorldRenderSnapshot>`.

```mermaid
flowchart TD
    Snapshot["WorldRenderSnapshot (Simulation Thread)"] --> DBS["DoubleBufferedSnapshot Swap"]
    DBS --> MW["MainWorld._Process()"]
    MW --> VWP["VoxelWorldPresentation.UpdateFromSnapshot()"]
    
    VWP --> DirtyCheck{"Chunk Mesh Dirty?"}
    DirtyCheck -->|Yes| UpdateMesh["Update ArrayMesh on VoxelChunkNode\nAssign voxel_terrain.gdshader"]
    DirtyCheck -->|No| SkipMesh["Retain Existing GPU Geometry"]
    
    MW --> UpdatePawns["Reposition & Orient Creature Meshes (Predator/Prey Capsules)"]
    MW --> UpdateShelter["Update Shelter Den Door Position & Sealing Color"]
    MW --> UpdateHUD["Update Tactical DF / Rain Hazard HUD"]
```

---

## 2. Greedy Chunk Meshing Integration

To achieve high rendering performance with large voxel landscapes:
- Chunks of $16 \times 16 \times 16$ voxels are meshed using [`GreedyVoxelMesher.cs`](../../src/Chimera.Core/Voxels/GreedyVoxelMesher.cs).
- Adjacent coplanar quad faces of identical material are merged into single larger quads.
- Reduces raw polygon count by up to $85\%$ compared to naive 6-quad-per-block meshing.
- Resulting vertices, normals, and UVs are uploaded to Godot `ArrayMesh` instances.

---

## 3. Custom Multi-Spectrum Shader (`voxel_terrain.gdshader`)

Terrain rendering utilizes a custom GLSL shader that responds dynamically to continuous simulation sliders:

### Shader Capabilities:
1. **Thermal Radiance:** Evaluates local voxel temperature ($K$) to render blackbody incandescence.
2. **Bioluminescence:** Directly samples entity emission intensity uniforms $[0.0, 1.0]$.
3. **Chromatic Adaptation:** Blends creature and foliage color towards ambient background voxels.
4. **Wetness & Flood Specularity:** Reflectivity and roughness uniforms scale with Rain Hazard Cycle flood depth.

---

## 4. Camera & Input Controller (`CameraController.cs`)

Provides dual operational perspectives:
- **Dwarf Fortress Commander / RTS Mode:** Top-down angled perspective with WASD panning, mouse-wheel elevation zoom, and middle-mouse orbit rotation. In commander mode, the Hero kinematic body continues stepping with idle gravity inputs to ensure it rests realistically on voxel terrain.
- **Hero Mode (First/Third-Person):** Locked to player pawn with mouse freelook, WASD walking, swept AABB physics, discrete gravity acceleration ($28.0\text{ m/s}^2$), jumping ($6.5\text{ m/s}$), and Minecraft-style 1-block auto-step-up without halting momentum. In first-person mode, the hero avatar mesh is automatically hidden to avoid view occlusion.

### Mining & Block Placement Controls:
- **Left Mouse Click:** Raycasts via 3D DDA (`VoxelRaycast`), destroys hit voxel, marks chunk and face neighbors dirty, streams edit to simulation worker thread.
- **Right Mouse Click:** Raycasts and places active material voxel in the adjacent free cell (`PlacementVoxel`).

### Hero Kinematics & Discrete 60Hz Physics:
The Hero controller links directly to pure C# [`AabbVoxelCollider.cs`](../../src/Chimera.Core/Physics/AabbVoxelCollider.cs):
1. **Swept Collision Integration:** Sub-tick displacements are swept per axis (Y $\to$ X $\to$ Z), completely eliminating tunneling.
2. **Discrete 1-Block Auto-Step-Up:** When horizontal movement hits a 1-block solid ledge with sufficient headroom, the collider elevates the kinematic body by 1.0 block and advances it onto the step top.
3. **Live Tactical HUD Telemetry:** `MainWorld.cs` renders real-time position, velocity, and ground contact state directly on the HUD banner.

---

## 5. Tactical Alert Banners & Procedural Audio Feedback

`MainWorld.cs` translates environmental cycle thresholds into visual banners and real-time audio:
- **Tactical Alert Banner:** Top-center emergency status display reflecting `RainHazardPhase` transitions:
  - *PrecycleTremor:* Amber warning with tremor intensity percentage (`⚠ TACTICAL WARNING: PRECYCLE SEISMIC TREMORS DETECTED`).
  - *WaterAccumulation:* Orange alert with countdown to bunker sealing (`🌧 CRITICAL ALERT: WATER ACCUMULATION & FLOOD DETECTED`).
  - *LethalDownpour:* Flashing crimson banner (`☠ DILUVIAN EMERGENCY: LETHAL DOWNPOUR ACTIVE (>15,000 N CRUSH)`).
  - *ShelterHibernation:* Cyan safe indicator (`🛡 HIBERNATION ACTIVE: CREATURES SAFE IN BUNKER ALPHA`).
- **Procedural Seismic Audio Generator (`AudioStreamGenerator`):** Synthesizes low-frequency rumble (30-60 Hz modulated brownian noise) scaled to `TremorIntensity` and kinetic crush force without external audio asset dependencies, executing safely in headless mode.
