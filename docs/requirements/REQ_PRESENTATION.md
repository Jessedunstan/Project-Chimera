# Requirement Sheet: 08 — Presentation, Shaders, Audio & Controls (`REQ_PRESENTATION`)

> **Domain:** `Chimera.Presentation.Godot`
> **Governing Laws:** Tenet I (Snapshot Boundary), Law IV (CW Winding & `cull_back`), Law VIII (Immutable Controls), Law XII (Seed Sovereignty)

---

## Checklist

- [x] **[REQ-PRES-01] Lock-Free Snapshot Boundary:** `Chimera.Presentation.Godot` consumes simulation state exclusively through `DoubleBufferedSnapshot<T>` without mutating `Chimera.Core` directly from render frames.
- [x] **[REQ-PRES-02] Voxel Optical Integrity (`cull_back` & CW Winding):** Solid terrain shaders enforce `cull_back`, `depth_draw_opaque`, Godot CW front-face winding, and `VoxelSliceCapRenderer` solid cut caps.
- [x] **[REQ-PRES-03] Immutable Controls & Camera Modes:** WASD, Space, Shift, Ctrl, LMB, RMB, 1–9, `[V]`/`[F5]` (Hero↔Commander), `[P]` (Pause), and `[T]`/`[/]` (Command Chat) remain intact.
- [x] **[REQ-PRES-04] Godot Audio Playback from Core Acoustic Physics:** Sound and audio playback live in `Chimera.Presentation.Godot` driven by Core acoustic/event snapshots (never inside `Chimera.Core`).
- [x] **[REQ-PRES-05] Single Test Seed Sovereignty (`3249654f4f44954`):** All features verify inside `TEST SEED 3249654f4f44954` with zero Design Lab remnants.
- [x] **[REQ-PRES-06] Non-Interrupting Hero 3rd-Person SimBot Observer Follow:** Allow following the active SimBot in Hero 3rd-person camera mode on load/command without interrupting or overriding autonomous bot control (`7d53368b:106`).
- [x] **[REQ-PRES-07] Multi-State 1-Texture Light-Glyphs & Ground-Projected Parallax Grass:** Pack Dormant / Mana-Pulse / Corrupted states + height-parallax mask into 1 texture evaluated in `.gdshader` (14-shell parallax grass & 3-state Dwarven runes, `0` grass polygons; reference `scratch/wave-compute/web/app.js` Mode 5).
- [x] **[REQ-PRES-08] Waterfall Caustics, Underwater Light Shafts & Mist Light-Glyphs:** Project analytical Fourier/wave caustics and volumetric underwater/waterfall light shafts onto submerged cave floors and waterfall mist at minimal GPU cost.
- [x] **[REQ-PRES-09] Sphere-Triangulation Distance Lattice & Forward Cone Splatting:** Pure-C# `Chimera.Core` player-centered emitter/cluster distance lattice (`0B` steady-state GC) computing exact camera-to-emitter distances and far-to-near sort order + frustum culling + distance-scaled splat resolution.
- [ ] **[REQ-PRES-10] Predictive Sun & Bioluminescent Mushroom Pulse Splat Lattice:** Static surface splat overlays encoding direct light color, diffraction, and `sin(ωt)` pulse beat phase updated locally around moving players/geometry.
- [ ] **[REQ-PRES-11] Image-to-Gaussian-Splat / Light-Glyph Asset Pipeline & Chimera Forge Fallback:** Multi-view image/AI-view synthesis → local Gaussian-Splat / Light-Glyph conversion (`0` high-poly mesh tris) paired with mandatory `AabbVoxelCollider` / `MaterialId` / interaction metadata (`Law IX`) and Chimera Forge micro-voxel fallback up close.
- [x] **[REQ-PRES-12] Spectral & Volumetric Wave Compute Pipeline:** `SpectralOceanField` and `VolumetricAcousticWaveEngine` (`Chimera.Core`) drive `ocean_waves.gdshaderinc`, `ocean_waves.gdshader`, and `TestSeedOceanWavesSite.cs` with xUnit coverage (`SpectralOceanWaveTests`, `AcousticWaveSimulationTests`).
- [x] **[REQ-PRES-13] Waterfall Caustics, Underwater Light Shafts & Beer-Lambert Extinction:** `MainWorld.RadialHollowEarth.Waterfalls.cs` (`wfCaustic`), `underwater_abyss_overlay.gdshader` (`caustic_cell` & Beer-Lambert extinction), and `voxel_fluid.gdshader` render animated waterfall caustics and underwater light attenuation.
- [x] **[REQ-PRES-14] Sphere-Triangulation Distance Lattice (`FarLod`):** `MainWorld.RadialHollowEarth.FarLod.cs` (6-face Cube-to-Sphere Multi-LOD Quadtree) and `radial_far_lod.gdshader` render distant Hollow Earth terrain out to 10+ km with bounded memory (`LongExplorationBoundedMemoryTests`).

> **Light-Glyph Backlog Mapping (`LG-01`–`LG-06`, see `docs/PROJECT_GOALS_AND_TODO.md` §0.15):** `LG-01` & `LG-02` → `REQ-PRES-07` | `LG-03` → `REQ_ECOLOGY.md` `REQ-ECO-06` | `LG-04` → `REQ-PRES-11` | `LG-05` → `REQ-PRES-10` | `LG-06` (caustics, forward cone splatting, mining cracks, footprints/embers) → `REQ-PRES-08`, `REQ-PRES-09`, `REQ-PRES-12`, `REQ-PRES-13`, `REQ-PRES-14`.
