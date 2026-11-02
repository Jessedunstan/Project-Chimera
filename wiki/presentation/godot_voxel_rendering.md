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

## 3.1 Translucent Fluid & Molten Magma Shaders (`voxel_fluid.gdshader`)

Subterranean fluid rendering separates solid opaque rock from permeable liquids via **Dual-Surface Greedy Meshing**:
- **Greedy Dual-Buffer Mesher:** `GreedyVoxelMesher` partitions greedy quads into two buffers inside `ChunkMeshData`:
  - `AddQuad`: Opaque solid rock, soil, and ores attached to `MeshInstance3D` with trimesh physics collision.
  - `AddFluidQuad`: Permeable liquids (`LiquidWater`, `LiquidMagma`) attached to `FluidMeshInstance` with zero collision obstruction, allowing colonists and creatures to swim, wade, and navigate.
- **Physical Depth-Fade Absorption:** Using Godot 4 `hint_depth_texture` and `INV_PROJECTION_MATRIX`, linear depth difference ($\Delta z = z_{\text{linear}} - z_{\text{surface}}$) is calculated per fragment. Applies the **Beer-Lambert exponential absorption law** ($A = 1 - e^{-\Delta z / d_{\text{absorb}}}$), smoothly deepening water coloration from shallow azure to abyssal cyan/indigo and eliminating hard polygon intersection clipping along cavern rock walls via soft shore fading.
- **Refractive Flow Distortion:** Uses dual-direction sinusoidal wave derivatives coupled with `hint_screen_texture` and perturbed normal mapping. Underwater rock surfaces refract dynamically with traveling ripples, while upward water surfaces exhibit animated specular gleam and Fresnel edge reflections.
- **Molten Magma Dynamics:** Viscous convective flow simulation featuring procedural semi-solid cooling crust plate drift, fiery fissure heat veins, and pulsating incandescent core emission ($T \sim 1450\text{ K}$, $2.8\times$ emission boost).
- **Z-Slice Cutaway Synchronization:** `VoxelWorldPresentation.SetSliceY(sliceY)` and `SetCutawayFocus` synchronize GPU discard planes and Bayer-dithered cutaway cones across both terrain and fluid shaders simultaneously.

---

## 4. Camera & Input Controller (`CameraController.cs`)

Provides dual operational perspectives powered by the **Authoritative Simulation Bridge**:
- **Dwarf Fortress Commander / RTS Mode:** Top-down angled perspective with WASD panning, mouse-wheel elevation zoom, and middle-mouse orbit rotation. In commander mode, the Hero kinematic body continues stepping with idle gravity inputs to ensure it rests realistically on voxel terrain.
- **Hero Mode (First/Third-Person):** Locked to player pawn with mouse freelook, WASD walking ($4.6\text{ m/s}$), Shift sprinting ($6.2\text{ m/s}$), discrete gravity ($28.0\text{ m/s}^2$), jumping ($8.65\text{ m/s}$ reaching $\sim 1.26\text{–}1.33$ blocks apex), swept AABB physics, and Minecraft-style 1-block auto-step-up. In first-person mode, the hero avatar mesh is automatically hidden to avoid view occlusion, and camera eye level is locked at $1.38\text{ m}$ above feet.

### Simulation-Authoritative Input Streaming Architecture:
1. **Presentation Captures Intent:** `CameraController.GetHeroInputIntent()` packages WASD direction, `Space` jump, and `Shift` sprint into an unmanaged, pure C# `KinematicInput` struct.
2. **Worker Thread 60Hz Step:** The simulation worker loop in `MainWorld.cs` advances `AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in _heroInput)` on the background thread.
3. **Atomic Snapshot Publishing:** Authoritative `HeroKinematicState` is bundled into `WorldRenderSnapshot` and published via `DoubleBufferedSnapshot`.
4. **Presentation Interpolation:** Godot's `_Process()` reads the front snapshot and aligns `Camera3D` and `HeroAvatar` smoothly with zero thread contention and zero simulation desync.
5. **Zero Fake Viewmodels:** Hardcoded placeholder viewmodels are purged; tool meshes appear only when an authentic crafted tool is held in Core inventory.

### Mining, Block Placement & Subterranean Crop Agriculture:
- **Left Mouse Click:** Raycasts via 3D DDA (`VoxelRaycast`), evaluates physical strike using `UniversalKineticStriker` with the active striker geometry, marks chunk dirty, and enqueues edit for simulation worker thread execution.
- **Right Mouse Click:** Raycasts via 3D DDA to identify `PlacementVoxel` (adjacent air cell):
  - **Slots [1-5]: Fortification Construction:** Places solid rock blocks (`RockLimestone`, `RockSandstone`, `RockGranite`, `RockBasalt`).
  - **Slot [6]: Carpentry Timber Construction:** Places `WoodOak` timber blocks.
  - **Slot [7]: Subterranean Agriculture:** Plants `FloraPlumpHelmet` spores. Verifies floor substrate beneath (`wy - 1`): requires `MudSiltDepth >= LightDust` or native Soil (`MaterialCategory.Soil`). If floor is bare dry rock, planting is rejected with HUD feedback.
  - **Slot [8]: Agricultural Soil:** Places fertile `SoilLoam` blocks for subterranean terracing.
- **Continuous 8-Slot Hotbar:** Controlled via keys `[1]` through `[8]`.
- **Metallurgy & Tool Maintenance:**
  - `[R]` Hone Edge with Whetstone: Restores sharpness ratio ($S = S_0$) with $-0.05\%$ abrasive grinding mass loss.
  - `[F]` Anvil Reforge: Consumes 1 Dwarf Fortress refined metal ingot to re-smelt and restore tool head back to $100\%$ pristine mass.

