# Project Chimera — Active Milestone Handoff (`1 - COMMANDER`)

**From:** `1 - COMMANDER (Mainline & Gameplay)`
**Target Chat:** `1 - COMMANDER (Mainline & Gameplay)`
**Archive:** Historical session records are stored in `docs/archive/`.

---

## 1. Completed Milestones
- **Milestone 1 (`920ad8b`) — DONE:**
  - `perf(hollow-earth): hit 179 FPS / 3.87ms GPU flight & verify flora dig grounding` (179 FPS flight, 3.87 ms GPU, dry `RedwoodHighlands` & flora dig grounding verified).

## 2. Active Milestone (In Verification)
- **Milestone 2 — `FarLod` GPU Clipmap + `FluidSlurryErosion`:**
  - `MainWorld.RadialHollowEarth.FarLod.cs`, `MainWorld.RadialHollowEarth.ComputeHiZ.cs`, `Shaders/radial_far_lod.gdshader`: GPU clipmap displacement (`RDTexture2DArray` height/normal baked from `ComputeHiZ`) replacing CPU patch rebuilds.
  - `Chimera.Core/HollowEarthRadial/HollowSphereErosion.cs` + `HollowSphereErosionTests.cs`: `FluidSlurryErosionEngine` routing for Hollow Earth + Overworld.
  - `MainWorld.RadialHollowEarth.Step.cs` (`StepOverworldSlurryErosionUnsafe`) wired into `MainWorld.SimulationWorker.cs` immediately after `StepFluvialHydrologyFromWorld`.
  - Verification gates: `Chimera.sln` build (0 errors), `ContractsAndArchitectureTests|HollowSphereErosion` xUnit suite, and `--capture-radial-flight-dig-proof`.

## 3. Next Queue
- **Milestone 3:** Overworld `TEST SEED 3249654f4f44954` 100 FPS target + full `scripts/verify_all.ps1` green + `git push origin main`.
