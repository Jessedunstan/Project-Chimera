# Project Chimera — Long Automated Work Handoff (`1 - COMMANDER`)

**From:** `1 - COMMANDER (Mainline & Gameplay)` (Retirement Checkpoint)
**Target Chat:** `1 - COMMANDER (Mainline & Gameplay)`
**Self-Cleaning Rule:** Delete this `HANDOFF_STATE.md` once Milestone 1 of the successor session is 100% verified (100+ FPS flight + tree/mushroom/grass/dirt dig proof).
**Archive:** Historical session records are stored in `docs/archive/`.

---

## 1. Verified State at Handoff
- **Branch:** `main`
- **Landed This Session:**
  1. **Root-Cause Fix for Hollow Earth 6–8 FPS Lock Contention:** `MainWorld.Process.Hud.cs` (`UpdateLandmarkCompass()`) was locking `_radialHollowLock` (the heavy worker chunk-carving lock, causing 126–2,980 ms/frame main-thread stalls) instead of `_radialSnapshotLock`. Switched to `lock (_radialSnapshotLock)` — `HudCompass` dropped from 126–2,980 ms/frame to 0–1.7 ms/frame, boosting Hollow Earth flight FPS 4.5× from 6.6 FPS to 30.3 FPS (`CPU ~4 ms/frame`).
  2. **Automated Real-Input Flight & Digging Proof (`--capture-radial-flight-dig-proof`):** Added in `MainWorld.RadialHollowEarth.Proof.cs`, `MainWorld.ProofArgs.cs`, `MainWorld.Startup.WorldGen.cs`, `MainWorld.RadialHollowEarth.cs`, and `MainWorld.RadialHollowEarth.Step.cs`. Uses real `Input.ParseInputEvent` (`Key.R`, `Key.F`, `Key.W`, `Key.Shift`, `Key.Space`, `MouseButton.Left`).
     - Verified flying mount steering (`_radialQueuedAimDir`): `peakSpeed=34.69–37.37 m/s` (>= 25.8 m/s), `steerDot=0.921–0.998` (note: in the final uncapped VSync-off run `steerDot=0.745` because 35..75 frames at 30fps is shorter than 8fps; widen turn settle or sample frames 55..75).
     - Verified dry `RedwoodHighlands` digging (`radial_dig_before.png` -> `radial_dig_after.png`, inspected via `read_file`): crater carved cleanly in grass/dirt with zero floating dirt.
  3. **Identified Remaining Flight FPS Bottleneck (`gpuMs = 37.84 ms`):** With VSync disabled in the benchmark, CPU main thread is only ~4 ms (`RadialUploads=0.15ms`, `RadialEcologyTrees=0.80ms`, `RadialFarLod=0.38ms`, `RadialPlanetoidsGrass=1.36ms`, `RenderCpu=1.50ms`), while `gpuMs=37.84ms` (`primitives mean 2,399,645`, `draw calls mean 795`).

---

## 2. Long Automated Work Queue (`/chimera-do-all` / `/goal`)

Execute sequentially, verifying each milestone with `scripts/verify_all.ps1` + headless/screenshot proof (`read_file`) + 2-seat Read-Only Tribunal (`EnableWriteTools: false`) before advancing:

1. **Finish Milestone 1 — Live Hollow Earth 25.8 m/s Flight (>= 100 FPS / ~0B GC) & Tree/Mushroom/Grass/Dirt Dig Proof:**
   - Profile & eliminate the `gpuMs = 37.84 ms` bottleneck (check `2.4M primitives` / `FarLod` triangle count, `VolumetricFog` / sky / shader overdraw, `DirectionalLight3D` shadows) so uncapped Hollow Earth flight hits **>= 100 FPS** (`gpuMs < 10 ms`) and ~0 B steady-state GC.
   - Update `--capture-radial-flight-dig-proof` Step 3 to teleport directly next to an intact `RadialFloraHarvestSlot` (tree/giant mushroom/pod on dry land), capture `radial_dig_before.png` & `radial_dig_after.png` after digging under it + grass/dirt, inspect via `read_file` to confirm zero floating flora/caps/pods/soil, and sample `steerDot` at frames 55..75.
   - Delete `HANDOFF_STATE.md` once Milestone 1 is verified.
2. **GPU Clipmap / Instanced `FarLod` Breakthrough & Full `FluidSlurryErosionEngine` Wiring:**
   - Replace CPU `BuildFarLodPatchCpu` rebuilds with a static shared `33x33` patch mesh + GPU `RDTexture2DArray` height/normal displacement baked from `ComputeHiZ` (`512x512` per face) so distant cliffs render crisp out to 10 km with 0 CPU meshing stalls (and dramatically fewer primitives!).
   - Wire `FluidSlurryErosionEngine` / multi-step hydrological routing into Hollow Earth + Overworld subterranean/surface erosion so water carves fractally through soil into caves and down to clay/denser rock.
3. **Overworld `TEST SEED` 100 FPS + `verify_all.ps1` Green + `git push origin main`:**
   - Address `TEST SEED` `OutsideProcess` (`MicroVoxelForestPresenter` `SetShaderParameter` / draw calls, `ApparatusBatch4`, worker `GraduatedCoreSims` < 16.67 ms).
   - Run `scripts/verify_all.ps1` green and `git push origin main`.
