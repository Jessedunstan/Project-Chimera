# HANDOFF_STATE — Project Chimera (Hollow Earth Water, Crust & Pre-Settled Stability Pushed)

**Archive:** Older sprint handoffs are stored in `docs/archive/`.
**From:** `1 - COMMANDER (Mainline & Gameplay)`
**Target Chat:** `1 - COMMANDER (Mainline & Gameplay)`

## 1. Completed & Pushed to `origin/main` (`verify_all.ps1` 16/16 PASS)
- **Hollow Earth Water Visibility While Flying (`MainWorld.RadialHollowEarth.ChunkPool.cs`, `.VisualMeshes.cs`, `RadialSurfaceChunkStreaming.cs`):**
  - `UploadRadialChunkMesh` now uploads `FluidVerticesSpan`/`FluidIndicesSpan` as a second translucent water surface (`_radialChunkWaterMaterial`) even on pure-ocean chunks (`hasFluid`).
  - Added continuous far-field `RadialHollowWaterShell` (`BuildProceduralRadialWaterShellCwMesh` + `CreateRadialWaterShellShaderMaterial` with distance specular/roughness damping) at `waterTableR = InnerRadius + 0.35f`, handing off seamlessly at `104m`.
  - Updated `RadialSurfaceChunkPlanner` (`streamSurfR = Min(rawSurfR, waterTableR)`) so ocean-surface chunks stay streamed while flying mounts.
- **500m+ Solid Rock/Bedrock Crust, Solid Ocean Base & Zero Mass Landslides (`HollowSphereGenerator.cs`, `RadialStructuralScanner.cs`, `RadialFluidSimulator.cs`):**
  - Pushed mantle caverns down to `>=48m` below surface (except ~3% rare cave entrances) and zeroed caverns for `>=180m` beneath oceans/lakes.
  - Pre-weathered steep slopes (`Slope01 > 0.50f`) shed loose soil to expose solid rock.
  - `RadialStructuralScanner.RayMarchRadiallyGroundedStatic` treats unstreamed deep crust (`cachedChunk == null` outward) as solid grounded bedrock instead of `Voxel.Air`, and `RadialFluidSimulator.StepWallShearStressAndBlowouts` enforces `>= 220 kPa` blowout threshold so equilibrium shorelines never collapse.
- **Dry Meadow Spawn, Water-Gated Beaches & No 1m Green Surface Cubes (`HollowSphereGenerator.cs`, `HollowEarthParityTests.cs`):**
  - Changed `spawnDryLift` (`-1.2f` -> `-14.0f`) so spawn is lush inland meadow, gated `MaterialId.SoilWhiteSand` to actual water-adjacent coastlines (`beachOcean01 > 0.12f || beachLake01 > 0.12f`), and removed 1m `FloraBioluminescentFungus` surface cubes.
  - Added `PreSettledStability_ZeroMassLandslides_DryMeadowSpawn_AndSolidOceanBase` (`34/34` `HollowEarthParityTests` passed, `0` collapsed voxels, `0` wall blowouts).
  - Visual proof captured & inspected (`TESTS/proofs/51_radial_hollow_earth/radial_hollow_earth_{floor,wall,ceiling}.png`, `3/3` PASS).
  - Fixed `EmitDualSidedQuadCw` `UV2` in `MainWorld.CoastalBeachLife.Meshes.cs` and split `MainWorld.RadialHollowEarth.Waterfalls.cs` out of `Trees.cs` (`1,195` lines).

## 2. Next `/do-all` Batch (Batch 7)
- `branch_shaun_obsidian_prism_gates` & `branch_shaun_glacier_brine_waterwheels` in `docs/architecture/BRANCH_ROADMAP_BOARD.json`.
