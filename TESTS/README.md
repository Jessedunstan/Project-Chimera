# Single-Test-Seed Proving Grounds (`2 - TEST SEED & R&D`)

> **Incident #067 — Permanent Design Lab Eradication & Single-Test-Seed Sovereignty Law (WRITTEN IN STONE):**
> ALL legacy Design Labs, Mini Design Lab side-chats (`LAB: *`), `design_lab.html`, `docs/dashboard/design_lab/testing/`, `DesignLabWorld`, `InfiniteSeedLabWorld`, and standalone `Launch_DesignLab_*.bat` / `Launch_Scenario_*.bat` launchers are **PERMANENTLY ERADICATED AND BANNED**.
> Every visual, gameplay, physics, micro-voxel destruction, and SimBot test MUST run exclusively inside the real **TEST SEED (`3249654f4f44954`)** world via `MainWorld.cs`.

## Canonical Test Seed `3249654f4f44954`
- **Launcher:** `TESTS/Launch_TestGame_Seed_3249654f4f44954.bat`
- **64-bit Hex Seed:** `0x03249654F4F44954` (Decimal: `226475459341404500`)
- **Single-Seed Test Console:** `docs/dashboard/test_grounds.html`
- **Mainline Parity:** Executes non-incremental `dotnet build` of `Chimera.sln` on every launch, guaranteeing 100% shader, lighting, physics, and tactile parity with mainline.
- **Session Isolation:** Player location, camera orientation, and hotbar loadouts persist in `user://player_session_03249654F4F44954.json`, isolated from survival saves.
- **Current Destruction & Testing Standard:**
  - **Real Physical Micro-Voxels (NOT Texture-Only Cracking):** Destruction uses Copy-on-Write 64-byte `8x8x8` (12.5 cm) `MicroVoxelBrick8x8x8` carving, bitwise flood-fill island splitting, and `DetonateStructuralJointEngine` / `DetonateDestructionPresenter` (`MultiMeshInstance3D` debris + structural collapse).
  - **Zero Arbitrary Hotkeys:** Settings, audio, and test triggers live strictly inside the `[Esc]` / Start Main Menu or `[T]` Command Chat (`/test <id>`, `/music`, `/sound`, `/volume`, `/physics`, `/simbot-chaos`).
  - **Visual Proofs Directory:** `TESTS/proofs/<feature>/` (captured strictly from `MainWorld.cs` on Seed `3249654f4f44954` with 100% production fidelity).
