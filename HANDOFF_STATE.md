# HANDOFF_STATE.md — Project Chimera Multi-AI & Successor Handoff

**From:** Antigravity Session (`f7ec77f4`)  
**Target Chat / Collaborator:** Antigravity Successor, Claude Code, Cline, GitHub Copilot, or Human Collaborator  
**Updated:** 2026-12-19  
**Archive:** Older sprint logs archived under `docs/archive/`

---

## 1. Current Verified State
- **CC0 1.0 PBR Asset Pipeline (`src/Chimera.Presentation.Godot/Assets/` + `Cc0PbrAssetLibrary.cs`):**
  - **MakeHuman CC0 Morphable Humanoid (`Assets/Models/Characters/humanoid_base.glb`):** 14,517 vertices, 26,756 triangles, 8 glTF morph targets (`brow_ridge`, `nose_bridge`, `jaw_width`, `cheekbones`, `ear_point`, `muscularity`, `age`, `female`).
  - **Poly Haven CC0 1K PBR Models (`Assets/Models/PolyHaven/`):** `ornate_medieval_dagger`, `ornate_war_hammer`, `kite_shield`, `Lantern_01`.
  - **TheBaseMesh CC0 GLBs (`Assets/Models/Items/`):** 17 tools, weapons, flasks, shield, anvil, and breastplate armor.
  - **AmbientCG CC0 1K PBR Materials (`Assets/Materials/`):** `Metal049A`, `Wood066`, `Leather037`, `Fabric060`.
  - **Presentation Wiring:** Wired into `HistomapOverlay.cs` (3D Character Studio), `CameraController.cs` (`HeroAvatar`), `MicroVoxelItemCatalog.cs`, `ItemViewerGalleryModal.cs`, and `HeroFirstPersonArmNode3D.cs`.
  - **Preview Captures:** `TESTS/proofs/cc0_pbr_preview/1_histomap_character_studio.png` and `2_cc0_pbr_assets_showcase.png`.

---

## 2. What Is Left To Do
1. **True Historical Time-Point Spawning (Timeline Travel):**
   - Allow `ProceduralHistoricalChronicleGenerator` / `MainWorld` to reconstruct/snapshot world state at `candidate.ActiveYear` when possessing a past historical figure.
2. **Rigged Skeletal Animation & UniRig / CMU Mocap Integration:**
   - Add skeletal bone retargeting / `AnimationPlayer` idle & swing clips onto `humanoid_base.glb` for `HeroAvatar` and NPCs.

---

## 3. Rules for Any AI Joining This Repo
1. Work on a dedicated feature branch (`git checkout -b feat/<topic>`) if multiple AIs are active.
2. Run `powershell -ExecutionPolicy Bypass -File scripts/audit_requirements_watchdog.ps1` and `powershell -ExecutionPolicy Bypass -File scripts/verify_all.ps1` before finishing.
3. Update `HANDOFF_STATE.md` when retiring (never leave it missing, as `ContractsAndArchitectureTests` enforces its presence). Archive older sprints to `docs/archive/`.
