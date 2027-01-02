# Project Chimera — Retirement Checkpoint Handoff (`1 - COMMANDER`)

**From:** `1 - COMMANDER (Mainline & Gameplay)` (Prompt 13 / 15, commit `3e79b53`)
**Target Chat:** `1 - COMMANDER (Successor)`
**Self-Cleaning Rule:** Overwrite or update `HANDOFF_STATE.md` as milestones complete (always preserving a `docs/archive/` reference so `ContractsAndArchitectureTests` passes).
**Archive:** Historical session records are stored in `docs/archive/`.

---

## 1. Verified Baseline at Handoff (`3e79b53`, pushed to `origin/main`)
- **Last `scripts/verify_all.ps1`:** **17 / 17 GREEN** (`exit=0`), `37 / 37 LIVE` in `docs/FEATURE_GAP_HONEST_STATUS.json`, `89 / 89` watchdog checks passing.
- **Restored & Verified:** Sun shadows (`Orthogonal`, `36m`), half-res `SSAO`, lightweight `VolumetricFog`, `Glow`, `GrassLod0` shadows, `GroundPebblesAndLitter`, `Canopy Light-Glyphs`, Ocean `ReflectionProbe` orbs, Plane-style flight (`RadialFlyingMount.cs` + `CameraController.cs`), and Multi-height tensile tree snapping + idle sleep (`TreeGrowthAndPhenologyEngine.cs`).

---

## 2. Long Automated Work Queue (`/do-all` + `/work-overnight` — Execute via Subagents)

Execute sequentially with `dotnet build Chimera.sln`, targeted xUnit tests, Godot screenshot proof (`read_file`), 2-seat Read-Only Tribunal (`EnableWriteTools: false`), `scripts/verify_all.ps1`, and `git commit` + `git push origin main`:

1. **Milestone 1 — Critical Long-Exploration Leaks + Top-10 Movement Lag Fixes + Preemptive Leak Guards:** ✅ **COMPLETE** (3654/3654 tests, 6/6 `LongExplorationBoundedMemoryTests`, `CoreOrphan=0`)
   - **Fix 4 Unbounded Exploration Leaks:**
     1. Call `_radialHollowVoxelWorld?.AdvanceReaderEpoch()` in `MainWorld.Process.cs:11` (currently only `_voxelWorld` is advanced, leaking up to 2,048 `_retiredChunks` and forcing `RentDetachedChunk` heap allocations!).
     2. Reclaim/recycle distant nodes in `MainWorld.RadialHollowEarth.FarLod.cs:316,449-457` when `_farLodNodeCount` approaches `FarLodMaxNodes = 2048`.
     3. Track planetoid chunks in `_radialLoadedChunks` in `MainWorld.RadialHollowEarth.Step.cs:260` so `PruneFarRadialChunksUnsafe` (`ChunkPool.cs:126-148`) prunes them.
     4. Clear empty/filtered chunks from `_queuedPopulateSet` in `MicroVoxelForestPresenter.cs:558-561,935`.
   - **Fix Top Movement Lag Spikes:** Move `Parallel.For` chunk meshing outside `_radialHollowLock` (`Step.cs:310,411`), debounce/stride grass dirty flags on chunk carve (`Step.cs:416-435`), cap teleport `maxCarves`/`maxChunks` or stream asynchronously (`Step.cs:260-290`), replace O(N) `ContainsChunkCoord`/`RemoveChunkCoord` linear scans with `HashSet`, gate 60+ Overworld renderers in `MainWorld.Process.cs:39-175` when `IsRadialHollowEarthActive`, and replace O(N) `_activeTrees.Remove` (`MicroVoxelForestPresenter.cs:545`) with swap-remove.
   - **Preemptive Leak Guard:** Add an automated architectural/runtime test (`LongExplorationBoundedMemoryTests.cs`) verifying chunk pool count, `_farLodNodeCount`, `_queuedPopulateSet`, and `GC` stay bounded across simulated 10 km travel.

2. **Milestone 2 — Hollow Earth ↔ Overworld Magic/Spells Sync + 1-Min Charged Super-Jump Spell:** ✅ **COMPLETE** (3663/3663 tests, 9/9 `HollowEarthMagicAndSuperJumpTests`, `verify_all` 17/17 PASS)
   - Fix `TryHandleRadialHollowEarthMouseInput` (`MainWorld.Input.cs:71-75`) to respect `_arcaneHotbarController?.IsArcaneModeActive` before consuming RMB.
   - Run `StepPhysicalSpellsOnWorker()` (`MainWorld.SimulationWorker.cs:119-128,748`) in Hollow Earth mode (radial-gravity aware!) and stop hiding `_globalSpellOrbsInstance` & `_arcaneParticleEmitter` (`MainWorld.RadialHollowEarth.cs:413-415`).
   - Add **1-Minute Charged Super-Jump Self-Spell** (`Pure C# Core` spell + `MainWorld.Spells.cs` / `ArcaneHotbar`): cast on self (60s duration), holding Jump charges launch impulse, releasing Jump blasts hero skyward (with safe landing/fall-damping integration).

3. **Milestone 3 — Sand/Desert Detail, Far-Island Multi-Tone Shading & Arizona Mesas/Buttes/Spires/Arches + Geological Strata & 2,000-Year Schauberger Fluvial Erosion:**
   - Add crisp micro-ripple/grain detail to desert sand (`voxel_terrain.gdshader` / `HollowSphereGenerator.cs`), lighten distant deserts (`radial_far_lod.gdshader` / `ComputeHiZ.cs`), and add dark **Arizona eroded mesas, buttes, spires, hoodoos, and natural arches** + multi-tone contour/biome shading so distant `FarLod` islands never look flat-painted.
   - Add multi-layer **geological strata** underground (`HollowSphereGenerator.cs` + Overworld stratigraphy), **exposed rock on steep vertical cliffs** (dirt slumps to angle of repose toward water; bedrock reinforced under river banks to stop unwanted river slide-ins), and **2,000-year pre-play Schauberger fluvial geomorphology erosion** (boulder/meander turbulence & sediment sealing on both Overworld and Hollow Earth test seeds).

4. **Milestone 4 — Rolling Low-Land Mist/Cloud Blanket (Occlusion + Supersonic Shockwave Dispersion) + Solar Sunspots & Magnetic CMEs:**
   - Add rolling low-land/swamp mist/cloud blanket (`Render` + `Occlusion`: hides distant low-lying terrain until close, and parts/dissolves in outward shockwave rings around the moving player).
   - Upgrade central Hollow Earth Sun (`DragonSunLighting` / sun shader) with moving **sunspots** and **aetheric solar flares** warping out and detaching as you fly closer.

5. **Milestone 5 — Floating Island / Planetoid Overhaul + Giant Erdtree/Avatar Trees + Planetoid Shadows, God Rays, Mist, Shade-Snow, Avalanches & Frozen Rivers:**
   - Add full `VoxelWorld` + Hero physical collision on floating islands/planetoids (`FloatingPlanetoidField`), add swampy lush trees + hanging vines everywhere (including planetoids), and add giant **Erdtree / Avatar** mega-trees across Hollow Earth.
   - Cast deterministic static **planetoid sun-shadows** onto land below, with rising **rim mist**, **god rays**, **shade-snow accumulation** (mist -> rain in sun, snow in shade; rain -> snow in shade), **snow thickness & unstable snow avalanches**, **deep snow -> ice compression**, and **frozen shaded rivers**.
