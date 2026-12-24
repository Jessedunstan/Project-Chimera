# VLM Asset Grading & Commander Mode Sprite Pipeline

> **Status:** External / Prior-Chat Eval Log (scripts `critique.py`, `grader.py`, `grading_test_3d.py` are not present in this repository; only `troll_salve.bbmodel` and `steam_valve.bbmodel` exist under `docs/dashboard/design_lab/assets/`).

---

## 1. Root Causes of False-Positive VLM Passes (`pytest -q`: 32 Passed)

`pytest -q` (`32 passed, 0 failed`) validated code plumbing and APIs only—not 3D visual fidelity. Inspecting overnight logs and rendered PNGs (`troll_salve`, `steam_valve`) revealed two grading flaws:

1. **Reference-Image Leakage (`critique.py`):**
   - Stage 2 of `vlm_strict_critique()` passed both `reference.png` (Image 1) and the 6-view 3D render (Image 2) to `qwen2.5vl:3b`.
   - On `troll_salve` (a grey stick-on-a-cone), the VLM hallucinated from `reference.png` (*"A blue, furry, and somewhat anthropomorphic troll-like creature..."*) and scored it `9/10 PASS`.
2. **Missing Geometry & Silhouette Gates (`grader.py`):**
   - `steam_valve` had a floating disconnected spout (`0.26 m` gap) and `0.000` silhouette IoU against its reference, yet still scored `10/10`.

---

## 2. Implemented Fixes & Grading Suite Results

- **Render-Only Stage 2 (`critique.py`):** `vlm_strict_critique()` no longer passes `reference.png` when grading `sheet_png`.
- **Geometric Quality Gates (`grader.py`):** `grade_asset_blind()` now fails floating disconnected parts (`> 0.05 m` 3D AABB gap from all other parts) and broken silhouettes (`IoU < 0.15` vs. `reference.png`).
- **New Suite (`grading_test_3d.py`):**
  - `--vlm-trap-check`: Caught `2/2` bad models (`troll_salve` dropped to `4/10 FAIL` + `0.013` IoU; `steam_valve` caught by `0.26 m` floating spout + `0.000` IoU).
  - `--limit 30`: `PASSED: 8 | FAILED: 22` — exposed real floating parts (e.g., `adamantine_blade`, `basalt_block`, `cd_chimney_stone`) and broken silhouettes.

---

## 3. Commander Mode Sprite & Normal-Map Baking (Presentation LOD)

> **Law I / IV / XIII Alignment:** Simulation state (anatomy, mass, hitboxes, terrain) remains in pure C# `Chimera.Core` at 60 Hz. Isometric Commander Mode sprites are strictly a **presentation-layer LOD** over real Core entities; close-up 1st/3rd-person uses 3D/SDF primitives + shaders for physics, carving, and grabbing.

### Off-Loop Baking Pipeline
1. On character spawn, outfit change, or weapon swap, export `Chimera.Core` metadata (species, body scale, clothing, held items) + Godot 3D primitive depth/normal/silhouette renders.
2. Run the local image model **once, off the main loop** (load screen, transition, or background swap from low-poly placeholder) to bake **8 camera angles × key actions** (2–4 angles mirrored where symmetric) plus matching **Normal Maps** (from 3D primitives or a lightweight normal estimator).
3. Godot renders at locked 60+ FPS with zero per-frame AI, feeding live sim lighting (torches, sun angle, backlighting) into the 2D/3D shader via the normal map.

### RTX 3060 Ti Weekend Validation Protocol
1. Pick one character from `Chimera.Core`.
2. Render a single 4-angle turnaround sheet (front, left, right, back) of their 3D capsule/blockout in Godot as a depth/edge map.
3. Run once through SDXL + ControlNet (or FLUX.2 `[klein]` 4B) to paint all 4 angles in one consistent sheet.
4. Slice into 4 sprites, apply a flat normal map in Godot, and verify dynamic backlighting.

---

## 4. Async Diegetic Image Generation (Non-Blocking)

A cloud or local LLM generates prompts (or SVG/vector art) from live world events while a lightweight image model or procedural shader renders pixels asynchronously (slight delay acceptable):
- **World Newspapers:** Actual rendered event snapshots.
- **Giant Squid Camouflage:** Samples local environment colors/patterns onto skin.
- **Wizard Billboards:** Personalized dynamic displays.
- **Divine Communication:** Communicating with gods via generated imagery.
