# Handoff: 2 - TEST SEED & R&D / Hollow Earth (Overnight Relay)

- **From:** `2 - TEST SEED & R&D / Hollow Earth`
- **Target Chat:** `2 - TEST SEED & R&D / Hollow Earth`
- **Date:** 2026-12-31
- **Self-Cleaning Rule:** Delete this file (`docs/handoffs/hollow-earth-overnight.md`) once Milestone 5+ resumes and supersedes it.

## 1. Completed Milestones (Verified & Committed)
1. **Milestone 1 (`d2c1a1b`) — Visual Proof Audit & Shoreline/Beach Polish:**
   - Added `hint_depth_texture` + dual-wave shoreline foam + wet-shore darkening + `fwidth` distance roughness/specular anti-aliasing in `MainWorld.RadialHollowEarth.VisualMeshes.cs` and `MainWorld.RadialHollowEarth.FarLod.cs`.
   - Enforced strict terrain-normal slope (`>= 0.72` / `0.80`) and shoreline elevation band filtering in `MainWorld.RadialHollowEarth.GrassAndDetail.cs` and `MainWorld.CoastalBeachLife.cs` (0B steady-state GC).
   - Upgraded leaf-cluster cutout + vein normal perturbation in `MainWorld.RadialHollowEarth.FoliageShaders.cs` and floor camera clearance in `MainWorld.RadialHollowEarth.Proof.cs`.
2. **Milestone 2 (`a9859a8`) — Epic Mountains, Waterfalls & Cave Entrances:**
   - Added 3-octave `1 - abs(noise)` knife-edge alpine arêtes, glacial cirque headwalls, talus scree, and ~3% land parametric cave entrance arches with bedrock-anchored buttresses in `HollowSphereGenerator.cs`, plus dual-buttress compression arch connectivity in `RadialStructuralScanner.cs` (zero floating blocks, 0B GC).
   - Wired `RadialCliffWaterfallEmitter` plunge-pool fluid-grid injection + bounded drain in `RadialFluidSimulator.cs`, and caustic waterfall curtains, concentric plunge-pool foam rings, and wind-advected mist plumes in `MainWorld.RadialHollowEarth.Waterfalls.cs`.
3. **Milestone 3 — Mount Flight & Streaming Smoothness:**
   - Replaced `HashSet<ChunkCoord>` in `RadialSurfaceChunkStreaming.cs` with an O(1) generation-stamped hash table + velocity-predictive lookahead (`CollectPrioritizedSurfaceChunks(..., velocity)` wired from `MainWorld.RadialHollowEarth.cs:447,654-661`).
   - Added `2.8ms` `Stopwatch` frame budgets for remeshing and GPU uploads in `MainWorld.RadialHollowEarth.cs` and `ChunkPool.cs`.
   - Added `100.5m..107.5m` radial water cross-fade and `4.7cm` depth separation around `104.0m` in `VisualMeshes.cs`, plus `24 m/s` fast-flight 0B GC test in `HollowEarthParityTests.cs`.
4. **Milestone 4 — Flora/Creature Detail & Overworld Parity:**
   - Enabled dynamic nearest-4 `OmniLight3D` mushroom/amethyst pool shadows and fauna/understory shadows + cached organic sway in `MainWorld.RadialHollowEarth.FloraFx.cs` (`1,488` lines).
   - Enabled monolith root-vine & floating island shadow casting + 3-harmonic wind-gust sway in `MainWorld.RadialHollowEarth.Planetoids.cs` (`1,481` lines).
   - Ported `BACKLIGHT` SSS, distance normal flattening, and `fwidth` specular anti-aliasing to Overworld `MainWorld.CoastalBeachLife.Meshes.cs` (`1,378` lines) and `AaaGrassSystem.cs` (`675` lines).

## 2. Verification Snapshot (Latest Run)
- `dotnet build Chimera.sln --no-incremental`: `0 Error(s)`
- `dotnet test` (full solution, Seat 1 `task-2`): `3,085 passed, 0 failed`
- `HollowEarth` + `MainWorldStructureTests`: `49 passed, 0 failed`
- Scene proof captures (`--capture-radial-hollow-earth-proof`, `--capture-radial-biome-proof`): `6/6 PASS` (`floor`, `wall`, `ceiling`, `mesa`, `volcanic`, `amethyst`)

## 3. Next Continuous Gap-Analysis Targets (Milestone 5+)
1. Inspect and polish the two minor visual notes observed in Milestone 4 proofs:
   - `radial_biome_mesa.png`: faint horizontal seam line on the left slope and diagonal translucent cloud/strata ribbon bands.
   - `radial_biome_amethyst.png`: high-frequency speckled bump grain on the close left bank and slight blocky/grid-like shading steps in the violet ground lighting.
2. Run `scripts/verify_all.ps1` and `git push origin main` once `1 - COMMANDER`'s concurrent working-tree edits are cleanly committed/pushed.
3. Continue autonomous gap-analysis -> build -> visual proof -> Tribunal -> commit cycles in the exclusive Hollow Earth + Overworld-Parity lane.
