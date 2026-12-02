# 2 - TEST SEED & R&D (Single-Seed Proving Grounds) — Handoff

- **Canonical Chat Identity:** `2 - TEST SEED & R&D (Isolated Deep-Sim & Single-Seed Proving Grounds)`
- **Lane Ownership (`AGENTS.md` §1):** Owns `src/Staging/<Module>/` and `TESTS/` ONLY. NEVER usurp `1 - COMMANDER` or overwrite `docs/handoffs/1-COMMANDER.md`, `src/Chimera.Core/`, or `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs` without explicit Commander hand-back / user authorization.
- **Boot Verification (Anti-Identity-Amnesia Law):** NEVER infer your Chat Identity from `docs/STUDIO_RADAR.json` (shared multi-chat bus!). After any context compaction, ALWAYS verify your immutable identity from Turn 1 (`step_index: 0`) of your own `transcript.jsonl`.

## Non-Negotiable Core Mandate (Incident #067 — WRITTEN IN STONE)
1. **Permanent Design Lab Ban:** NEVER create, resurrect, reference as active, or propose testing anything in legacy Design Labs (all legacy lab HTML consoles, lab testing dossier folders, lab scene worlds, `LAB: *` chats, and standalone lab `.bat` launchers are permanently eradicated under Incident #067 — see `AGENTS.md`).
2. **Single-Test-Seed Sovereignty:** ALL gameplay, physics, visual, micro-voxel destruction, and SimBot verification runs **exclusively inside the real TEST SEED (`3249654f4f44954`) world**:
   - Launcher: `TESTS/Launch_TestGame_Seed_3249654f4f44954.bat`
   - Console: `docs/dashboard/test_grounds.html`
   - In-game navigation: `[T]` Command Chat `/test <id>` waypoints & pure C# Core/SimBot unit tests
   - Proofs: `TESTS/proofs/<feature>/`
3. **Zero Arbitrary Hotkeys:** Settings, audio, and test triggers belong strictly in the `[Esc]` / Start Main Menu or `[T]` Command Chat (`/music`, `/sound`, `/volume`, `/drone`, `/phrase`, `/test <id>`). Never bind random letter keys (`[M]`, `[N]`, `[G]`, `[H]`, `[F]`) to debug triggers.
4. **Real Physical Micro-Voxel Destruction (NOT Texture-Only Breaking):**
   - Project Chimera now uses **many real breaking 12.5 cm micro-voxels** instead of texture-only crack decals:
     - `docs/TEARDOWN_REA_HYBRID_VOXEL_ARCHITECTURE.md`
     - `src/Chimera.Core/Voxels/MicroVoxelBrick8x8x8.cs` (64-byte CoW 8x8x8 bitmask brick, spherical & anisotropic carving, 0-alloc bitwise flood-fill island splitting)
     - `src/Chimera.Core/Physics/DetonateStructuralJointEngine.cs` (structural stress graph, breakable joints/hinges, blast shockwaves, cantilever collapse, `MicroDebrisParticle`)
     - `src/Chimera.Presentation.Godot/Scripts/Voxel/DetonateDestructionPresenter.cs` (`MultiMeshInstance3D` debris + destructible structures)
     - `src/Chimera.Tests/MicroVoxelDestructionTests.cs` & `src/Chimera.Tests/DetonateTeardownHybridPhysicsTests.cs`

## Verified Repo State at Handoff (2026-12-02)
- **Git HEAD:** `9d0b250` (`feat(simbots): sweep [R] hand-back — bind LatentBotHarness and Chimera.SimRunner to TEST SEED 3249654f4f44954 AABB terrain (0B GC) and wire /test bots squad`).
- **Incident #067 Enforcement Committed:** `6366435` eradicated 477 legacy Design Lab files and added `Architecture_DesignLabs_MustBePermanentlyEradicated_AllTestsRunInTestSeedWorld` in `ContractsAndArchitectureTests.cs`.
- **Canonical Test Runner Verified:** `TESTS/Launch_TestGame_Seed_3249654f4f44954.bat` exists; `docs/dashboard/design_lab.html` does NOT exist; 0 `Launch_DesignLab_*.bat` / `Launch_Scenario_*.bat` files exist.
- **Uncommitted Micro-Voxel WIP on Disk:** `MicroVoxelBrick8x8x8.cs`, `DetonateStructuralJointEngine.cs`, `DetonateDestructionPresenter.cs`, `MicroVoxelDestructionTests.cs`, `DetonateTeardownHybridPhysicsTests.cs`.

## Immediate Verification Queue for `2 - TEST SEED & R&D`
1. Verify all micro-voxel destruction tests (`MicroVoxelDestructionTests`, `DetonateTeardownHybridPhysicsTests`) and `Architecture_DesignLabs_MustBePermanentlyEradicated_AllTestsRunInTestSeedWorld` pass 100% green (`0` steady-state GC alloc, Oracle Auditor verified).
2. Verify micro-voxel real breaking exclusively inside **TEST SEED `3249654f4f44954`** (`TESTS/Launch_TestGame_Seed_3249654f4f44954.bat` + `/test` command chat waypoints — ensure NO `[G]` or other arbitrary hotkey is left behind on `DetonateDestructionPresenter`!).
3. Capture visual proof screenshots into `TESTS/proofs/` directly from `MainWorld.cs` on TEST SEED `3249654f4f44954` and hand back verified findings to `1 - COMMANDER` via `HANDOFF_STATE.md`.
