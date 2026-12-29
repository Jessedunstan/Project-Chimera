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

## 2.1 Infinite Minecraft-Scale Streaming & Seed Worldgen

Project Chimera implements a dynamic, infinite voxel space powered by continuous streaming:
- **`WorldConfig.cs`:** Pure C# immutable configuration encapsulating 64-bit integer seeds, alphanumeric string seed hashing (SHA-256 $\to$ uint64), active chunk render distances ($r = 4..14$), cavern void multipliers, and water horizon elevations.
- **`VoxelChunkStreamer.cs`:** High-performance chunk loading/unloading manager. Tracks player position $(cx, cz)$ and maintains dynamic loading rings sorted nearest-first. Chunks exceeding `UnloadDistanceChunks` are gracefully retired from memory to prevent heap cliffs.
- **Dynamic Chunk Recycling:** `VoxelWorldPresentation.UnloadChunkMesh(coord)` frees and removes distant Godot scene tree nodes while `ApplyChunkMesh` rate-limits new GPU ArrayMesh uploads to guarantee consistent 60 Hz frame rates.
- **Main Menu System (`MainMenu.tscn` / `MainMenu.cs`):** Full-screen startup UI with seed text input, `🎲 Randomize` cryptographic seed generation, render distance sliders, and seamless world launching via `GameManager`.
- **In-Game Pause Overlay (`Esc` Key):** Interactive pause menu reporting live seed telemetry, active streamed chunk count, and instant return to the main menu.

---

## 3. Custom Multi-Spectrum Shader (`voxel_terrain.gdshader`)

Terrain rendering utilizes a custom GLSL spatial shader that responds dynamically to continuous simulation sliders while enforcing strict physical rasterization:

### Hardware Rasterization & Optical Invariants:
1. **Mandatory Backface Culling (`cull_back`):**
   - Greedy-meshed voxel chunks are hollow boundary shells containing triangles only at air-solid boundaries.
   - Disabling backface culling (`cull_disabled`) causes hardware rasterizers to render interior back-facing polygons through open shafts or cutaways, producing the "inverted inside-out terrain" defect (Incident #014).
   - `render_mode` strictly enforces `blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx`.
   - Fragment normals use true outward view normals (`NORMAL = view_normal;`). Normal inversion hacks (`NORMAL = FRONT_FACING ? ... : -...`) on solid geometry are prohibited.
2. **Strict Counter-Clockwise (CCW) Winding Order:**
   - All greedy quads must emit vertices in counter-clockwise order relative to the outward normal: $(\vec{v}_1 - \vec{v}_0) \times (\vec{v}_2 - \vec{v}_0) \cdot \vec{n}_{\text{assigned}} > 0$.
   - Verified by `VoxelEngineTests.GreedyMesher_AllFaces_HaveConsistentCounterClockwiseWindingOrder`.
3. **Thermal Radiance:** Evaluates local voxel temperature ($K$) to render Planckian blackbody incandescence.
4. **Bioluminescence:** Directly samples entity emission intensity uniforms $[0.0, 1.0]$.
5. **Chromatic Adaptation:** Blends creature and foliage color towards ambient background voxels.
6. **Wetness & Flood Specularity:** Reflectivity and roughness uniforms scale with Rain Hazard Cycle flood depth.

---

## 2.1a Block Face Looks (`VoxelSurfaceLookTable`, sliders 1110 - 1116)
Greedy (block) faces carry a look code in `UV2.y` above 256: the material id, plus 512 when the voxel has the architectural or player-built flag. `VoxelWorldPresentation` uploads the Core table `VoxelSurfaceLookTable` once as a 1024 x 3 data texture (`u_surface_looks`: shadow tone + kind, mid tone, light tone). The shader draws the face by kind, not by a guess from the vertex colour:
- **Foliage** (no glow): micro-voxel leaf cells in three ramp tones, dark gaps, light top faces, shadowed bottom faces. Surface trees use `FloraNeedleLeaves` (spruce, birch, acacia, mangrove, willow: cool blue-green) and `FloraLeaves` (broad leaves: warm green) as leaves (`ProceduralTreeGrowthEngine.GetLeafMaterial`); cave flora (spore cap, plump helmet, fungus) keeps its own colours everywhere.
- **Bark** (natural wood): vertical furrows per micro-voxel column, growth rings on cut faces. Each species has its own ramp.
- **Masonry / Timber / Metal** (built stone, wood, metal): a tone for each block or plank from a position hash, soft edges (`VoxelLookEdgeDarkening`, `VoxelLookEdgeWidth`). This replaces the old dark 1 m grout grid on these faces.
- **Snow / Ice / Rock** (natural blocks): soft drifts, fracture lines, micro-voxel tone grain. Rock undersides (the keel of a sky island) are dark with hanging drip tips; rock sides have seep streaks.
- **Cloth** (built vine, the island sail): woven threads, soft folds between stitched 2 m panel seams, a darker hem on the thin side. The sail stays one voxel thick (Law IV); the hem and folds make it read as cloth.
- **Ore / gem**: only these kinds get the crystal and vein effects. Before, snow and Shattered Spire stone passed the RGB "opal" test and showed stripes and moire.
Every ramp has 3:1 contrast and a hue shift (`VoxelSurfaceLookTests`). Patterns use the world grid on static chunks and the body grid on moving bodies (falling tree, sailing island). Proof: `--capture-visual-audit-proof` -> `TESTS/proofs/61_visual_audit/`.

---

## 2.2 Tactile Voxel Shaders & 3D Placement Preview Cursor
To eliminate flat plastic surfaces and clarify discrete block boundaries:
- **1x1 Block Outer Grout Lines:** Procedural grout seams (`smoothstep(0.0, 0.045, min_edge)`) delineate individual $1\times 1$ voxel faces even across large greedy-meshed planes.
- **Tactile Chamfer Bevels:** Directional edge shading (`smoothstep(0.045, 0.16, min_edge)`) gives flat block faces authentic 3D depth and shadows.
- **Running Bond Brick Masonry:** Vertical stone and fortification walls feature a $2:1$ running bond brick mortar pattern with staggered rows (`mod(row, 2.0) * 0.5`).
- **Surface Micro-Grain:** Procedural noise eliminates flat artificial coloring.
- **3D Glowing Placement Preview Box:** `MainWorld.cs` renders a $1.02\text{ m}$ translucent cyan wireframe cube snapping dynamically to `hit.PlacementVoxel`, providing instant visual confirmation before right-clicking to place blocks.

---

## 3.1 Translucent Fluid & Molten Magma Shaders (`voxel_fluid.gdshader`)

Subterranean fluid rendering separates solid opaque rock from permeable liquids via **Dual-Surface Greedy Meshing**:
- **Greedy Dual-Buffer Mesher:** `GreedyVoxelMesher` partitions greedy quads into two buffers inside `ChunkMeshData`:
  - `AddQuad`: Opaque solid rock, soil, and ores attached to `MeshInstance3D` with trimesh physics collision.
  - `AddFluidQuad`: Permeable liquids (`LiquidWater`, `LiquidMagma`) attached to `FluidMeshInstance` with zero collision obstruction, allowing colonists and creatures to swim, wade, and navigate.
- **Physical Fractional Fluid Heights (1/7 to 7/7) & Continuous Corner Sloping:**
  - Standard voxel engines render all fluid voxels as full $1.0\text{ m}$ cubes, turning thin water films on dams or spillways into massive gelatinous blocks.
  - `GreedyVoxelMesher.cs` calculates the top quad elevation based on discrete cellular fluid depth: $\text{topY} = \text{cellY} + (\text{rawDepth} / 7.0\text{f})$.
  - Continuous corner vertex elevation smoothing (`GetFluidCornerElevation`) evaluates adjacent fluid cells across horizontal neighbors, smoothly sloping the fluid surface across different depths and completely eliminating vertical seams.
  - Vertical side quads (North, South, East, West) extend only from $\text{topY}$ down to the cell floor, rendering authentic partial-height liquid layers from $14\text{ cm}$ films to $1.0\text{ m}$ deep pools.
- **Physical Depth-Fade Absorption:** Using Godot 4 `hint_depth_texture` and `INV_PROJECTION_MATRIX`, linear depth difference ($\Delta z = z_{\text{linear}} - z_{\text{surface}}$) is calculated per fragment. Applies the **Beer-Lambert exponential absorption law** ($A = 1 - e^{-\Delta z / d_{\text{absorb}}}$), smoothly deepening water coloration from shallow azure to abyssal cyan/indigo and eliminating hard polygon intersection clipping along cavern rock walls via soft shore fading.
- **Refractive Flow Distortion:** Uses dual-direction sinusoidal wave derivatives coupled with `hint_screen_texture` and perturbed normal mapping. Underwater rock surfaces refract dynamically with traveling ripples, while upward water surfaces exhibit animated specular gleam and Fresnel edge reflections.
- **Molten Magma Dynamics:** Viscous convective flow simulation featuring procedural semi-solid cooling crust plate drift, fiery fissure heat veins, and pulsating incandescent core emission ($T \sim 1450\text{ K}$, $2.8\times$ emission boost).
- **Z-Slice Cutaway Synchronization:** `VoxelWorldPresentation.SetSliceY(sliceY)` and `SetCutawayFocus` synchronize GPU discard planes and Bayer-dithered cutaway cones across both terrain and fluid shaders simultaneously.

---

## 4. Camera & Input Controller (`CameraController.cs`)

Provides dual operational perspectives powered by the **Authoritative Simulation Bridge**:
- **Dwarf Fortress Commander / RTS Mode:** Top-down angled perspective with WASD panning, mouse-wheel elevation zoom, and middle-mouse orbit rotation. In commander mode, the Hero kinematic body continues stepping with idle gravity inputs to ensure it rests realistically on voxel terrain.
- **Hero Mode (First/Third-Person):** Locked to player pawn with mouse freelook, WASD walking ($4.6\text{ m/s}$), Shift sprinting ($6.2\text{ m/s}$), discrete gravity ($28.0\text{ m/s}^2$), jumping ($8.65\text{ m/s}$ reaching $\sim 1.26\text{–}1.33$ blocks apex), swept AABB physics, and Minecraft-style 1-block auto-step-up. In first-person mode, the hero avatar mesh is automatically hidden to avoid view occlusion, and camera eye level is locked at $1.38\text{ m}$ above feet.
- **Hero-Mode Z-Slice Isolation Contract:** GPU Z-level slicing (`u_slice_y`) applies strictly to tactical `CommanderOrbit` mode. When transitioning to `HeroFirstPerson` or `HeroThirdPerson`, `MainWorld.cs` forces `u_slice_y = 256.0f` (full sky ceiling), completely preventing cutaway planes from slicing open terrain roofs, mountain tops, or cavern ceilings around the player during first-person exploration. Tactical elevation slicing resumes only when returning to Commander mode.

### Simulation-Authoritative Input Streaming Architecture:
1. **Presentation Captures Intent:** `CameraController.GetHeroInputIntent()` packages WASD direction, `Space` jump, and `Shift` sprint into an unmanaged, pure C# `KinematicInput` struct.
2. **Worker Thread 60Hz Step:** The simulation worker loop in `MainWorld.cs` advances `AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in _heroInput)` on the background thread.
3. **Atomic Snapshot Publishing:** Authoritative `HeroKinematicState` is bundled into `WorldRenderSnapshot` and published via `DoubleBufferedSnapshot`.
4. **Presentation Interpolation:** Godot's `_Process()` reads the front snapshot and aligns `Camera3D` and `HeroAvatar` smoothly with zero thread contention and zero simulation desync.
5. **Zero Fake Viewmodels:** Hardcoded placeholder viewmodels are purged; tool meshes appear only when an authentic crafted tool is held in Core inventory.

### Mining, Block Placement & Subterranean Crop Agriculture:
- **Left Mouse Click:** Raycasts via 3D DDA (`VoxelRaycast`), evaluates physical strike using `UniversalKineticStriker` with the active striker geometry, marks chunk dirty, and enqueues edit for simulation worker thread execution.
- **Right Mouse Click:** Raycasts via 3D DDA to identify `PlacementVoxel` (adjacent air cell) and validates target geometry via `VoxelPlacementRules` (`ValidateTarget` ensuring face-adjacent unoccupied air and `CellOverlapsBody` preventing block placement inside the hero's 3D bounding box):
  - **Slots [1-5]: Fortification Construction:** Places solid rock blocks (`RockLimestone`, `RockSandstone`, `RockGranite`, `RockBasalt`).
  - **Slot [6]: Carpentry Timber Construction:** Places `WoodOak` timber blocks.
  - **Slot [7]: Subterranean Agriculture:** Plants bioluminescent `FloraPlumpHelmet` spores (`bioluminescence: 80`) and registers flora growth on the simulation worker thread (`FloraOffset = (-64, -64, -64)`). Verifies floor substrate beneath (`wy - 1`): requires `MudSiltDepth >= LightDust` or native Soil (`MaterialCategory.Soil`). If floor is bare dry rock, planting is rejected with HUD feedback.
  - **Slot [8]: Agricultural Soil:** Places fertile `SoilLoam` blocks for subterranean terracing.
- **Subterranean Cavern Carving (`CavernRegionCarver`) & Hydrology Breach Coupling (`SubterraneanHydrologyCoupler`):** `MainWorld.GenerateInitialWorld` generates the solid surface geological mantle across chunks `Y: 0..6`, then invokes `CavernRegionCarver.CarveRegion` across `Y: -4..4` to carve Cavern Layer 1 (Spore Forest, world $Y = -9..11$) and Cavern Layer 2 (Sunken Sea with `LiquidWater` basins, world $Y = -39..-14$) beneath the surface at natural geothermal temperatures ($\le 318\text{ K}$). Dynamic chunk streaming (`VoxelChunkStreamer`) executes on the 60 Hz simulation worker thread (with `_retiredChunkMeshes` drained on the Godot main thread and `_chunkSyncLock` guarding `VoxelWorld._chunks`), and `VoxelWorld.GenerateSingleChunk` uses `CavernRegionCarver.CarveChunk` for `coord.Y <= 0` to maintain seamless cavern parity. `SubterraneanHydrologyCoupler` seeds `DfSubterraneanHydrologyEngine` ($64 \times 64 \times 64$ at offset $(-32, -48, -32)$) from `VoxelWorld`; mining a Sunken Sea retaining wall triggers `NotifyVoxelMined` and 10 Hz pressurized 0–7 flood propagation (`SynchronizeToVoxelWorld` with $16\times$ run-length chunk caching), while right-clicking stone blocks into flooded cells via `VoxelWorld.PlaceOrSealVoxel` and `NotifySolidVoxelPlaced` displaces fluid and seals the breach. Commander Z-level slice controls (`PageUp`/`PageDown` and `Ctrl+MouseWheel`) reach down to $Y = -64$.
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
  - *PrecycleTremor:* Amber warning with tremor intensity percentage (`⚠ TACTICAL WARNING: PRECYCLE EARTH-TREMOR DETECTED`).
  - *WaterAccumulation:* Orange alert with countdown to vault sealing (`🌧 CRITICAL ALERT: WATER ACCUMULATION & FLOOD DETECTED`).
  - *LethalDownpour:* Flashing crimson banner (`☠ DELUGE EMERGENCY: LETHAL DOWNPOUR ACTIVE (>15,000 N CRUSH)`).
  - *ShelterHibernation:* Cyan safe indicator (`🛡 HIBERNATION ACTIVE: CREATURES SAFE IN STONE VAULT ALPHA`).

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

---

## 7. Dynamic Chunk Mesh Recycling & Main Menu World Creator

### 1. `VoxelChunkNode` Presentation Mesh Pooling
To avoid costly scene-tree churn and garbage collection allocations when navigating infinite landscapes:
- [`VoxelWorldPresentation`](../../src/Chimera.Presentation.Godot/Scripts/Voxel/VoxelWorldPresentation.cs) maintains a recycling queue of idle `VoxelChunkNode` instances (`_recycledNodes`).
- When chunks exit the unload distance boundary, `UnloadChunkMesh` clears the mesh arrays, resets collision shapes, hides the node, and enqueues it to the pool instead of invoking `QueueFree()`.
- Newly generated chunks reuse pooled nodes, dramatically smoothing frame rates and eliminating memory spikes during high-speed camera traversal.

### 2. Main Menu World Creator (`MainMenu.tscn` / `MainMenu.cs`)
- Alphanumeric seed input supporting arbitrary string seeds, numeric seeds, or names.
- Cryptographic 🎲 Randomize button generating high-entropy seeds.
- Interactive parameter sliders for Render Distance (4 to 12 chunks), Subterranean Cavern Scale (0.5x to 2.0x), and Water Horizon Elevation (30m to 70m).
- Real-time 64-bit SHA-256 seed telemetry label (`0x...`).
- Seamless world launch transition via [`GameManager.LaunchWorld`](../../src/Chimera.Presentation.Godot/Scripts/Game/GameManager.cs).

### 3. In-Game Esc Pause Menu & Telemetry
- Pressing `[Esc]` toggles the modal pause overlay and restores the visible mouse cursor for menu navigation.
- Live telemetry displays current World Seed, active Render Distance, live active streamed chunk count, and presentation mesh recycling metrics.
- "▶ Resume Simulation" restores camera capture; "🏠 Return to Main Menu" cleanly terminates background simulation worker threads and transitions back to `MainMenu.tscn`.
