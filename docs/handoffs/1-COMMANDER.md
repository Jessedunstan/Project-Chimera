# 1 - COMMANDER (Mainline & Gameplay) - Handoff
Owns: `src/Chimera.Core/`, `src/Chimera.Presentation.Godot/` (incl. `MainWorld.cs`), `src/Chimera.Tests/`, `docs/MASTER_PLAN_SYNC.json`.
Boot: `AGENTS.md` (read fully), `HANDOFF_PROTOCOL.md`, `docs/PRD_MASTER.md`, `wiki/README.md`, `docs/CHAT_ROSTER.md`, `docs/TEARDOWN_REA_HYBRID_VOXEL_ARCHITECTURE.md`, this file, then `HANDOFF_STATE.md`.

## Status (as of 2026-12-02, verified by `dotnet test src/Chimera.Tests/Chimera.Tests.csproj`)
- **Chimera.Tests.dll:** **1,120 / 1,120 PASSING (100% Green, 0 Failed, 0 Skipped, 27s)**.
- **Chimera.Presentation.Godot.csproj (`--no-incremental`):** **0 Errors**.
- **Pure C# Model-View Purity (Law I):** `0` matches for `using Godot` in `src/Chimera.Core/`.
- **Active Feature Gap Queue (`docs/FEATURE_GAP_MANIFEST.json` & `docs/STUDIO_RADAR.json`):** 44 live modules, 0 ghost gaps, 0 staged-only modules.

## Completed in Current Session (Phase 12 — Micro-Voxel Real Destruction Vertical Slice)
- **Verified ColonistLogisticsTests:** Already 100% green on mainline (`1,116 / 1,116` baseline; `ColonistSomaticTensor` is 32 bytes with 0B steady-state GC).
- **Enhanced Core Micro-Voxel Destruction (`MicroVoxelBrick8x8x8.cs` & `DetonateStructuralJointEngine.cs`):**
  - Added `DamagedMicroBrickRecord`, thread-safe `CopyOnWriteMicroBrickPool.CarveAtWorldHit(...)` with `MaterialRegistry`-derived anisotropic morphology (Organic wood vertical splinters `2.4x`, SedimentaryRock horizontal slabs `1.8x`, brittle rock spherical craters), 0-alloc `CopyActiveBricks(Span<DamagedMicroBrickRecord>)`, and `Version` tracking.
  - Added `DetonateStructuralJointEngine.EmitTerrainMicroDebris(...)`, `SpawnDetachedMicroIslandBody(...)` (mass derived from `MaterialRegistry.GetProperties(material).SolidDensity`), and `MicroMeshRevision` tracking.
- **Added 0-Alloc Test Suite (`src/Chimera.Tests/MicroVoxelDestructionTests.cs`):**
  - 4 new tests (12 total across `MicroVoxelDestructionTests` + `DetonateTeardownHybridPhysicsTests`) verifying material-aware carving, 13+ voxel OBB detachment under gravity, debris ring-buffer decay, **0-byte steady-state GC allocation**, and **<0.50ms/tick** budget.
- **Upgraded Godot Presenter (`DetonateDestructionPresenter.cs`) & `MainWorld.cs`:**
  - Replaced fake `BoxMesh` scale-shrinking with an authentic CW-wound, 6-neighbor-culled **discrete 8×8×8 micro-voxel `ArrayMesh` mesher** for both carved `StructuralBody`s and damaged CoW terrain bricks (`SyncDamagedTerrainBricks`).
  - Wired `_microBrickPool.CarveAtWorldHit(...)`, `EmitTerrainMicroDebris(...)`, and `SpawnDetachedMicroIslandBody(...)` directly into `MainWorld.cs` survival mining and shatter paths.
  - **Enforced Law VIII:** Purged banned `[G]` debug hotkey and routed `/detonate` (alias `/blast`) and `/barn` (alias `/resetbarn`) cleanly through `[T]` Command Chat.
  - **Verified Forward+ Vulkan Visual Proof (Law XII):** Captured and eye-verified `TESTS/proofs/microvoxel_destruction_proof.png` on TEST SEED `3249654f4f44954` (RTX 3060 Ti, 691,228 tris, 6 joints snapped, 1,624 12.5cm voxels carved, live `MultiMeshInstance3D` debris).
  - Synced `wiki/presentation/presentation_coverage_matrix.md` and `docs/STUDIO_RADAR.json`.

## Next Priorities
1. **Phase 12.2 — Adaptive Dual Contouring Octree QEF Collapse (`DualContourMesher.cs`)**: Bottom-up QEF simplification compressing smooth untouched terrain waveforms by 95–99% while preserving crisp 90° `VoxelFlags.Architectural` corners.
2. **Micro-Voxel Fluid Seepage & Structural Strain Coupling**: Couple `MicroVoxelBrick8x8x8` bitmask porosity (`PopCount(SliceMask[y])`) with `DfPressurizedHydrologyEngine` breach jets and `DfStructuralIntegrityScanner` shear cross-sections.
3. **Terrain Macro-Masking for Partially Carved Bricks**: Hide/hollow the parent 1m macro-voxel face in `VoxelChunkNode` while a cell has an active `MicroVoxelBrick8x8x8` in `CopyOnWriteMicroBrickPool` so carved terrain holes reveal true interior caverns.

## Standing Refresh & Multi-Sprint Ingest Protocol (§1, §17)
- **When user inputs `refresh` or `R`:** Sweep `HANDOFF_STATE.md` (`## 0. Active Sprint Hand-Back Queue`) and `docs/handoffs/`.
- **Mandatory Reply Ending:** `👉 WHAT I EXPECT FROM YOU NEXT` must ALWAYS conclude with option `[R]` (or type `refresh`) to sweep pending hand-backs.
