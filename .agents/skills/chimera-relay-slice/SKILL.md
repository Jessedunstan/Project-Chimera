---
name: chimera-relay-slice
description: Paired-Relay Vertical Slice & No-Ghost-Feature Enforcer mined from past transcripts. Enforces Shift 1 (Pure C# Core contract + unmanaged struct + xUnit tests) followed immediately by Shift 2 (Godot Presentation consumer via DoubleBufferedSnapshot, shaders, controls, or Hook Request for MainWorld*.cs per docs/MAINWORLD_FILE_MAP.md), plus Voxel Primacy (no fake BoxMesh buildings).
---

# Project Chimera — Paired-Relay Vertical Slice Skill (`chimera-relay-slice`)

## 1. Origin (Mined from Past Transcripts)
Synthesized directly from recurring user interventions across transcripts `e7ba6a2a`, `1cd93672`, `14118e68`, and `4428bdab`:
- *"Say a chat wants to do something like add water fluid dynamics to flow over geometry, the sim will have to be built but the presentation layer should also be built in tandem... pls make sure that the relay shift-handover is always running."*
- *"I can't see or make any of those things like anvil etc as far as I can tell."*
- *"In Minecraft you can't spawn in a block that is occupied and every block must be a real block and count as something. Is that building hardcoded in?"*

## 2. When It Runs & Trigger Keywords
- **When It Runs:** Automatically on **every feature implementation task** across all build/slice chats (`1 - COMMANDER` and `SLICE:*` chats).
- **User Trigger Keywords:** `"relay"`, `"shift-handover"`, `"both sim and presentation"`, `"vertical slice"`, `"why can't I see it in game"`, `"real blocks"`, `"no fake mesh"`.

## 3. The 4-Step Paired-Relay Loop (Mandatory for Every Feature)
No feature may ever be left as an invisible backend simulation or a hollow visual mockup:

0. **Pre-Edit Conjecture Gate (Brain / Hands Verification):**
   - Before multi-file `Chimera.Core` + `MainWorld*.cs` edits, state explicit falsifiable assertions (e.g., `expected >= N xUnit tests`, `0B steady-state GC`, `TEST SEED 3249654f4f44954` visual/runtime check) so verification grades on real assertions rather than exit-code `0` alone.

1. **Shift 1 — Pure C# Core Contract & Simulation:**
   - Implement the unmanaged struct (`[StructLayout(LayoutKind.Sequential, Pack = 4)]`), `SliderId` math, and 60Hz discrete tick logic in `src/Chimera.Core/`.
   - Expose the render state in `WorldRenderSnapshot` (`src/Chimera.Core/Presentation/`).
   - Write and pass xUnit tests in `src/Chimera.Tests/` proving $0\text{ B}$ steady-state heap allocation.

2. **Shift 2 — Godot Presentation Consumer & Tactile Controls:**
   - Consume the `DoubleBufferedSnapshot<WorldRenderSnapshot>` in `src/Chimera.Presentation.Godot/Scripts/` (in a dedicated presenter node/file whenever possible).
   - Wire shaders (`*.gdshader`), meshes, particles, or HUD/keybind controls so the player can **see and interact with** the mechanic immediately in-game.
   - **Shared-File Hook Protocol:** If `MainWorld*.cs` (see `docs/MAINWORLD_FILE_MAP.md`) is owned by another active slice chat, place the new Godot presenter in its own `.cs` file and register a 1-line `Hook Request` in `HANDOFF_STATE.md` (e.g., `AddChild(new FluidImmersionPresenter { SnapshotBuffer = _snapshotBuffer });`).

3. **Shift 3 — Voxel Primacy & Ground Clearance Check:**
   - Any physical structure (shelters, walls, anvils, workshops) MUST be constructed out of real discrete voxels in `VoxelWorld` with authentic `MaterialId`—never floating `BoxMesh` / `CylinderMesh` primitives.
   - All entity/player/furniture spawns MUST resolve ground elevation procedurally (`GetSurfaceElevation` / `SpawnPointResolver`) with 2 blocks of clear air headroom.

4. **Shift 4 — Verification & Matrix Registration:**
   - Run `dotnet test Chimera.sln` and headless Godot check (`godot --headless --quit --verbose`).
   - Register the completed Core $\leftrightarrow$ Godot link in `wiki/presentation/presentation_coverage_matrix.md`.
