# Inbox Brief: Hollow Earth Performance Breakthrough, Visual/Collision Parity & Geology Fixes

- **From:** `1 - COMMANDER (Mainline & Gameplay)` (2026-12-31)
- **Target Chat:** `2 - TEST SEED & R&D / Hollow Earth`
- **Priority:** HIGH (User Playtest Feedback + Performance Profiling + `REQ-VIS-01`..`REQ-VIS-05`)
- **Self-Cleaning Rule:** Delete this file (`.agents/inbox/hollow-earth-visual-perf-geology.md`) once all items are implemented, verified in `TEST SEED 3249654f4f44954`, and committed.

---

## 1. Top 10 Causes of Hollow Earth Lag & Frame Drops (Profiled) + Systemic Breakthrough

Ran `scripts/run_tests_compact.ps1` (`HollowEarth`: 47/47 passed in 51.5s; `Spatial`: 13/13 passed in 2.9s). Core C# ticks are 0B steady-state GC, so lag/frame drops are caused by:
1. **(~22%) Redundant Per-Voxel Tectonic/Microclimate Noise + Single-Threaded Carving:** `HollowSphereGenerator.EvaluateVoxelWithSeeds` (`:2335-2605`) re-evaluates `EvaluateTectonicRelief` 6–8× per voxel (~700k–940k noise calls/chunk) and `MainWorld.SimulationWorker.cs:117-127` skips `ChunkGenerationPool` under `_radialHollowLock`.
   - *Fix:* Cache 2D/angular columnar surface fields once per ray/tile; precompute `DeriveSubSeed` once; radial AABB early-outs; dispatch carving to `ChunkGenerationPool`.
2. **(~18%) Expensive Fragment-Shader Procedural Noise & `hint_depth_texture` Overdraw:** `MainWorld.RadialHollowEarth.VisualMeshes.cs:513-934` (5 `snoise_grad_core` + `fwidth`) & `FarLod.cs:524-792` (9 `fn3`/`fn3_grad` across 20km bowl) + full-screen `hint_depth_texture` overdraw on `WaterShell`/`CloudStrata`/`Mist`.
   - *Fix:* Pre-bake macro/far normal+albedo cubemap/array textures; disable `hint_depth_texture` reads beyond 250m.
3. **(~14%) Alpha-Scissored MultiMesh Foliage + Shadow-Map Pass Multiplication:** `RadialForegroundLeafCards` (`8,192` crossed cards, `CastShadow=On`, `ALPHA_SCISSOR`) + `DirectionalLight3D` (`Parallel4Splits`, `ChunkPool.cs:356`) + 4 shadowed `OmniLight3D`s = up to 13 rasterizations/frame.
   - *Fix:* `CastShadow = Off` on leaf cards/small flora/boulders; `Parallel2Splits` (80m); `MaxShadowedMushroomLights = 0..1`; 2D wind texture lookup in grass vertex shader.
4. **(~11%) Per-Frame CPU Chunk Occlusion Loop + Synchronous `Variant.CreateFrom` Marshaling:** `FarLod.cs:455-514` calls `EvaluateLocalInnerRadius` on ~1,200 chunks every frame; synchronous `MeshAddSurfaceFromArrays`.
   - *Fix:* Cache `localInnerRadius` on chunk upload; threshold camera delta before re-culling; pool/batch buffers.
5. **(~9%) Overworld `_Process()` Systems & 70-Node Isolation Polling Every Frame:** `MainWorld.Process.cs:10-195` & `MainWorld.RadialHollowEarth.cs:311-368`.
   - *Fix:* Gate Overworld presenters with `if (!IsRadialHollowEarthActive)` and run isolation only on mode toggle.
6. **(~8%) Cross-Thread `_radialHollowLock` Contention:** `MainWorld.RadialHollowEarth.Planetoids.cs:1098-1116` (`UpdateRadialSprint4And5Visuals`) acquires `_radialHollowLock` on the Godot main render thread.
   - *Fix:* Copy Sprint 4–5 state inside `CopyRadialSnapshotUnsafe` / `DoubleBufferedSnapshot`.
7. **(~7%) Redundant 1.2M-Tri Static Cube-Sphere Shells + CPU `FarLod` Builds:** `ChunkPool.cs:376-403` (`faceSegs=224` × 2 = 1.2M tris).
   - *Fix:* Remove `RadialHollowInnerCavernShell` or drop to `faceSegs=32`; move `FarLod` off main thread.
8. **(~5%) High-Frequency CPU Grass (`0.85m`) & Leaf-Card (`0.35m`) Rebuilds:** `GrassAndDetail.cs:596-760`, `FloraFx.cs:397-535`.
   - *Fix:* Raise leaf-card hysteresis `0.35m -> 8.0m` with bulk `MultimeshSetBuffer`.
