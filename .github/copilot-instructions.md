# Project Chimera — GitHub Copilot Instructions

Follow `AGENTS.md`, `docs/CORE_LAWS_AND_TENETS.md`, `docs/RULES_REFERENCE.md`, and `docs/requirements/` at all times:

1. **Model-View Isolation (Law I):**
   - `src/Chimera.Core/` must remain pure C# with **zero** `Godot.*` or audio references (`System.Numerics` only).
   - Fixed 60Hz ticks (`ulong microTickIndex`, zero float `deltaTime`).
   - 0-byte steady-state GC in inner loops (`Span<T>`, unmanaged structs).
   - Lock-free `DoubleBufferedSnapshot<T>` boundary between Core and Presentation.

2. **Voxel Primacy & Rendering (Law IV):**
   - Structures must be real `VoxelWorld` voxels (`MaterialId`); zero `BoxMesh`/`SphereMesh`/`CylinderMesh` mockups.
   - Solid terrain requires `cull_back`, Godot CW winding, and hero Z-slice isolation.

3. **Zero Hardcoding (Law V):**
   - Coordinates, elevations, and spawns derive from seed/noise/`GetSurfaceElevation`.
   - Physics derive from `SliderId` or yield tensors.

4. **Definition of Done (Law III):**
   - Every feature requires: Core + unit tests (0 alloc), Godot consumer via snapshot, player-facing control/effect, and green `dotnet test Chimera.sln`.

5. **Controls & Camera (Law VIII):**
   - Keep WASD/Space/Shift/Ctrl/LMB/RMB/1-9 immutable; `[V]`/`[F5]` swaps Hero/Commander; `[P]` pauses; `[T]`/`[/]` opens Command Chat.
