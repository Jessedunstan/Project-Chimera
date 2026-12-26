# Hollow Earth 3D Radial Gravity — R&D Roadmap

- **Lane:** `2 - TEST SEED & R&D (Isolated Deep-Sim — Hollow Earth Radial Gravity)`
- **Mainline Baseline:** `154c8f1` (`TEST SEED 3249654f4f44954`)
- **Isolated Paths:** `src/Staging/HollowEarthRadial/`, `TESTS/HollowEarthRadial.Tests/`, `scratch/hollow_earth_screens/`
- **Hard Rules:** Zero edits to `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/MainWorld*.cs`, or `Chimera.sln`. Pure C# `System.Numerics`, fixed 60Hz ticks (`ulong microTickIndex`), 0-byte steady-state GC, `dot(surfaceNormal, dirToSun)` lighting, radial gravity `normalize(pos - center)`.

## Sprints
- [x] **Sprint 0 — Baseline Mirror & Parity Harness**
  - Create `src/Staging/HollowEarthRadial/Chimera.Staging.HollowEarthRadial.csproj` (referencing `../../src/Chimera.Core/Chimera.Core.csproj`) and `TESTS/HollowEarthRadial.Tests/HollowEarthRadial.Tests.csproj` (xUnit 2.9.2, `net8.0`, `AllowUnsafeBlocks: true`).
  - Implement `HollowEarthSeedMirror.cs` mirroring `TEST SEED 3249654f4f44954` deterministic seed & `VoxelWorld` + `DualContourMesher` baseline smoke harness.
  - Add `scripts/capture_hollow_earth.gd` (or Godot SubViewport headless capture script inside `src/Staging/HollowEarthRadial/GodotCapture/`) to render and save PNG screenshots to `scratch/hollow_earth_screens/`.
  - Verify `dotnet test TESTS/HollowEarthRadial.Tests/HollowEarthRadial.Tests.csproj` passes and baseline screenshot is captured.
  - **Gate:** Read-Only `/bullshit` Prosecutor returns `SATISFIED`.

- [x] **Sprint 1 — Carved Hollow Sphere & Dragon Sun**
  - Implement `HollowSphereGenerator.cs` carving a smooth Dual-Contouring hollow sphere inside `VoxelWorld` (outer shell, inner air cavity, procedural terrain relief/caverns from seed `3249654f4f44954`).
  - Implement `DragonSunLighting.cs` with central Dragon Sun light source and `dot(surfaceNormal, dirToSun)` grass/slope & illumination evaluation.
  - Verify with xUnit tests (interior cavity, shell thickness, DualContourMesher surface extraction, `dot(N, L)` slope/grass classification).
  - **Gate:** Read-Only `/bullshit` Prosecutor returns `SATISFIED`.

- [x] **Sprint 2 — Radial Gravity & Oriented Collider**
  - Implement `RadialGravityCollider.cs` replacing `+Y`-locked `AabbVoxelCollider` assumptions with radial gravity vector `gDir = normalize(pos - center)` (outward toward shell) and an oriented capsule/OBB local basis (`up = -gDir` toward Dragon Sun, tangent forward/right).
  - Support seamless walking on floor (`-Y` hemisphere), equatorial walls (`±X`/`±Z`), and ceiling (`+Y` hemisphere) without getting stuck at voxel edges.
  - Verify with xUnit tests across floor, wall, and ceiling orientations + 0-byte steady-state GC.
  - **Gate:** Read-Only `/bullshit` Prosecutor returns `SATISFIED`.

- [x] **Sprint 3 — Radial 0–7 Fluids & Structural Cave-Ins**
  - Implement `RadialFluidSimulator.cs` adapting `DfPressurizedFluidCell` (`0–7` water/magma, 32-byte unmanaged layout, 0-byte GC) to flow/fall radially along `normalize(pos - center)` with pressure equalization.
  - Implement `RadialStructuralScanner.cs` adapting `DfStructuralIntegrityScanner` (BFS support from outer crust, cantilever shear, radial `FallDistanceMeters`, `No-Floating-Blocks` invariant).
  - Verify with xUnit tests for radial fluid pooling/flow and radial cave-in triggers on floor, wall, and ceiling.
  - **Gate:** Read-Only `/bullshit` Prosecutor returns `SATISFIED`.

- [x] **Sprint 4 — Full Test-Seed Feature Parity, 0-Byte GC & 1,000-Tick Chaos Fuzz**
  - Implement `HollowEarthSimulationLoop.cs` integrating mining, block placement, NPC radial locomotion, combat, mana-grazers/predators, Dragon Sun lighting, radial fluids, and radial cave-ins at fixed 60Hz (`ulong microTickIndex`).
  - Run `HollowEarthChaosFuzzTests.cs` (1,000+ discrete ticks with extreme seeded inputs, zero `NaN`/`Infinity`, zero OOB) and `GC.GetAllocatedBytesForCurrentThread()` 0-byte steady-state allocation verification.
  - **Gate:** Read-Only `/bullshit` Prosecutor returns `SATISFIED`.

- [x] **Sprint 5 — Visual Audit, Mainline Sync Check & Final Handoff**
  - Run headless Godot SubViewport capture across floor, wall, and ceiling orientations in `scratch/hollow_earth_screens/`.
  - Check `git status` and mainline `TEST SEED 3249654f4f44954` sync parity.
  - **Gate:** Read-Only `/bullshit` Prosecutor inspects code, tests, GC, chaos fuzz, and PNG screenshots via `read_file` and returns `SATISFIED`.
  - Write `HANDOFF_STATE.md` (`READY FOR COMMANDER REVIEW`) and delete `.agents/inbox/hollow_earth_radial_test.md`.

- [x] **Sprint 7 — Mini Spherical Portal Planets (`REQ-PRT-01`, Unified `gravitySign = -1` Engine)**
  - Parameterize `gravitySign` (`+1` outward Hollow Earth, `-1` inward Spherical Portal Planet) across `RadialGravityCollider.cs`, `RadialFluidSimulator.cs`, `RadialStructuralScanner.cs`, and `HollowEarthSimulationLoop.cs`.
  - Implement `PlanetoidGenerator.cs` (`50m–300m` radius, surface biomes, caves, optional solid core).
  - Verify 360° circumnavigation, core digging, `0–7` inward fluids, inward cave-ins, `0-byte` GC, and `1,000-tick` chaos fuzz in `SphericalPortalPlanetTests.cs`.
  - Capture opposite-pole & core-tunnel PNGs and pass Read-Only `/bullshit` Prosecutor (`SATISFIED`).