### Hero Kinematics & Discrete 60Hz Physics:
The Hero controller links directly to pure C# [`AabbVoxelCollider.cs`](../../src/Chimera.Core/Physics/AabbVoxelCollider.cs):
1. **Swept Collision Integration:** Sub-tick displacements are swept per axis (Y $\to$ X $\to$ Z), completely eliminating tunneling.
2. **Canonical Minecraft Java Bounding Box:** Width $0.58\text{ m}$ (half-extents $0.29\text{ m}$), Height $1.55\text{ m}$ (half-extents $0.775\text{ m}$), Eye Height $1.38\text{ m}$.
3. **Discrete 1-Block Auto-Step-Up:** When horizontal movement hits a 1-block solid ledge with sufficient headroom, the collider elevates the kinematic body by 1.0 block and advances it onto the step top.
4. **Live Tactical HUD Telemetry:** `MainWorld.cs` renders real-time position, velocity, sprint status, and ground contact state directly on the HUD banner.

---

## 5. Tactical Alert Banners & Procedural Audio Feedback

`MainWorld.cs` translates environmental cycle thresholds into visual banners and real-time audio:
- **Tactical Alert Banner:** Top-center emergency status display reflecting `RainHazardPhase` transitions:
  - *PrecycleTremor:* Amber warning with tremor intensity percentage (`⚠ TACTICAL WARNING: PRECYCLE SEISMIC TREMORS DETECTED`).
  - *WaterAccumulation:* Orange alert with countdown to bunker sealing (`🌧 CRITICAL ALERT: WATER ACCUMULATION & FLOOD DETECTED`).
  - *LethalDownpour:* Flashing crimson banner (`☠ DILUVIAN EMERGENCY: LETHAL DOWNPOUR ACTIVE (>15,000 N CRUSH)`).
  - *ShelterHibernation:* Cyan safe indicator (`🛡 HIBERNATION ACTIVE: CREATURES SAFE IN BUNKER ALPHA`).

---

## 6. Procedural Contact Combat & Dynamic Dismemberment

The contact combat presentation architecture bridges Dwarf Fortress anatomical wound physics (`DfAnatomicalDamageEvaluator`) and RimWorld dismemberment directly into Godot 4.7.2 presentation:

### 1. Analytical Two-Bone & FABRIK Inverse Kinematics (`ProceduralContactIkSolver.cs`)
- **Analytical 2-Bone IK:** Drives attacker arm bones (shoulder $\to$ elbow $\to$ hand) to defender anatomical sockets using the Law of Cosines with pole-vector orientation. Clamps reach cleanly at $L_1 + L_2 - \epsilon$.
- **Cranial & Mandibular Bite Aiming:** Dynamically steers attacker skull pitch/yaw within physiological neck limits ($\pm 45^\circ$ pitch, $\pm 65^\circ$ yaw) to face defender sockets (e.g. `"LeftEar"`, `"Throat"`). Mandibular jaw bone articulates through an opening/closing gape trajectory $[0.0 \to 1.0]$.
- **Anatomical Socket Registry:** `HumanoidVoxelRigNode.GetSocket("LeftEar")` queries global coordinates for standard anatomical targets (`Head`, `Jaw`, `LeftEar`, `RightEar`, `Throat`, `Torso`, `Heart`, `LeftShoulder`, `RightShoulder`, `LeftHand`, `RightHand`, `LeftFoot`, `RightFoot`).

### 2. Dynamic Unparenting & Swept AABB Rigid Body (`SeveredVoxelLimbNode.cs`)
- When `DfWoundOutcome.SeveredLimb` triggers in simulation, `WorldRenderSnapshot` emits an unmanaged `SeveredLimbRenderEvent`.
- `HumanoidVoxelRigNode.TrySeverLimb` detaches/hides the severed sub-box (`LeftArm`, `RightArm`, `LeftLeg`, `RightLeg`, or `Head`) and attaches an amputation stump cap.
- `SeveredVoxelLimbNode` instantiates as an independent flying rigid body:
  - Inherits strike momentum ($\vec{v} + \Delta\vec{v}_{\text{impact}}$) and tumbling angular velocity ($\vec{\omega}$).
  - Simulates 60Hz swept AABB terrain collision against `VoxelWorld`: gravity ($28\text{ m/s}^2$), coefficient of restitution ($0.32$), and surface friction ($0.75$), settling as persistent battlefield gore.

### 3. Severed Tissue Cap Shader (`severed_tissue_cap.gdshader`)
- Procedural GLSL concentric cross-section shader representing the 4 Dwarf Fortress tissue layers:
  - **Bone Core & Marrow ($r < 0.25$):** Ivory cortical bone with porous hemorrhagic marrow center ($r < 0.10$).
  - **Skeletal Muscle Mantle ($0.25 \le r < 0.72$):** Dark arterial crimson with fibrous striations and glistening wet specular highlight ($0.85$).
  - **Subcutaneous Adipose Fat ($0.72 \le r < 0.86$):** Pale yellowish adipose perimeter.
  - **Epidermal Skin Cuff ($r \ge 0.86$):** Dermal margin matching pawn base color.
  - **Arterial Hemorrhage:** Dynamic pulsating systolic bleed uniform (`u_bleed_intensity`, `u_pulse_frequency`).

- **Procedural Seismic Audio Generator (`AudioStreamGenerator`):** Synthesizes low-frequency rumble (30-60 Hz modulated brownian noise) scaled to `TremorIntensity` and kinetic crush force without external audio asset dependencies, executing safely in headless mode.
