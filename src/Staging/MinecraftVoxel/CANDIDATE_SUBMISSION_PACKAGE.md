# Candidate Submission Package: Minecraft-Style Progressive Block Damage & Cracking Overlay (`MinecraftVoxel`)

**Originating Workstream:** Reverse Engineering Analyst (REA) & Minecraft Voxel Specialist  
**Target Destination:**
- `src/Chimera.Core/Presentation/VoxelMiningDamageContracts.cs`
- `src/Chimera.Presentation.Godot/Shaders/voxel_damage_crack.gdshader`
- `src/Chimera.Presentation.Godot/Scripts/Voxel/MiningOverlayNode3D.cs`
**Status:** Ready for `PRINCIPLE SKINNER` (`chimera-core-integrator`) / `Stream 1: Mainline` Integration  
**Diversion Reason (`AGENTS.md §16.1`):** Pre-flight concurrency audit detected active uncommitted modifications in `MainWorld.cs`, `PawnJobDriver3D.cs`, `ArchitectDesignationOrder.cs`, and `ArchitectMenu.cs` owned by `Stream1-Mainline-ArchitectJobs` (Phase 8.9 Autonomous Colonist Architect Designations). Staged cleanly to prevent cross-chat file collisions.

---

## 1. Architectural Overview & Mathematical Verification

1. **Core Simulation Contract (`VoxelMiningDamageContracts.cs`):**
   - `VoxelMiningOverlayState`: Unmanaged blittable `[StructLayout(LayoutKind.Sequential, Pack = 4)]` struct carrying `(TargetX, TargetY, TargetZ)`, `ExcavationProgress` ($0.0 \to 1.0$), `ResidualStrain6Bit` ($0..63$), `TargetMaterial`, `StrikeResult`, `AppliedShearStressKpa`, `AcousticSpeedMs`, `HitNormal`, and `StrikeSequenceNumber` across `DoubleBufferedSnapshot<WorldRenderSnapshot>`.
   - `VoxelMiningCrackMath.CalculateDamageStage(float excavationProgress)`:
     $$\text{u\_damage\_stage} = \text{clamp}(\lfloor \text{ExcavationProgress} \times 10.0 \rfloor, 0, 9)$$
   - `VoxelMiningCrackMath.CalculateAcousticSpeedMs(in RawMaterialProperties props)`:
     $$c = \sqrt{\frac{E}{\rho}} \in [400\text{ m/s}, 7500\text{ m/s}]$$
   - `VoxelMiningCrackMath.CalculateStrikePitchMultiplier(float acousticSpeedMs)`:
     $$\text{PitchScale} = \text{clamp}\left(\sqrt{\frac{c}{4000\text{ m/s}}}, 0.55, 1.85\right)$$

2. **Godot 4 Spatial Crack Shader (`voxel_damage_crack.gdshader`):**
   - Renders on a $1.006\text{ m}$ overlay cube (`MiningOverlayNode3D`) snapped to `(TargetX + 0.5, TargetY + 0.5, TargetZ + 0.5)`.
   - Quantizes UVs to a $16 \times 16$ texel grid matching canonical Minecraft block resolution.
   - Propagates Voronoi fracture networks radially outward from the block face center as `u_damage_stage` advances from `0` (center hairline micro-fissure) to `9` (full-block structural web fracture), while respecting `u_slice_y` GPU Z-level slicing.
   - Also supports optional 10-frame horizontal strip texture sampling (`u_use_texture_atlas` / `u_crack_atlas`).

3. **Tactile Audio & Paletted Particle Feedback (`MiningOverlayNode3D.cs`):**
   - Synthesizes impact transients via `AudioStreamGenerator` (22,050 Hz) with inharmonic bar/rock overtones ($1.0 f_0 + 2.756 f_0$) pitched dynamically by $c = \sqrt{E / \rho}$ and zero-starvation silence frames.
   - Emits 3D rock-chip bursts via `GpuParticles3D` colored by `VoxelColorPalette.GetBaseColor(state.TargetMaterial)` along the hit surface normal.

---

## 2. Mainline Wiring Steps (3-Point Integration into `WorldRenderSnapshot.cs` & `MainWorld.cs`)

1. Copy `VoxelMiningDamageContracts.cs` $\to$ `src/Chimera.Core/Presentation/VoxelMiningDamageContracts.cs` and add `public VoxelMiningOverlayState MiningOverlay { get; }` to `WorldRenderSnapshot`.
2. Copy `voxel_damage_crack.gdshader` $\to$ `src/Chimera.Presentation.Godot/Shaders/voxel_damage_crack.gdshader` and `MiningOverlayNode3D.cs` $\to$ `src/Chimera.Presentation.Godot/Scripts/Voxel/MiningOverlayNode3D.cs`.
3. In `MainWorld.cs`:
   - Instantiate `_miningOverlay = new MiningOverlayNode3D { Name = "MiningOverlayNode3D" }; AddChild(_miningOverlay);` in `_Ready()`.
   - When `_voxelWorld.MineVoxelWithStriker(...)` executes in the 60 Hz worker loop (or when the colonist executes `PawnJobKind.MineVoxel`), populate `_latestMiningOverlayState` with `outcome.ExcavationProgress`, `outcome.ResidualStrain6Bit`, `minedMaterial`, `outcome.StrikeType`, and `VoxelMiningCrackMath.CalculateAcousticSpeedMs(minedMaterial)`.
   - In `_Process(double delta)`, call `_miningOverlay.UpdateFromSnapshot(snapshot.MiningOverlay, delta);` and sync `_miningOverlay.SetSliceY(_currentSliceY);`.