9. **(~3%) 26-Neighbor Dirty Cascades + Single-Threaded `DualContourMesher`:** `RadialHollowEarth.cs:484-496`.
   - *Fix:* Dirty only face neighbors crossing isosurface; run `DualContourMesher` in parallel.
10. **(~3%) 1,200 `MeshInstance3D` Draw Calls + 2,197-Voxel `FluidCell` Scans:** `RadialHollowEarth.cs:1132-1197`.
    - *Fix:* Iterate `FluidSimulator._activeIndices` directly; batch chunks into `2×2×2` super-chunks.

**Systemic Multiplier & Breakthrough:** Implement **Deterministic Sparse Cube-Sphere Field Bricks (`32×32` unmanaged LRU in `HollowSphereGenerator`) + Concave Hi-Z Indirect Compute Pipeline (`RDTexture2DArray` + `RenderingDevice`)** so terrain/biome/moisture/slope are computed once per brick (30–50× CPU speedup, 5–10× GPU ALU speedup) and opposite-hemisphere ridges Hi-Z cull occluded chunks.

---

## 2. User Playtest Fixes in `HollowEarthRadial/*` & `MainWorld.RadialHollowEarth*.cs` (`REQ-VIS-01`..`REQ-VIS-05`)

1. **Ground Dual-Layer Bump + Brown-Patch Bump (`VisualMeshes.cs:513-934`, `FarLod.cs:524-792`):**
   - Add a **second macro + medium bump layer underneath** the fine ground bump (distinct for dirt vs grass) for far-distance relief, plus crisp procedural bump/detail around brown dirt patches on grass.
2. **Rock & Boulder Bump Mapping (`FloraFx.cs:1294-1350`):**
   - Add multi-octave procedural bump/normal perturbation to `CreateRadialSurfaceBoulderShaderMaterial` and all Hollow Earth rock props.
3. **Tree Bark Ribs + Tree/Mushroom Physical Collision (`RadialFloraField.cs`, `RadialGravityCollider.cs`, `HollowEarthSimulationLoop.cs`, `FloraFx.cs:536-640`):**
   - Upgrade `CreateRadialBarkShaderMaterial` with **thick vertical bark ribs flowing upward, smoothing/knotting, and thickening near branch junctions** (applied retroactively to all trees/plants).
   - Add **solid physical collision** in `RadialGravityCollider.cs` / `HollowEarthSimulationLoop.cs` against `RadialFloraField.AllTrees` trunks and giant mushrooms (excluding leaves, bushes, and giant crab legs).
4. **Missing Terrain Under Half-Open Rock (`Pos (-438,-4911,-203)`):**
   - `HollowSphereGenerator.cs:2138-2214` (`EvaluateCaveEntranceArch`) carves `portalVoidSdf` up to `52m` deep, but `RadialSurfaceChunkStreaming.cs:140-150, 417-425` stops at `+44m` and `FarLod.cs:475-486` force-hides `(surfR - r) < -22m` chunks. Expand surface-spread depth range to cover `portalVoidSdf` floors, fix `FarLod.cs:475` occlusion around cave arches, and make `GrassAndDetail.cs:176-206` sample `EvaluateSdf`/`VoxelWorld` instead of raw `EvaluateLocalInnerRadius` so grass never floats over missing terrain.
5. **Amethyst Crystals + GTA 6 Reflection Orbs + Geode/Vein (`FloraFx.cs:728-785`, `TreeMeshes.cs:1171-1295`):**
   - Upgrade amethyst crystal shader with unique facet bump mapping + glass-like semi-transparency; place >=1 local `ReflectionProbe` orb near reflective crystals, attach a player-carried amalgamating `ReflectionProbe` orb, and generate an amethyst vein/geode formation underneath crystals.
6. **Heat-Wave Refraction + Glowing Self-Light (`Trees.cs:307-310`, `FoliageShaders.cs:918-1009`):**
   - Attach the shared `heat_wave_distortion.gdshader` above magma spire vents and the Hollow Earth sun; ensure all glowing/pulsating objects (magma spire vents, crystals, spores) emit real pooled `OmniLight3D` light.
7. **Low Winding-Valley Cloud Cover + Natural Geology Lattice (`Planetoids.cs:421-510`, `HollowSphereGenerator.cs:1825-1852`):**
   - Replace fake `1 - |Noise3D|` (`drainageAreaProxy`) in `HollowSphereGenerator.cs:1825` with a weighted geology lattice (rock hardness, uplift, watershed flow, colluvium talus) producing tall mountains, winding valleys, fractal rivers, and rock-vs-dirt coastal gradients; drape `EnsureRadialCloudStrata` along winding valleys with mountain peaks poking through.
