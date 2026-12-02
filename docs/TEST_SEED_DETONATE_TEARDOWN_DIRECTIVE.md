# 🔬 PROJECT CHIMERA: `2 - TEST SEED & R&D` DIRECTIVE
## Prototype & Evolve the Hybrid Detonate × Teardown Destruction & Adaptive Waveform Pipeline

> **Baseline Already Built & Live in TEST SEED (`3249654f4f44954`)**:
> - `src/Chimera.Core/Voxels/MicroVoxelBrick8x8x8.cs` (64-byte exact 1-cache-line Copy-on-Write 12.5cm bitmask brick, bitwise 6-neighbor flood-fill island splitting, Center-of-Mass torque, material-driven anisotropic grain carving).
> - `src/Chimera.Core/Physics/DetonateStructuralJointEngine.cs` (Detonate-style structural gravity stress graph, breakable joints/hinges, directional blast shockwave overpressure, impact-to-micro-voxel shatter bridge, 0-byte steady-state GC).
> - `src/Chimera.Presentation.Godot/Scripts/Voxel/DetonateDestructionPresenter.cs` (Discrete CW-wound 8×8×8 micro-voxel `ArrayMesh` + single-draw-call `MultiMeshInstance3D` 12.5cm debris + Showcase Barn live in `MainWorld.cs`, controlled via `[T]` Command Chat `/detonate` and `/barn`).

### Next R&D Objectives on TEST SEED (`3249654f4f44954`):
1. **Adaptive Octree QEF Collapse for Smooth Landscape Waveforms (`DualContourMesher.cs`)**:
   - Upgrade `DualContourMesher` so untouched smooth terrain cells aggregate $4\times 4$ QEF matrices bottom-up in an octree ($Q_{\text{parent}} = \sum Q_{\text{children}}$).
   - Collapse any smooth hillside/waveform patch with QEF residual $e < \epsilon$ into 1–2 large polygons (mirroring Greedy Meshing for curved waveforms) while keeping `IsArchitectural` corners razor-sharp.
2. **Macro-Voxel Terrain Face Masking & OBB-vs-`VoxelWorld` Collision**:
   - Hide/mask the parent 1m terrain face in `VoxelChunkNode` while a cell holds an active `MicroVoxelBrick8x8x8` in `CopyOnWriteMicroBrickPool` so carved terrain holes reveal true interior caverns.
   - Upgrade detached `DetonateStructuralJointEngine` OBB rigid bodies to collide against `VoxelWorld` terrain rather than a flat `_groundPlaneY` floor.
3. **Phase 2 Material-Shaped Fracture Refinement**:
   - Feed `RawMaterialProperties` (`ShearYield`, `SolidDensity`, grain/strata normal) into `CarveAnisotropicFracture` + 3D Voronoi/Griffith crack planes:
     - **Organic Timber** $\rightarrow$ long jagged splinters & planks.
     - **Sedimentary Rock** $\rightarrow$ flat cleavage slabs.
     - **Igneous/Crystalline Rock** $\rightarrow$ angular Voronoi shards.
     - **Soil/Sand/Mud** $\rightarrow$ direct transfer into `GranularAvalanchePhysicsEngine`.
4. **Detonate Full Building Grammar**:
   - Expand `SpawnShowcaseBarn` into full multi-story timber-frame & masonry buildings with hinged doors, rafters, joists, and load-bearing walls where removing one load-bearing pillar cascades real bending-torque collapse through the roof.
5. **Mandatory Black-Box Oracle Gate**:
   - Every new test suite MUST pass `C:\Users\para-\.gemini\config\scripts\antigravity_oracle_auditor.ps1 -StrictMode` (0 tautologies, 0 zero-work tests, 0-byte steady-state GC verified).
